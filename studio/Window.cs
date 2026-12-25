using System;
using System.Collections.Generic;
using System.Linq;
using SplitScreen;
using UnityEngine;

namespace SplitScreenStudio;

/// The colours and shapes of the menu.
public static class Paint {
    public static readonly Color Ink = new(0.93f, 0.9f, 0.86f), Dim = new(0.93f, 0.9f, 0.86f, 0.55f), Red = new(0.78f, 0.2f, 0.22f), Bright = new(1f, 0.55f, 0.52f);
    public static Texture2D Dot, Panel;
    public static GUIStyle Title, Head, Text, Small, Button, Lit, Faint, Cap, Row, Field, Middle;
    private static bool made;

    /// Rounded corners of 8, stretched in between.
    private static Texture2D Box(Color fill, Color edge, int r = 8) {
        int n = 2 * r + 4; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) {
            float dx = Mathf.Max(r - x - 0.5f, x + 0.5f - (n - r), 0f), dy = Mathf.Max(r - y - 0.5f, y + 0.5f - (n - r), 0f), d = Mathf.Sqrt(dx * dx + dy * dy);
            var c = Color.Lerp(fill, edge, Mathf.Clamp01(Mathf.Max(d, r - Mathf.Min(Mathf.Min(x, n - 1 - x), Mathf.Min(y, n - 1 - y))) - (r - 1.5f)));
            c.a *= Mathf.Clamp01(r - d + 0.5f); t.SetPixel(x, y, c);
        }
        t.Apply(); return t;
    }

    public static void Make() {
        if (made && Dot != null) return;
        made = true;
        Font Find(string n) => Resources.FindObjectsOfTypeAll<Font>().FirstOrDefault(f => f.name == n);
        var serif = Find("TrajanPro-Bold"); var plain = Find("ARIAL");
        Panel = Box(new Color(0.055f, 0.045f, 0.06f, 0.94f), new Color(0.45f, 0.38f, 0.36f, 0.9f));
        Dot = Box(new Color(1f, 1f, 1f, 1f), new Color(1f, 1f, 1f, 1f), 16);
        var no = new Color(0, 0, 0, 0); var line = new Color(1f, 1f, 1f, 0.16f);
        Texture2D rest = Box(new Color(1f, 1f, 1f, 0.07f), line), over = Box(new Color(1f, 1f, 1f, 0.16f), new Color(1f, 1f, 1f, 0.4f)), lit = Box(new Color(0.55f, 0.13f, 0.15f, 1f), new Color(0.95f, 0.5f, 0.48f, 0.9f)), litOver = Box(new Color(0.66f, 0.18f, 0.2f, 1f), new Color(1f, 0.7f, 0.68f, 1f)), none = Box(no, no), cap = Box(new Color(0.17f, 0.15f, 0.17f, 1f), new Color(1f, 1f, 1f, 0.35f));
        GUIStyle Style(Font f, int size, Color c, TextAnchor at, Texture2D back = null, Texture2D hover = null) {
            var s = new GUIStyle { font = f, fontSize = size, alignment = at, border = new RectOffset(9, 9, 9, 9), clipping = TextClipping.Clip };
            s.normal.textColor = s.hover.textColor = s.active.textColor = s.focused.textColor = c;
            s.normal.background = back; s.hover.background = s.active.background = s.focused.background = hover != null ? hover : back;
            return s;
        }
        Title = Style(serif, 30, Ink, TextAnchor.MiddleLeft); Head = Style(serif, 18, Bright, TextAnchor.LowerLeft);
        Text = Style(plain, 17, Ink, TextAnchor.MiddleLeft); Small = Style(plain, 15, Dim, TextAnchor.UpperLeft); Small.wordWrap = true; Middle = Style(plain, 17, Ink, TextAnchor.MiddleCenter);
        Button = Style(plain, 16, Ink, TextAnchor.MiddleCenter, rest, over); Button.padding = new RectOffset(8, 8, 0, 0);
        Faint = new GUIStyle(Button); Faint.normal.textColor = Dim;
        Lit = Style(plain, 16, Color.white, TextAnchor.MiddleCenter, lit, litOver); Lit.padding = Button.padding;
        Cap = Style(plain, 15, Ink, TextAnchor.MiddleCenter, cap); Row = Style(plain, 17, Ink, TextAnchor.MiddleLeft, none, over);
        Field = Style(plain, 18, Ink, TextAnchor.MiddleLeft, rest, over); Field.padding = new RectOffset(12, 12, 0, 0);
    }
}

