using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace SplitScreen;

/// Maggots, frost, fire and the like are pictures over the whole screen. Every Hornet gets one of their
/// own, and it is drawn over their part only.
public static class Overlays {
    private const int HudLayer = 5, OwnLayer = 6; // nothing else draws the second
    private class Own { public StatusVignette Vignette; public Renderer[][] Kinds; public Renderer[] All; }
    private static readonly Dictionary<int, Own> owns = new();
    private static int Key(Slot s) => s.Index == 0 ? 0 : s.Id + 100; // places in the row change when somebody leaves
    private static StatusVignette first;
    private static Camera lens;
    private static readonly List<GameObject> moved = new();

    [HarmonyPatch(typeof(StatusVignette), nameof(StatusVignette.GetInstance))]
    private static class Instance {
        private static void Postfix(ref StatusVignette __result) {
            if (__result == null || !Coop.Joined || Coop.Cur <= 0) return;
            __result = For(Key(Coop.Current), __result).Vignette;
        }
    }

    /// The fading of frost and salt looks the picture up again from inside, and is given player 1's.
    [HarmonyPatch]
    private static class Fading {
        private static MethodBase TargetMethod() => AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(StatusVignette), "ManualVignetteLerp"));
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code, MethodBase __originalMethod) {
            var own = AccessTools.Field(__originalMethod.DeclaringType, "<>4__this");
            var ask = AccessTools.Method(typeof(StatusVignette), "GetInstance");
            foreach (var c in code) {
                if (!c.Calls(ask)) { yield return c; continue; }
                yield return new CodeInstruction(OpCodes.Ldarg_0) { labels = c.labels, blocks = c.blocks };
                yield return new CodeInstruction(OpCodes.Ldfld, own);
            }
        }
    }

    private static Own For(int slot, StatusVignette original) {
        if (first == null) first = original;
        if (owns.TryGetValue(slot, out var own) && own.Vignette != null) return own;
        StatusVignette made;
        if (slot == 0) made = first;
        else {
            made = Object.Instantiate(first.gameObject, first.transform.parent).GetComponent<StatusVignette>();
            made.name = first.name;
            made.instancePriority = int.MinValue + 1; // never the one the game finds by itself
            foreach (var v in made.vignettes) if (v != null) v.gameObject.SetActive(false); // none of what player 1 has on
        }
        // What a camera of its own paints, like the ink, stays where that camera sees it.
        var painted = made.GetComponentsInChildren<Camera>(true).Select(c => c.transform.parent).ToArray();
        bool Shown(Renderer r) => !painted.Any(r.transform.IsChildOf);
        own = owns[slot] = new Own { Vignette = made, All = made.GetComponentsInChildren<Renderer>(true).Where(Shown).ToArray(), Kinds = new Renderer[made.vignettes.Length][] };
        for (int i = 0; i < made.vignettes.Length; i++) own.Kinds[i] = made.vignettes[i] != null ? made.vignettes[i].GetComponentsInChildren<Renderer>(true).Where(Shown).ToArray() : new Renderer[0];
        foreach (var r in own.All) if (r.gameObject.layer == HudLayer) { r.gameObject.layer = OwnLayer; moved.Add(r.gameObject); }
        return own;
    }

    /// Before the cameras draw. The first view is on the screen; the others are in their pictures.
    public static void Draw(Camera main, Camera hud, List<Slot> shown, List<RenderTexture> pictures, bool split) {
        if (first == null) {
            var found = StatusVignette.GetInstance();
            if (found == null) return;
            For(0, found);
        }
        if (!owns.ContainsKey(0)) For(0, first);
        foreach (var gone in new List<int>(owns.Keys)) if (gone > 0 && !Coop.Slots.Exists(s => Key(s) == gone)) {
            if (owns[gone].Vignette != null) Object.Destroy(owns[gone].Vignette.gameObject);
            owns.Remove(gone);
        }
        if (lens == null) {
            var go = new GameObject("SplitScreenOverlays");
            Object.DontDestroyOnLoad(go);
            lens = go.AddComponent<Camera>();
            lens.CopyFrom(hud);
            lens.cullingMask = 1 << OwnLayer; lens.clearFlags = CameraClearFlags.Depth; lens.depth = 55; // after the room, before the other views are laid over it
        }
        lens.transform.SetPositionAndRotation(hud.transform.position, hud.transform.rotation);
        lens.orthographicSize = hud.orthographicSize;
        if (split) for (int i = 1; i < shown.Count; i++) {
            if (i - 1 >= pictures.Count || pictures[i - 1] == null) continue;
            Wear(shown[i], split);
            lens.targetTexture = pictures[i - 1]; lens.rect = new Rect(0f, 0f, 1f, 1f);
            lens.Render();
        }
        Wear(split && shown.Count > 0 ? shown[0] : null, split);
        lens.targetTexture = main.targetTexture; lens.rect = main.rect;
        lens.enabled = true;
    }

    /// Shows what those in this view have on, everybody's if there is only one view. Two with the same get the stronger.
    private static void Wear(Slot view, bool split) {
        foreach (var own in owns.Values) if (own.Vignette != null) foreach (var r in own.All) if (r != null) r.forceRenderingOff = true;
        if (first == null) return;
        for (int kind = 0; kind < first.vignettes.Length; kind++) {
            Own best = null; float most = -1f;
            foreach (var s in Coop.Slots) {
                if (split && view != null && (s.Weight <= 0f || (s.View - view.View).sqrMagnitude >= Views.Same * Views.Same)) continue;
                if (!owns.TryGetValue(Key(s), out var own) || own.Vignette == null) continue;
                var v = own.Vignette.vignettes[kind];
                if (v == null || !v.gameObject.activeInHierarchy) continue;
                float much = Mathf.Max(own.Vignette.mixTValues[kind, 0], own.Vignette.mixTValues[kind, 1]);
                if (much > most) { most = much; best = own; }
            }
            if (best != null) foreach (var r in best.Kinds[kind]) if (r != null) r.forceRenderingOff = false;
        }
    }

    public static void Release() {
        foreach (var own in owns.Values) if (own.Vignette != null) {
            foreach (var r in own.All) if (r != null) r.forceRenderingOff = false;
            if (own.Vignette != first) Object.Destroy(own.Vignette.gameObject);
        }
        owns.Clear(); first = null;
        foreach (var g in moved) if (g != null) g.layer = HudLayer;
        moved.Clear();
        if (lens != null) Object.Destroy(lens.gameObject);
        lens = null;
    }
}
