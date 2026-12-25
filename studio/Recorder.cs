using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace SplitScreenStudio;

/// Films the game while it is played, at 60 pictures a second, with its sound. The game runs at its normal speed: pictures
/// are fetched from the graphics card without waiting for them, and a thread hands them to ffmpeg, which lets the card
/// compress them. The menu is never in the video: recording pauses while it is open.
public class Recorder : MonoBehaviour {
    public const int Fps = 60;
    public static readonly string Folder = Environment.GetEnvironmentVariable("STUDIO_VIDEOS") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Videos", "silksong-studio");
    private static readonly bool gpu = Environment.GetEnvironmentVariable("STUDIO_ENCODER") == "vaapi";

    public static bool On => me != null && me.film != null;
    public static double Seconds => On ? me.film.Written / (double) Fps : 0;
    public static string Last = "";
    private static Recorder me;
    private Film film; private int vsync, rate; private RenderTexture shot;

    /// One video, and everything that belongs to it.
    private class Film {
        public string Path; public int W, H, Rate, Channels;
        public Process Encoder; public Thread Writer; public FileStream Sound;
        public readonly BlockingCollection<(byte[] Picture, int Times)> Queue = new();
        public readonly ConcurrentBag<byte[]> Spare = new();
        public readonly ConcurrentQueue<float[]> Heard = new();
        public double Began, Paused, PausedAt = -1; // seconds of real time
        public long Written, Samples, Skip; public int Repeated, Late; public volatile string Failed;
        public double Now => Time.realtimeSinceStartupAsDouble - Began - Paused;
    }

    private void Awake() { me = this; }
    private void Start() => StartCoroutine(Watch());

    public static void Toggle() { if (On) me.Stop(); else me.Begin(); }