/// The menu. All hotkeys are listed on its left side, whatever page is open, and can be clicked there too.
public class Window : MonoBehaviour {
    private static bool open;
    public static bool Open { get => open; set { open = value; GUI.FocusControl(null); if (value) Rooms.Load(); } }
    public static int Page;
    private static readonly string[] pages = { "Rooms", "Fights", "Players", "Equipment", "Picture" };
    private const float W = 1240, H = 1000, Left = 350, Wide = W - Left - 70;

    public static string Search = "", Area;
    public static bool Searching => open && searching;
    private static bool searching;
    private readonly Vector2[] scroll = new Vector2[8];

    /// The game hides the pointer again in every frame while controllers are used.
    [HarmonyLib.HarmonyPatch(typeof(InputHandler), "SetCursorEnabled")]
    private static class PointerPatch { private static void Prefix(ref bool isEnabled) => isEnabled |= open; }
    private void Update() {
        Input.eatKeyPressOnTextFieldFocus = false; // or the hotkeys would stop while a room is searched
        if (open) { Cursor.visible = true; Cursor.lockState = CursorLockMode.None; pointer = true; } else if (pointer) { pointer = false; Cursor.visible = false; }
    }
    private bool pointer;

    private void OnGUI() {
        Paint.Make();
        float u = Screen.height / 1080f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(u, u, 1f)); GUI.depth = -1000;
        if (!open) {
            // Never in a video.
            float age = Time.realtimeSinceStartup - Studio.SaidAt;
            if (!Recorder.On && age < 3f) { float w = Paint.Middle.CalcSize(new GUIContent(Studio.Said)).x + 48; var r = new Rect((Screen.width / u - w) / 2, 24, w, 42); GUI.Box(r, "", Box); GUI.Label(r, Studio.Said, Paint.Middle); }
            return;
        }
        searching = GUI.GetNameOfFocusedControl() == "search";
        var all = new Rect(40, 40, W, H);
        GUI.Box(all, "", Box);
        GUILayout.BeginArea(new Rect(all.x + 24, all.y + 20, Left - 24, H - 40)); Sidebar(); GUILayout.EndArea();
        GUI.color = new Color(1, 1, 1, 0.15f); GUI.DrawTexture(new Rect(all.x + Left + 18, all.y + 24, 1, H - 48), Texture2D.whiteTexture); GUI.color = Color.white;
        GUILayout.BeginArea(new Rect(all.x + Left + 40, all.y + 20, Wide, H - 40)); Content(); GUILayout.EndArea();
        if (Event.current.isMouse || Event.current.isScrollWheel) if (all.Contains(Event.current.mousePosition)) Event.current.Use();
    }
    private static GUIStyle Box { get { box ??= new GUIStyle { border = new RectOffset(9, 9, 9, 9) }; box.normal.background = Paint.Panel; return box; } }
    private static GUIStyle box;

    // ---- the left side --------------------------------------------------------------------------------------------------

    private void Sidebar() {
        GUILayout.Label("Studio", Paint.Title, GUILayout.Height(44));
        GUILayout.Label("Keys work with the menu closed too. You can also click them.", Paint.Small, GUILayout.Height(44));
        foreach (var k in Studio.Keys) {
            var r = GUILayoutUtility.GetRect(Left - 24, 42); r.height = 38;
            bool on = k.On != null && k.On();
            if (GUI.Button(r, "", Paint.Row)) { GUI.FocusControl(null); Studio.Run(k.Do); }
            GUI.Label(new Rect(r.x + 6, r.y + 6, 50, 28), k.Key.Value.ToString().Replace("Alpha", ""), Paint.Cap);
            GUI.Label(new Rect(r.x + 68, r.y, r.width - 110, r.height), k.Label(), Paint.Text);
            if (k.On != null || k.Tint != null) { GUI.color = k.Tint != null ? k.Tint() : on ? Paint.Bright : new Color(1, 1, 1, 0.18f); GUI.DrawTexture(new Rect(r.xMax - 26, r.y + 13, 14, 14), Paint.Dot); GUI.color = Color.white; }
        }
        Head("Now");
        var gm = GameManager.UnsafeInstance;
        GUILayout.Label("Room: " + (gm != null ? gm.sceneName : "-"), Paint.Text, GUILayout.Height(26));
        GUILayout.Label("Marked spot: " + (Rooms.Marked != null ? Rooms.Marked.Room : "none"), Paint.Text, GUILayout.Height(26));
        GUILayout.Label(Recorder.On ? $"Recording, paused at {Recorder.Seconds:0.0} s. Close the menu to go on." : "Not recording", Recorder.On ? Bright : Paint.Text, GUILayout.Height(26));
        GUILayout.Space(8);
        GUILayout.Label(Time.realtimeSinceStartup < Studio.SaidAt + 30f ? Studio.Said : "", Paint.Small, GUILayout.Height(60));
        GUILayout.FlexibleSpace();
        GUILayout.Label("Videos go to " + Recorder.Folder, Paint.Small, GUILayout.Height(60));
    }
    private static GUIStyle Bright { get { bright ??= new GUIStyle(Paint.Text) { fontSize = 15 }; bright.normal.textColor = Paint.Bright; return bright; } }
    private static GUIStyle bright;

    // ---- pages ------------------------------------------------------------------------------------------------------------

    private void Content() {
        GUILayout.BeginHorizontal(GUILayout.Height(44));
        for (int i = 0; i < pages.Length; i++) if (GUILayout.Button(pages[i], i == Page ? Paint.Lit : Paint.Button, GUILayout.Width(Wide / pages.Length - 4), GUILayout.Height(40))) { Page = i; GUI.FocusControl(null); }
        GUILayout.EndHorizontal();
        if (Page is 2 or 3 && !Coop.Playing) { GUILayout.Space(30); GUILayout.Label("Start or load a game first, and close the game's own menus.", Paint.Text, GUILayout.Height(30)); return; }
        switch (Page) { case 0: RoomPage(); break; case 1: FightPage(); break; case 2: PlayerPage(); break; case 3: ToolPage(); break; case 4: PicturePage(); break; }
    }

    private static void Head(string s) => GUILayout.Label(s, Paint.Head, GUILayout.Height(40));
    private static void Note(string s, float h = 24) => GUILayout.Label(s, Paint.Small, GUILayout.Height(h));

    /// Buttons side by side, as many as fit.
    private static void Grid<T>(IEnumerable<T> all, int columns, Func<T, string> name, Func<T, GUIStyle> style, Action<T> what, float width = Wide) {
        int i = 0; bool row = false;
        foreach (var t in all) {
            if (i++ % columns == 0) { if (row) GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(GUILayout.Height(38)); row = true; }
            if (GUILayout.Button(name(t), style(t), GUILayout.Width(width / columns - 5), GUILayout.Height(34))) { var it = t; Studio.Run(() => what(it)); }
            GUILayout.Space(4);
        }
        if (row) GUILayout.EndHorizontal();
    }
    private static GUIStyle Look(bool on) => on ? Paint.Lit : Paint.Button;
    private static void Switch(string name, bool on, Action what, float w) { if (GUILayout.Button(name, Look(on), GUILayout.Width(w), GUILayout.Height(34))) Studio.Run(what); GUILayout.Space(4); }

    private void RoomPage() {
        GUILayout.BeginHorizontal(GUILayout.Height(44));
        GUI.SetNextControlName("search");
        Search = GUILayout.TextField(Search, 40, Paint.Field, GUILayout.Width(Wide - 330), GUILayout.Height(38));
        if (Search == "" && GUI.GetNameOfFocusedControl() != "search") GUI.Label(GUILayoutUtility.GetLastRect(), "   Search all rooms", Paint.Small is var s ? new GUIStyle(s) { alignment = TextAnchor.MiddleLeft } : null);
        GUILayout.Space(8);
        Switch("Room as if never visited", Rooms.Fresh, () => Rooms.Fresh = !Rooms.Fresh, 300);
        GUILayout.EndHorizontal();
        Note("Click on an entrance to go there. With \"as if never visited\", enemies, walls and fights are back each time.");

        GUILayout.BeginHorizontal();
        scroll[0] = GUILayout.BeginScrollView(scroll[0], GUILayout.Width(270));
        if (GUILayout.Button($"Marked spots ({Rooms.Spots.Count})", Look(Search == "" && Area == null), GUILayout.Width(245), GUILayout.Height(34))) { Area = null; Search = ""; }
        foreach (var a in Rooms.Areas) { GUILayout.Space(4); if (GUILayout.Button(a, Look(Search == "" && Area == a), GUILayout.Width(245), GUILayout.Height(34))) { Area = a; Search = ""; scroll[1] = Vector2.zero; GUI.FocusControl(null); } }
        GUILayout.EndScrollView();
        GUILayout.Space(10);
        scroll[1] = GUILayout.BeginScrollView(scroll[1]);
        if (Search == "" && Area == null) SpotList();
        else {
            string want = Search.Trim().Replace(' ', '_');
            var found = Rooms.All.Where(r => Search == "" ? r.Area == Area : r.Name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 || r.Area.IndexOf(Search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (found.Count == 0) Note("No room is called that.");
            foreach (var r in found.Take(60)) {
                GUILayout.Label(r.Name.Replace('_', ' ') + (Search == "" ? "" : "   -   " + r.Area), Paint.Text, GUILayout.Height(30));
                Grid(r.Gates, 4, Gate, _ => Paint.Button, g => Rooms.Go(r.Name, g), 520);
                GUILayout.Space(8);
            }
            if (found.Count > 60) Note($"{found.Count - 60} more: type more letters.");
        }
        GUILayout.EndScrollView();
        GUILayout.EndHorizontal();
    }
    private static string Gate(string g) {
        foreach (var (a, b) in new[] { ("left", "Left "), ("right", "Right "), ("top", "Top "), ("bot", "Bottom ") }) if (g.StartsWith(a) && g.Length <= a.Length + 2) return b + g.Substring(a.Length);
        return g.Replace("door_", "").Replace("door", "Door ");
    }

    private static void SpotList() {
        if (Rooms.Spots.Count == 0) { Note($"Close the menu, stand where a scene should begin and press {Studio.Keys[4].Key.Value}. {Studio.Keys[3].Key.Value} loads the room again and puts everybody back there, as often as you like.", 80); return; }
        Note($"{Studio.Keys[3].Key.Value} goes to the red one.");
        foreach (var s in Enumerable.Reverse(Rooms.Spots).ToList()) {
            GUILayout.BeginHorizontal(GUILayout.Height(38));
            if (GUILayout.Button($"{s.Room.Replace('_', ' ')}   ({s.Stood[0].At.x:0}, {s.Stood[0].At.y:0})", Look(s == Rooms.Marked), GUILayout.Width(400), GUILayout.Height(34))) { Rooms.Use(s); Studio.Run(Rooms.Again); }
            GUILayout.Space(4);
            if (GUILayout.Button("Forget", Paint.Faint, GUILayout.Width(100), GUILayout.Height(34))) Studio.Run(() => Rooms.Forget(s));
            GUILayout.EndHorizontal();
        }
    }

    private void FightPage() {
        Head("Bosses");
        Note("Goes to the entrance of the room, with the fight still to come. Walk in together to begin it.");
        GUILayout.Space(6);
        scroll[2] = GUILayout.BeginScrollView(scroll[2]);
        Grid(Rooms.Fights, 3, f => f.Name, _ => Paint.Button, Rooms.Go, Wide - 20);
        GUILayout.EndScrollView();
    }

    private static void Count(string name, string now, Action less, Action more) {
        GUILayout.BeginHorizontal(GUILayout.Height(40));
        GUILayout.Label(name, Paint.Text, GUILayout.Width(190), GUILayout.Height(34));
        if (GUILayout.Button("-", Paint.Button, GUILayout.Width(44), GUILayout.Height(34))) Studio.Run(less);
        GUILayout.Label(now, Paint.Middle, GUILayout.Width(80), GUILayout.Height(34));
        if (GUILayout.Button("+", Paint.Button, GUILayout.Width(44), GUILayout.Height(34))) Studio.Run(more);
        GUILayout.EndHorizontal();
    }

    private void PlayerPage() {
        var d = PlayerData.instance;
        scroll[3] = GUILayout.BeginScrollView(scroll[3]);
        Head("Abilities");
        Grid(Cheats.Abilities, 4, a => a.Name, a => Look(Cheats.Has(a.Field)), a => Cheats.Set(a.Field, !Cheats.Has(a.Field)), Wide - 20);
        GUILayout.BeginHorizontal();
        Switch("All of them", false, () => { foreach (var a in Cheats.Abilities) Cheats.Set(a.Field, true); }, 150);
        Switch("None", false, () => { foreach (var a in Cheats.Abilities) Cheats.Set(a.Field, false); }, 150);
        GUILayout.EndHorizontal();
        Head("Everybody");
        Count("Masks", d.maxHealth.ToString(), () => Cheats.Masks(d.maxHealth - 1), () => Cheats.Masks(d.maxHealth + 1));
        Count("Silk spool", d.CurrentSilkMaxBasic.ToString(), () => Cheats.Spool(d.CurrentSilkMaxBasic - 1), () => Cheats.Spool(d.CurrentSilkMaxBasic + 1));
        Count("Needle", (d.nailUpgrades + 1) + " of 5", () => d.nailUpgrades = Math.Max(0, d.nailUpgrades - 1), () => d.nailUpgrades = Math.Min(4, d.nailUpgrades + 1));
        Count("Rosaries", d.geo.ToString(), () => Money(-100), () => Money(100));
        GUILayout.BeginHorizontal();
        Switch("Nobody can be hurt", Cheats.Unhurt, () => Cheats.Unhurt = !Cheats.Unhurt, 190);
        Switch("Endless silk", Studio.EndlessSilk, () => Studio.EndlessSilk = !Studio.EndlessSilk, 190);
        Switch("Endless tools", Cheats.EndlessTools, () => Cheats.EndlessTools = !Cheats.EndlessTools, 190);
        Switch("One hit kills", Cheats.OneHit, () => Cheats.OneHit = !Cheats.OneHit, 190);
        GUILayout.EndHorizontal();
        foreach (var s in Coop.Slots.ToList()) {
            Head(Launch.Name(s.Id));
            if (s.State == Presence.Dead) { GUILayout.BeginHorizontal(); GUILayout.Label("Is down", Paint.Text, GUILayout.Width(190), GUILayout.Height(34)); Switch("Get up", false, () => Cheats.Up(s), 150); GUILayout.EndHorizontal(); continue; }
            Count("Health", s.Health.ToString(), () => Cheats.Health(s, s.Health - 1), () => Cheats.Health(s, s.Health + 1));
            Count("Silk", s.Silk.ToString(), () => Cheats.Silk(s, -1), () => Cheats.Silk(s, 1));
            GUILayout.BeginHorizontal(); GUILayout.Space(190); Switch("Knock them down", false, () => Cheats.Down(s), 180); GUILayout.EndHorizontal();
        }
        if (!Coop.Joined) Note("Player 2 joins with Start on a second controller.");
        GUILayout.EndScrollView();
    }
    private static void Money(int n) { var h = HeroController.instance; if (n > 0) h.AddGeo(n); else h.TakeGeo(Math.Min(-n, PlayerData.instance.geo)); }

    private void ToolPage() {
        Head("Crest");
        var crests = ToolItemManager.GetAllCrests().Where(c => !c.IsHidden).ToList(); string now = PlayerData.instance.CurrentCrestID;
        Grid(crests, 6, c => c.name.Contains("_v") ? c.DisplayName + " " + c.name.Substring(c.name.Length - 1) : c.DisplayName.ToString(), c => Look(c.name == now), Cheats.Wear);
        GUILayout.BeginHorizontal(GUILayout.Height(44));
        Switch("Get all tools and crests", false, Cheats.OwnAll, 240); Switch("Take all tools off", false, Cheats.TakeOffAll, 200);
        GUILayout.EndHorizontal();
        Note("Click on a tool to put it on or take it off. It takes a free place of its kind, or replaces another one if there is none. Grey: not found yet; you get it with the click.", 44);
        scroll[4] = GUILayout.BeginScrollView(scroll[4]);
        foreach (var (type, name) in new[] { (ToolItemType.Skill, "Silk skills"), (ToolItemType.Red, "Red tools"), (ToolItemType.Blue, "Blue tools"), (ToolItemType.Yellow, "Yellow tools") }) {
            Head(name);
            Grid(Cheats.Tools(type), 4, t => t.DisplayName.ToString() + (t.name.StartsWith("WebShot ") ? " (" + t.name.Substring(8) + ")" : ""), t => t.IsEquipped ? Paint.Lit : t.IsUnlockedNotHidden ? Paint.Button : Paint.Faint, Cheats.Toggle, Wide - 20);
        }
        GUILayout.EndScrollView();
    }

    private void PicturePage() {
        Head("Hide");
        GUILayout.BeginHorizontal();
        Switch("Health, silk, prompts", Studio.HideDisplay, () => Studio.HideDisplay = !Studio.HideDisplay, 230);
        Switch("Names of places and bosses", Studio.HideTitles, () => Studio.HideTitles = !Studio.HideTitles, 260);
        Switch("Messages of the mod", Studio.HideMessages, () => Studio.HideMessages = !Studio.HideMessages, 230);
        GUILayout.EndHorizontal();
        Note($"{Studio.Keys[1].Key.Value} switches all three. The game's menus and talks stay visible.");
        Head("Sound");
        GUILayout.BeginHorizontal(); Switch("No music", Studio.NoMusic, () => Studio.NoMusic = !Studio.NoMusic, 230); GUILayout.EndHorizontal();
        Head("Speed of the game");
        GUILayout.BeginHorizontal();
        foreach (var (v, n) in new[] { (0f, "Frozen"), (0.1f, "10 %"), (0.3f, "30 %"), (0.5f, "50 %"), (1f, "Normal") }) Switch(n, Mathf.Approximately(Cheats.Speed, v), () => Cheats.Speed = v, 110);
        GUILayout.EndHorizontal();
        Head("Split screen");
        GUILayout.BeginHorizontal();
        Switch("Split the camera", Plugin.Split.Value, () => Plugin.Split.Value = !Plugin.Split.Value, 230);
        Switch("Zoom out automatically", Plugin.DynamicZoom.Value, () => Plugin.DynamicZoom.Value = !Plugin.DynamicZoom.Value, 230);
        Switch("Line: " + Plugin.Line.Value, false, () => Plugin.Line.Value = Plugin.Line.Value == Divider.Diagonal ? Divider.Straight : Divider.Diagonal, 200);
        GUILayout.EndHorizontal();
        Head("Recording");
        Note($"{Studio.Keys[7].Key.Value} starts and stops. The video has the size of the window ({Screen.width} x {Screen.height}), 60 pictures a second, and the sound of the game only.\nThis menu is never in it: recording pauses while it is open. The red light at the top isn't in the video either.", 80);
        if (Recorder.Last != "") Note("Last video: " + Recorder.Last, 44);
    }
}
