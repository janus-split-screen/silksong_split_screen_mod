using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using InControl;
using SplitScreen;
using UnityEngine;

namespace SplitScreenStudio;

/// For making videos of the mod: a menu (F2) to go to any room, change what the players can do and have, and hide the display,
/// and a recorder. Does nothing unless $SPLITSCREEN_STUDIO is 1, which studio/play.sh sets. Not in the package for players.
[BepInPlugin("splitscreen.studio", "Split Screen Studio", "1.0.0")]
[BepInDependency("splitscreen.coop")]
public class StudioPlugin : BaseUnityPlugin {
    private void Awake() {
        if (Environment.GetEnvironmentVariable("SPLITSCREEN_STUDIO") != "1") { enabled = false; return; }
        Studio.Bind(Config);
        var go = new GameObject("Split Screen Studio") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<Studio>(); go.AddComponent<Recorder>(); go.AddComponent<Window>();
        new Harmony("splitscreen.studio").PatchAll(typeof(StudioPlugin).Assembly);
    }
}

/// Something that can be done with a key, or by clicking on it in the menu.
public class Hotkey {
    public ConfigEntry<KeyCode> Key; public Func<string> Label; public Action Do;
    public Func<bool> On; // for switches: whether it is on now
    public Func<Color> Tint; // for colours: which one it is now
}

[DefaultExecutionOrder(31000)]
public class Studio : MonoBehaviour {
    public static Studio Me;
    public static readonly List<Hotkey> Keys = new();
    public static string Said = ""; public static float SaidAt = -99f;

    public static bool HideDisplay, HideTitles, HideMessages, NoMusic, EndlessSilk;
    public static bool HideAll { get => HideDisplay && HideTitles && HideMessages; set => HideDisplay = HideTitles = HideMessages = value; }

    public static void Say(string s) { Said = s; SaidAt = Time.realtimeSinceStartup; Debug.Log("[Studio] " + s); }

    public static void Bind(ConfigFile c) {
        void Add(string name, KeyCode key, Func<string> label, Action what, Func<bool> on = null) => Keys.Add(new Hotkey { Key = c.Bind("Keys", name, key, ""), Label = label, Do = what, On = on });
        Add("Menu", KeyCode.F2, () => Window.Open ? "Close this menu" : "Open the menu", () => Window.Open = !Window.Open);
        Add("Hide the display", KeyCode.F3, () => "Hide the display and texts", () => HideAll = !HideAll, () => HideAll);
        Add("Heal", KeyCode.F4, () => "Heal everybody, fill the silk", Cheats.HealAll);
        Add("Back to the spot", KeyCode.F5, () => "Again from the marked spot", Rooms.Again);
        Add("Mark the spot", KeyCode.F6, () => "Mark this spot", Rooms.Mark);
        Add("Remove enemies", KeyCode.F7, () => "Remove the enemies here", Cheats.RemoveEnemies);
        Add("No damage", KeyCode.F8, () => "Nobody can be hurt", () => Cheats.Unhurt = !Cheats.Unhurt, () => Cheats.Unhurt);
        Add("Record", KeyCode.F9, () => Recorder.On ? "Stop recording" : "Record", Recorder.Toggle, () => Recorder.On);
        Add("Slow motion", KeyCode.F10, () => "Slow motion", () => Cheats.Speed = Cheats.Speed == 1f ? 0.3f : 1f, () => Cheats.Speed is > 0f and < 1f);
        Add("Freeze", KeyCode.F11, () => "Freeze the game", () => Cheats.Speed = Cheats.Speed == 0f ? 1f : 0f, () => Cheats.Speed == 0f);
        for (int i = 0; i < Coop.Max; i++) {
            int id = i; bool Plays() => Coop.ById(id) != null;
            Add("Colour of player " + (id + 1), KeyCode.Alpha1 + id, () => Launch.Name(id) + (Plays() ? "'s colour: " + Plugin.Cloaks[id].Value : " isn't playing"), () => { if (Plays()) Recolour(id); else Say(Launch.Name(id) + " isn't playing"); });
            Keys[Keys.Count - 1].Tint = () => Plays() ? Look.Of(id) : new Color(1, 1, 1, 0.18f);
        }
    }