    private void Begin() {
        Directory.CreateDirectory(Folder);
        var room = GameManager.UnsafeInstance != null ? GameManager.UnsafeInstance.sceneName : "game";
        var f = new Film { Path = Path.Combine(Folder, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{room}.mp4"), W = Screen.width & ~1, H = Screen.height & ~1, Rate = AudioSettings.outputSampleRate };
        var listener = FindAnyObjectByType<AudioListener>();
        if (listener != null && listener.GetComponent<Ear>() == null) listener.gameObject.AddComponent<Ear>();
        // Colours as every player expects them of HD video. The card's pictures start at the bottom.
        string look = "vflip,scale=out_color_matrix=bt709:out_range=tv,format=" + (gpu ? "nv12,hwupload" : "yuv420p");
        string how = gpu ? "-c:v h264_vaapi -qp 18" : "-c:v libx264 -preset veryfast -crf 16";
        f.Encoder = Start($"-y -loglevel error {(gpu ? "-vaapi_device /dev/dri/renderD128 " : "")}-f rawvideo -pix_fmt rgb0 -s {f.W}x{f.H} -r {Fps} -i - -vf {look} {how} -g 60 -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv -movflags frag_keyframe+empty_moov \"{f.Path}.video.mp4\"", true);
        f.Sound = File.Create(f.Path + ".f32");
        f.Writer = new Thread(() => Write(f)) { IsBackground = true, Name = "Studio video" }; f.Writer.Start();
        // Steady steps make a smooth video, whatever the screen runs at.
        vsync = QualitySettings.vSyncCount; rate = Application.targetFrameRate;
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = Fps;
        Window.Open = false;
        while (Ear.Heard.TryDequeue(out _)) { }
        f.Began = Time.realtimeSinceStartupAsDouble; Ear.Listening = true;
        film = f;
    }

    private void Stop() {
        var f = film; if (f == null) return;
        AsyncGPUReadback.WaitAllRequests();
        Ear.Listening = false; Listen(f);
        film = null;
        QualitySettings.vSyncCount = vsync; Application.targetFrameRate = rate;
        f.Queue.CompleteAdding();
        Studio.Say("Saving the video...");
    }

    private void OnApplicationQuit() { var f = film; if (f == null) return; Stop(); f.Writer.Join(30000); }

    private static Process Start(string args, bool feed) {
        var i = new ProcessStartInfo("ffmpeg", "-hide_banner " + args) { UseShellExecute = false, RedirectStandardInput = feed };
        foreach (var n in new[] { "LD_PRELOAD", "DOORSTOP_ENABLED", "LD_LIBRARY_PATH" }) i.EnvironmentVariables.Remove(n);
        return Process.Start(i);
    }

    // ---- pictures ----------------------------------------------------------------------------------------------------

    private IEnumerator Watch() {
        var end = new WaitForEndOfFrame();
        while (true) {
            yield return end;
            if (film == null) continue;
            if (film.Failed != null || film.Encoder.HasExited) { var why = film.Failed ?? "ffmpeg ended"; Stop(); Studio.Say("Recording stopped: " + why); continue; }
            if (Screen.width / 2 != film.W / 2 || Screen.height / 2 != film.H / 2) { Stop(); Studio.Say("Recording stopped: the window changed its size"); continue; }
            Take(film); Light();
        }
    }

    private void Take(Film f) {
        if (Window.Open) { if (f.PausedAt < 0) { f.PausedAt = Time.realtimeSinceStartupAsDouble; Ear.Listening = false; Listen(f); } return; }
        if (f.PausedAt >= 0) {
            f.Paused += Time.realtimeSinceStartupAsDouble - f.PausedAt; f.PausedAt = -1;
            // Sound comes in blocks: put it back in step with the pictures.
            long gap = (long) (f.Now * f.Rate) - f.Samples; f.Skip = Math.Max(0, -gap);
            if (gap > 0) Silence(f, gap);
            Ear.Listening = true;
        }
        Listen(f);
        double behind = f.Now * Fps - f.Written;
        if (behind <= -0.5) return; // the game is drawing faster than the video needs
        int times = 1 + Math.Max(0, (int) Math.Floor(behind - 0.5));
        f.Written += times; f.Repeated += times - 1;
        if (shot == null || shot.width != Screen.width || shot.height != Screen.height) { if (shot != null) Destroy(shot); shot = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32); }
        ScreenCapture.CaptureScreenshotIntoRenderTexture(shot);
        AsyncGPUReadback.Request(shot, 0, 0, f.W, 0, f.H, 0, 1, TextureFormat.RGBA32, r => {
            if (f.Queue.IsAddingCompleted) return;
            if (r.hasError) { f.Failed = "the graphics card gave no picture"; return; }
            if (f.Queue.Count > 60) { f.Failed = "compressing can't keep up"; return; }
            if (!f.Spare.TryTake(out var b)) b = new byte[f.W * f.H * 4];
            r.GetData<byte>().CopyTo(b);
            f.Late = Math.Max(f.Late, f.Queue.Count); f.Queue.Add((b, times));
        });
    }

    /// The red light is drawn after the picture has been taken, so it is on the screen only.
    private void Light() {
        if (Event.current != null) return;
        float u = Screen.height / 1080f;
        GL.PushMatrix(); GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
        Graphics.DrawTexture(new Rect(Screen.width / 2f - 9 * u, 14 * u, 18 * u, 18 * u), Paint.Dot, new Rect(0, 0, 1, 1), 0, 0, 0, 0, new Color(0.5f, 0.06f, 0.06f, 0.5f));
        GL.PopMatrix();
    }

    // ---- sound -----------------------------------------------------------------------------------------------------------

    private static void Listen(Film f) {
        while (Ear.Heard.TryDequeue(out var h)) {
            if (f.Channels == 0) { f.Channels = Ear.Channels; }
            int from = (int) Math.Min(f.Skip * f.Channels, h.Length); f.Skip -= from / f.Channels;
            var b = new byte[(h.Length - from) * 4]; Buffer.BlockCopy(h, from * 4, b, 0, b.Length);
            f.Sound.Write(b, 0, b.Length); f.Samples += (h.Length - from) / f.Channels;
        }
    }
    private static void Silence(Film f, long samples) { if (f.Channels == 0) return; f.Sound.Write(new byte[samples * f.Channels * 4], 0, (int) (samples * f.Channels * 4)); f.Samples += samples; }

    // ---- the thread --------------------------------------------------------------------------------------------------------

    private static void Write(Film f) {
        try {
            var to = f.Encoder.StandardInput.BaseStream;
            foreach (var (picture, times) in f.Queue.GetConsumingEnumerable()) { for (int i = 0; i < times; i++) to.Write(picture, 0, picture.Length); f.Spare.Add(picture); }
            to.Close(); f.Encoder.WaitForExit(); f.Sound.Close();
            if (f.Encoder.ExitCode != 0) throw new Exception("ffmpeg gave up (" + f.Encoder.ExitCode + ")");
            bool sound = f.Samples > 0;
            var p = Start($"-y -loglevel error -i \"{f.Path}.video.mp4\" {(sound ? $"-f f32le -ar {f.Rate} -ac {f.Channels} -i \"{f.Path}.f32\" -map 0:v -map 1:a -c:a aac -b:a 256k" : "")} -c:v copy -movflags +faststart \"{f.Path}\"", false);
            p.WaitForExit(); if (p.ExitCode != 0) throw new Exception("joining picture and sound failed");
            File.Delete(f.Path + ".video.mp4"); File.Delete(f.Path + ".f32");
            Last = f.Path;
            double apart = f.Samples / (double) f.Rate - f.Written / (double) Fps;
            Later($"Saved {Path.GetFileName(f.Path)} ({f.Written / (double) Fps:0.0} s" + (!sound ? ", without sound" : Math.Abs(apart) > 0.3 ? $", the sound is {apart:+0.0;-0.0} s longer than the picture" : "") + (f.Repeated > f.Written / 50 ? $", {f.Repeated} pictures repeated because the game was slow" : "") + ")");
            Debug.Log($"[Studio] {f.Written} pictures, {f.Repeated} repeated, at most {f.Late} waiting, {f.Samples / (double) f.Rate:0.00} s of sound");
        } catch (Exception e) {
            f.Failed ??= e.Message; Later("The video failed: " + e.Message); Debug.LogException(e);
        }
    }

    private static volatile string later;
    private static void Later(string s) => later = s;
    private void Update() { if (later is { } s) { later = null; Studio.Say(s); } }
}

/// Sits beside the game's ears and passes on what they hear.
public class Ear : MonoBehaviour {
    public static volatile bool Listening; public static int Channels;
    public static readonly ConcurrentQueue<float[]> Heard = new();
    private void OnAudioFilterRead(float[] data, int channels) { if (!Listening) return; Channels = channels; Heard.Enqueue((float[]) data.Clone()); }
}
