using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace SplitScreen;

/// A player's health and silk display. Player 1 has the game's own; the others get a working copy of
/// it in another corner. Routing runs the copy in its player's context, so the game animates it by itself.
public class Panel {
    private static readonly List<Panel> all = new();

    private Slot slot;
    private GameObject mount; // null for the game's own
    public GameObject root;
    public PlayMakerFSM slide;
    public SilkSpool spool; private readonly BindOrbHudFrame ring;
    public readonly List<(PlayMakerFSM Fsm, int Number)> masks = new();
    private tk2dSprite frame; private Renderer orb;
    private float offset, born, silkWrong; private readonly Dictionary<PlayMakerFSM, float> wrong = new();

    public static Slot OwnerOf(Transform t) {
        foreach (var p in all) if (p.mount != null && t.IsChildOf(p.mount.transform)) return p.slot;
        return making != null && t.IsChildOf(making.Value.At) ? making.Value.Slot : null;
    }
    private static (Transform At, Slot Slot)? making;
    public static Panel Of(Slot s) { foreach (var p in all) if (p.slot == s && p.root != null) return p; return null; }

    /// The middle of somebody's crest on the screen, for OnGUI.
    public static bool Vessel(Slot s, out Vector2 at) {
        at = default;
        var p = Of(s); var cam = GameCameras.instance.hudCamera;
        if (p == null || p.orb == null || cam == null) return false;
        var v = cam.WorldToScreenPoint(p.orb.transform.position);
        at = new Vector2(v.x, Screen.height - v.y);
        return true;
    }