    /// The next colour, or the one before with Shift. Nothing is said about it: the picture may be recorded with another program.
    private static void Recolour(int id) {
        int n = Enum.GetValues(typeof(Cloak)).Length, by = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? n - 1 : 1;
        Plugin.Cloaks[id].Value = (Cloak) (((int) Plugin.Cloaks[id].Value + by) % n);
    }

    private void Awake() => Me = this;

    private void Update() {
        foreach (var k in Keys) if (Input.GetKeyDown(k.Key.Value) && !(Window.Searching && k.Key.Value < KeyCode.F1)) Run(k.Do); // rooms have numbers
        if (escaped && !Input.GetKey(KeyCode.Escape)) escaped = false;
        if (Window.Open && Input.GetKeyDown(KeyCode.Escape)) { Window.Open = false; escaped = true; }
        if (EndlessSilk && Coop.Playing) Cheats.FillSilk(false);
    }

    /// One thing that goes wrong shouldn't take the menu down with it.
    public static void Run(Action what) {
        try { what(); } catch (Exception e) { Say("That didn't work: " + e.Message); Debug.LogException(e); }
    }

    // ---- hiding ---------------------------------------------------------------------------------------------------

    private readonly HashSet<Renderer> hidden = new(); private readonly HashSet<Canvas> off = new();
    private readonly HashSet<AudioSource> muted = new(); private float listened;

    private void LateUpdate() {
        Display(); Music();
    }

    /// Drawing is switched off for the pictures only. The game doesn't notice, and its menus, talks and fades to black stay.
    private void Display() {
        var cams = GameCameras.SilentInstance;
        var all = cams != null && cams.hudCamera != null ? cams.hudCamera.transform.Find("In-game") : null;
        if (all == null) return;
        if (hidden.Count > 0 || off.Count > 0) {
            foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
            foreach (var c in off) if (c != null) c.enabled = true;
            hidden.Clear(); off.Clear();
        }
        if (HideDisplay) foreach (var n in new[] { "Anchor TL", "Prompts", "Status Vignette", "Low Health Vignette" }) Hide(all.Find(n));
        if (HideTitles) Hide(all.Find("Area Title"));
    }
    private void Hide(Transform t) {
        if (t == null) return;
        foreach (var r in t.GetComponentsInChildren<Renderer>()) { r.forceRenderingOff = true; hidden.Add(r); }
        foreach (var c in t.GetComponentsInChildren<Canvas>()) if (c.enabled) { c.enabled = false; off.Add(c); }
    }

    private void Music() {
        if (!NoMusic) { if (muted.Count > 0) { foreach (var a in muted) if (a != null) a.mute = false; muted.Clear(); } return; }
        if (Time.realtimeSinceStartup < listened + 0.25f) return;
        listened = Time.realtimeSinceStartup;
        foreach (var a in FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) {
            if (a.mute) continue;
            var group = a.outputAudioMixerGroup; var mixer = group == null ? null : group.audioMixer;
            if (mixer != null && mixer.name.StartsWith("Music")) { a.mute = true; muted.Add(a); }
        }
    }

    [HarmonyPatch(typeof(Hud), "OnGUI")]
    private static class MessagePatch { private static bool Prefix() => !HideMessages; }

    // ---- typing in the menu doesn't move anybody; controllers go on working ------------------------------------------

    private static bool escaped; // Esc has closed the menu and is still held: it shouldn't open the game's
    private static bool Typing => Window.Open || escaped;

    [HarmonyPatch(typeof(UnityKeyboardProvider), "GetKeyIsPressed")]
    private static class KeyPatch { private static bool Prefix(ref bool __result) { if (!Typing) return true; __result = false; return false; } }
    [HarmonyPatch(typeof(UnityMouseProvider), "GetButtonIsPressed")]
    private static class MousePatch { private static bool Prefix(ref bool __result) { if (!Typing) return true; __result = false; return false; } }
}
