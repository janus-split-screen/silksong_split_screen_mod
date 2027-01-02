using System;
using System.Collections.Generic;
using UnityEngine;

namespace SplitScreen;

public enum OutlineColour { Cloak, White, Black, Red, Orange, Gold, Lime, Green, Teal, Blue, Purple, Pink, Grey }

/// A line around each player, for telling them apart: their current picture in one flat colour, a few times, each
/// nudged another way, behind them. A first attempt: only Hornet themselves, not what traps and scenes draw of them.
/// They are objects of their own, since whatever hangs on a Hornet gets copied and searched along with them.
public static class Outline {
    private const int Ways = 8;
    public static readonly float[] Widths = { 0.02f, 0.03f, 0.04f, 0.05f, 0.06f, 0.08f, 0.11f };
    public const int Usual = 3; // counted from 1, as the menu does
    public static readonly int[] Saturations = { 25, 50, 75, 100, 120 }; // more than 120 has nothing left to add

    private class Ring { public GameObject Root; public Material Flat; public readonly MeshFilter[] Meshes = new MeshFilter[Ways]; public readonly MeshRenderer[] Renderers = new MeshRenderer[Ways]; public float Width; }
    private static readonly Dictionary<Slot, Ring> all = new();
    private static Shader flat;
    private static readonly List<Slot> gone = new();

    /// Right before drawing.
    public static void Frame() {
        foreach (var s in Coop.Slots) {
            if (s.Hero == null || !s.Hero.TryGetComponent<MeshRenderer>(out var body) || !s.Hero.TryGetComponent<MeshFilter>(out var picture)) { Hide(s); continue; }
            float wanted = Plugin.Outlines.Value ? Widths[Plugin.OutlineWidth.Value - 1] : 0f;
            if (!all.TryGetValue(s, out var ring) || ring.Root == null) {
                if (wanted <= 0f) continue;
                if ((ring = Make()) == null) return;
                all[s] = ring;
            }
            // It grows out of them and back, also while the menu is open.
            ring.Width = Mathf.MoveTowards(ring.Width, wanted, Time.unscaledDeltaTime * 0.35f);
            var skin = body.sharedMaterial;
            bool on = ring.Width > 0f && body.enabled && !body.forceRenderingOff && body.gameObject.activeInHierarchy && skin != null;
            ring.Root.SetActive(on);
            if (!on) continue;
            ring.Flat.mainTexture = skin.mainTexture;
            ring.Flat.color = Colour(s.Id);
            ring.Flat.renderQueue = skin.renderQueue;
            var t = s.Hero.transform;
            float width = ring.Width * Zoom.Now; // as wide on the screen however far the camera is
            for (int i = 0; i < Ways; i++) {
                float a = i * Mathf.PI * 2f / Ways;
                var r = ring.Renderers[i];
                ring.Meshes[i].sharedMesh = picture.sharedMesh;
                r.gameObject.layer = s.Hero.gameObject.layer;
                r.sortingLayerID = body.sortingLayerID;
                r.sortingOrder = body.sortingOrder; // behind them by depth only: a step back in order would be behind the whole room
                r.transform.SetPositionAndRotation(t.position + new Vector3(Mathf.Cos(a) * width, Mathf.Sin(a) * width, 0.001f), t.rotation);
                r.transform.localScale = t.lossyScale;
            }
        }
        gone.Clear();
        foreach (var s in all.Keys) if (!Coop.Slots.Contains(s)) gone.Add(s);
        foreach (var s in gone) Remove(s);
    }

    /// While there is nothing to put them around.
    public static void Hide() { foreach (var s in all.Keys) Hide(s); }
    private static void Hide(Slot s) { if (all.TryGetValue(s, out var ring) && ring.Root != null) ring.Root.SetActive(false); }

    public static void Release() { foreach (var s in new List<Slot>(all.Keys)) Remove(s); }

    private static void Remove(Slot s) {
        var ring = all[s]; all.Remove(s);
        if (ring.Root != null) UnityEngine.Object.Destroy(ring.Root);
        UnityEngine.Object.Destroy(ring.Flat);
    }

    private static Ring Make() {
        // The shader Unity writes text with: one colour, shaped by the picture's transparency.
        if (flat == null && (flat = Shader.Find("GUI/Text Shader")) == null) return null;
        var ring = new Ring { Root = new GameObject("SplitScreen Outline"), Flat = new Material(flat) };
        UnityEngine.Object.DontDestroyOnLoad(ring.Root);
        for (int i = 0; i < Ways; i++) {
            var go = new GameObject("Edge");
            go.transform.SetParent(ring.Root.transform, false);
            ring.Meshes[i] = go.AddComponent<MeshFilter>();
            ring.Renderers[i] = go.AddComponent<MeshRenderer>();
            ring.Renderers[i].sharedMaterial = ring.Flat;
        }
        return ring;
    }

    private static Color Colour(int id) {
        var c = Plugin.OutlineColours[id].Value;
        if (c == OutlineColour.White) return Color.white;
        if (c == OutlineColour.Black) return Color.black;
        var cloak = c == OutlineColour.Cloak ? Plugin.Cloaks[id].Value : (Cloak) Enum.Parse(typeof(Cloak), c.ToString());
        return cloak == Cloak.Grey ? Color.grey : Color.HSVToRGB(Look.Hue(cloak), Mathf.Clamp01(0.85f * Plugin.OutlineSaturation.Value / 100f), 1f);
    }
}