    private static PlayMakerFSM Find(Component c, string name) => c.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == name);

    private Panel(Slot s, GameObject hud, GameObject holder) {
        slot = s; root = hud; mount = holder; born = Time.time;
        slide = Find(hud.transform, "Slide Out"); spool = hud.GetComponentInChildren<SilkSpool>(true);
        var o = hud.transform.Find("Thread/Spool/Bind Orb");
        frame = o.GetComponent<tk2dSprite>(); ring = o.GetComponent<BindOrbHudFrame>(); orb = o.GetComponent<Renderer>();
        foreach (Transform t in hud.transform.Find("Health"))
            if (t.name.StartsWith("Health ") && t.name != "Health 2+" && Find(t, "health_display") is { } f) masks.Add((f, t.name == "Health 1" ? 1 : f.FsmVariables.GetFsmInt("Health Number").Value));
        all.Add(this);
    }

    private static void Create(Slot s, GameObject hud) {
        var outer = hud.transform.parent;
        var holder = new GameObject("Player Hud " + (s.Id + 1)) { layer = hud.layer };
        holder.SetActive(false);
        bool right = s.Id != 2, bottom = s.Id != 1; // 2: top right, 3: bottom left, 4: bottom right
        float middle = hud.transform.Find("Thread/Spool/Bind Orb").position.y - GameCameras.instance.hudCamera.transform.position.y;
        holder.transform.SetParent(outer, false);
        holder.transform.localScale = new Vector3(right ? -1f : 1f, 1f, 1f);
        float x = outer.position.x - GameCameras.instance.hudCamera.transform.position.x;
        holder.transform.position = new Vector3(outer.position.x - (right ? 2f * x : 0f), outer.position.y - (bottom ? 2f * middle - 0.9f : 0f), outer.position.z);
        var copy = Object.Instantiate(hud, holder.transform, false);
        copy.name = "Hud Canvas";
        Routing.Renamed(copy.transform);
        // Rosaries and the rest are shared, and only one may call itself the HUD.
        foreach (var n in new[] { "Counters", "Delivery Icon" }) if (copy.transform.Find(n) is { } shared) Object.DestroyImmediate(shared.gameObject);
        foreach (var c in copy.GetComponentsInChildren<HudCanvas>(true)) Object.DestroyImmediate(c);
        // What the game has made while it ran, the copy makes again.
        foreach (var t in copy.transform.Find("Health").Cast<Transform>().ToArray()) if (t.name.EndsWith("(Clone)")) Object.DestroyImmediate(t.gameObject);
        foreach (var c in copy.GetComponentsInChildren<SilkChunk>(true)) if (c != null && c.name.EndsWith("(Clone)")) Object.DestroyImmediate(c.gameObject);
        foreach (var f in copy.GetComponentsInChildren<PlayMakerFSM>(true)) {
            if (f == null) continue;
            if (f.FsmName == "Globalise") Object.DestroyImmediate(f);
            else if (f.FsmName == "blue_health_display") Object.DestroyImmediate(f.gameObject);
            else f.enabled = true; // they switch themselves off when nothing happens
        }
        foreach (var t in copy.GetComponentsInChildren<iTween>(true)) Object.DestroyImmediate(t);
        var own = SilkSpool.Instance;
        making = (holder.transform, s);
        int was = Routing.Sender;
        try { Coop.As(s, () => { Routing.Sender = s.Index; SilkSpool.Instance = null; holder.SetActive(true);
            // Icons that were hidden have never been awake in the copy, and would miss the first tool.
            foreach (var icon in copy.GetComponentsInChildren<RadialHudIcon>(true)) if (!icon.didAwake) { icon.gameObject.SetActive(true); icon.UpdateDisplay(); }
        }); } finally { Routing.Sender = was; SilkSpool.Instance = own; }
        var p = new Panel(s, copy, holder) { offset = outer.position.x };
        making = null;
        s.Spool = p.spool;
    }

    /// The names of bosses and places appear at the bottom, left or right. Where a display is, they stand above it.
    [HarmonyPatch(typeof(SetPosition), nameof(SetPosition.OnEnter))]
    private static class TitlePatch {
        private const float Height = 2.9f;
        private static void Postfix(SetPosition __instance) {
            if (!Coop.Joined || __instance.y.IsNone || __instance.Fsm.Name != "Area Title Control") return;
            var title = __instance.Fsm.GetOwnerDefaultTarget(__instance.gameObject);
            if (title == null || title.name != "Title Small") return;
            int corner = __instance.Fsm.Variables.GetFsmBool("Display Right").Value ? 3 : 2;
            if (all.Exists(p => p.mount != null && p.slot.Id == corner)) title.transform.localPosition += new Vector3(0f, Height, 0f);
        }
    }

    private static Vector3? home; private static Slot speaker; private static Vector2 shift; private static bool parted;
    /// The name of whom somebody talks to goes into their part of the screen. Those of places stay where they are.
    public static void Name(Camera hud) {
        var a = ManagerSingleton<AreaTitle>.UnsafeInstance;
        if (a == null) return;
        var t = a.transform; home ??= t.localPosition;
        if (hud == null) { t.localPosition = home.Value; speaker = null; return; }
        var f = a.gameObject.activeInHierarchy ? ActionHelpers.GetGameObjectFsm(a.gameObject, "Area Title Control") : null;
        bool npc = f != null && f.FsmVariables.FindFsmBool("NPC Title").Value;
        if (!npc) { speaker = null; shift = Vector2.zero; }
        else if ((speaker == null || parted != Views.Visible) && (Routing.Talking ?? speaker) is { } s) {
            bool right = f.FsmVariables.FindFsmBool("Display Right").Value;
            speaker = s; parted = Views.Visible; shift = Views.Corner(s, right);
            // Away from the corner of the screen there is no display to stand above.
            if (shift.y > 0f && all.Exists(p => p.mount != null && p.slot.Id == (right ? 3 : 2))) shift.y -= 2.9f;
        }
        t.position = t.parent.TransformPoint(home.Value) + (Vector3) (shift * (hud.orthographicSize / Views.HY));
    }

    private void Remove() {
        all.Remove(this);
        if (mount == null) return;
        slot.Spool = null;
        Object.Destroy(mount);
    }

    public static void Tick() {
        var cams = GameCameras.SilentInstance;
        for (int i = all.Count - 1; i >= 0; i--) {
            var p = all[i];
            if (p.root == null || !Coop.Joined || !Coop.Slots.Contains(p.slot) || p.mount != null && Mathf.Abs(p.offset - p.mount.transform.parent.position.x) > 0.01f) p.Remove();
        }
        if (!Coop.Joined || cams == null || cams.hudCanvasSlideOut == null) return;
        var hud = cams.hudCanvasSlideOut.gameObject;
        var own = Of(Coop.Slots[0]) ?? new Panel(Coop.Slots[0], hud, null);
        bool there = own.slide.ActiveStateName is "Idle" or "In";
        if (there && Coop.Playing) foreach (var s in Coop.Slots) if (s.Index > 0 && s.State is Presence.Active or Presence.Dead && Of(s) == null) { Create(s, hud); break; }
        foreach (var p in all) p.Update(own);
    }

    private static bool IsOut(PlayMakerFSM f) => f.ActiveStateName is "Out" or "Go Out" or "Go Out Instant";

    private void Update(Panel own) {
        if (mount != null) {
            if (slide.ActiveStateName is "Idle" or "In" or "Out" && IsOut(slide) != IsOut(own.slide)) slide.SendEvent(IsOut(own.slide) ? "OUT" : "IN");
            var c = Look.Of(slot.Id);
            if (frame.color != c) frame.color = c;
            // Its decoration belongs to the crest. The copy isn't told that it has appeared.
            if (ring != null && !ring.isActive && ring.animRoutine == null && ring.isActiveAndEnabled && own.ring is { isActive: true }) Routing.RunFor(slot, ring.AlreadyAppeared);
        }
        if (!Coop.Playing || slot.State == Presence.Following || Time.time < born + 4f) return;
        // The display follows announcements. If one went missing, put it right.
        foreach (var (f, n) in masks) {
            if (f == null || Loadout.Cursed(slot)) continue;
            int most = PlayerData.instance.CurrentMaxHealth;
            string now = f.ActiveStateName;
            bool whole = now is "Idle" or "Frosted Idle" or "Salted Idle";
            // Copies can stay in the state they begin with ("First Pause"), and then show nothing.
            bool many = (whole || now == "Empty") && n > most, few = now is "Inactive" or "First Pause" && n <= most;
            bool bad = many || few || whole && slot.Health < n || now == "Empty" && slot.Health >= n;
            wrong.TryGetValue(f, out float since);
            wrong[f] = since = bad ? since + Time.deltaTime : 0f;
            if (since > 1f) { wrong[f] = 0f; Plugin.Log.LogDebug($"Mask {n} of player {slot.Id + 1} was {now} at health {slot.Health}"); Routing.Run(f, slot, () => f.SetState(many ? "Inactive" : whole ? "Break?" : few ? "Idle Enter" : "Heal?")); }
        }
        int shows = spool.silkChunks.Count;
        silkWrong = shows != slot.Silk && spool.hasDrawnSpool ? silkWrong + Time.deltaTime : 0f;
        if (silkWrong > 1.5f) { silkWrong = 0f; Plugin.Log.LogDebug($"Silk of player {slot.Id + 1} showed {shows} instead of {slot.Silk}"); Routing.RunFor(slot, () => spool.RefreshSilk()); }
    }
}
