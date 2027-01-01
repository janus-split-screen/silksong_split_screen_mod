using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using BepInEx;
using InControl;
using UnityEngine;

namespace SplitScreenHarness;

/// Development only. Does nothing unless $SSSS_BOX is set: a folder where files NAME.cmd appear.
/// Each has the path of a compiled snippet, whose static Run() is called in the game. The answer is NAME.out.
/// Run may return a value, or an IEnumerator that runs as a coroutine and calls Harness.Reply.
[BepInPlugin("splitscreen.harness", "Split Screen Harness", "0.1.0")]
public class Harness : BaseUnityPlugin {
    public static Harness Instance;
    public static readonly List<FakePad> Pads = new();
    public static bool AllowRealPads = Environment.GetEnvironmentVariable("SSSS_REAL") == "1";
    public static bool Mute = true;
    public static readonly List<string> Errors = new(); // exceptions the game logged
    private static readonly BlockingCollection<(string line, Action<string> reply)> queue = new();
    private static Action<string> replyTo;
    private static string box;

    private void Awake() {
        Instance = this;
        box = Environment.GetEnvironmentVariable("SSSS_BOX");
        if (string.IsNullOrEmpty(box)) { enabled = false; return; }
        DontDestroyOnLoad(gameObject);
        Application.runInBackground = true;
        AudioListener.volume = 0f;
        StateError.Install();
        Application.logMessageReceived += (msg, stack, type) => {
            if (type == LogType.Exception && Errors.Count < 200) Errors.Add(msg + "\n" + stack);
        };
        new Thread(Watch) { IsBackground = true }.Start();
        StartCoroutine(Live(Path.GetDirectoryName(box.TrimEnd('/'))));
        Logger.LogInfo("harness watching " + box);
    }

    /// For tools/live_view.py: while the file live.on is beside the box, live.jpg there shows the screen.
    private static IEnumerator Live(string dir) {
        string on = Path.Combine(dir, "live.on"), to = Path.Combine(dir, "live.jpg"), part = to + ".tmp";
        while (true) {
            yield return new WaitForSecondsRealtime(0.4f);
            if (!File.Exists(on)) continue;
            yield return new WaitForEndOfFrame();
            try {
                var t = ScreenCapture.CaptureScreenshotAsTexture();
                if (t == null) continue;
                File.WriteAllBytes(part, ImageConversion.EncodeToJPG(t, 75)); Destroy(t);
                if (File.Exists(to)) File.Replace(part, to, null); else File.Move(part, to);
            } catch (Exception e) when (e is ArgumentException or IOException) { }
        }
    }

    private static void Watch() {
        while (true) {
            foreach (var path in Directory.GetFiles(box, "*.cmd")) {
                string line = File.ReadAllText(path).Trim(); File.Delete(path);
                queue.Add((line, r => { var to = path.Substring(0, path.Length - 4); File.WriteAllText(to + ".tmp", r ?? "null"); File.Move(to + ".tmp", to + ".out"); }));
            }
            Thread.Sleep(15);
        }
    }

    public static void Reply(object o) { var r = replyTo; replyTo = null; r?.Invoke(o?.ToString()); }

    private void Update() {
        if (Mute) AudioListener.volume = 0f;
        InputManager.SuspendInBackground = false;
        if (InputManager.Devices == null) return;
        if (!AllowRealPads) foreach (var d in new List<InputDevice>(InputManager.Devices)) if (d is not FakePad) InputManager.DetachDevice(d);
        if (replyTo != null || !queue.TryTake(out var item)) return;
        replyTo = item.reply;
        try {
            var asm = Assembly.Load(File.ReadAllBytes(item.line));
            MethodInfo run = null;
            foreach (var t in asm.GetTypes()) run ??= t.GetMethod("Run", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            var r = run.Invoke(null, null);
            if (r is IEnumerator e) StartCoroutine(Guard(e)); else Reply(r);
        } catch (Exception e) { Reply("EXCEPTION " + (e.InnerException ?? e)); }
    }

    private static IEnumerator Guard(IEnumerator e) {
        while (true) {
            object cur;
            try { if (!e.MoveNext()) break; cur = e.Current; }
            catch (Exception x) { Reply("EXCEPTION " + x); yield break; }
            yield return cur;
        }
        Reply("done");
    }

    public static FakePad AddPad(InputDeviceStyle style = InputDeviceStyle.Xbox360, InputControlType start = InputControlType.Start) { var p = new FakePad(Pads.Count, style, start); Pads.Add(p); InputManager.AttachDevice(p); return p; }

    /// Screenshot of the finished frame. Use as: yield return Harness.Shot(path);
    public static IEnumerator Shot(string path) {
        // Fails when something else, like the live view, takes one in the same frame.
        for (int i = 0; i < 10; i++) {
            yield return new WaitForEndOfFrame();
            byte[] png = null;
            try { var t = ScreenCapture.CaptureScreenshotAsTexture(); if (t != null) { png = ImageConversion.EncodeToPNG(t); Destroy(t); } } catch (ArgumentException) { }
            if (png == null) continue;
            File.WriteAllBytes(path, png);
            yield break;
        }
    }
}

/// A virtual controller. Buttons: A jump, X attack, B cast, RT dash, LT super dash, Y dream nail, S start, K back, L quick cast, M map
public class FakePad : InputDevice {
    public float X, Y, RX, RY; public string Held = "";
    private static readonly (char c, InputControlType t)[] map = {
        ('A', InputControlType.Action1), ('B', InputControlType.Action2), ('X', InputControlType.Action3), ('Y', InputControlType.Action4),
        ('D', InputControlType.RightTrigger), ('U', InputControlType.LeftTrigger), ('L', InputControlType.RightBumper), ('M', InputControlType.LeftBumper),
        ('S', InputControlType.Start), ('K', InputControlType.Select), ('R', InputControlType.RightStickButton), ('8', InputControlType.DPadUp), ('2', InputControlType.DPadDown) };

    private readonly InputControlType start;

    public FakePad(int n, InputDeviceStyle style, InputControlType start) : base("Test Pad " + n) {
        DeviceClass = InputDeviceClass.Controller; DeviceStyle = style; this.start = start;
        foreach (var (c, t) in map) AddControl(c == 'S' ? start : t, t.ToString());
        AddControl(InputControlType.LeftStickLeft, "LL"); AddControl(InputControlType.LeftStickRight, "LR");
        AddControl(InputControlType.LeftStickUp, "LU"); AddControl(InputControlType.LeftStickDown, "LD");
        AddControl(InputControlType.RightStickLeft, "RL"); AddControl(InputControlType.RightStickRight, "RR");
        AddControl(InputControlType.RightStickUp, "RU"); AddControl(InputControlType.RightStickDown, "RD");
    }

    public void Set(float x, float y, string held = "") { X = x; Y = y; Held = held; }

    public override void Update(ulong tick, float dt) {
        foreach (var (c, t) in map) UpdateWithState(c == 'S' ? start : t, Held.IndexOf(c) >= 0, tick, dt);
        UpdateLeftStickWithValue(new Vector2(X, Y), tick, dt);
        UpdateRightStickWithValue(new Vector2(RX, RY), tick, dt);
    }
}
