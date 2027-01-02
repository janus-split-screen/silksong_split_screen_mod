using HarmonyLib;
using UnityEngine;
using UnityEngine.Video;

namespace SplitScreen;

/// Riding the bell beast is a film, with a red Hornet in it. This lays the cloak over it in the colour of whoever asked for the ride.
/// The Seaswimmer's journey is the same kind of film with nobody to be seen in it.
public static class Ride {
    // Where in the film the cloak can be, from the bottom left. Nothing else there is pinkish red.
    private static readonly Rect part = new(0.28f, 0.40f, 0.34f, 0.36f);

    private static Slot rider;
    private static FastTravelCutscene film;
    private static VideoPlayer player;
    private static GameObject cloth;
    private static Texture2D picture;
    private static Material material;
    private static Mesh mesh;
    private static long frame;

    [HarmonyPatch(typeof(FastTravelCutscene), "Start")]
    private static class FilmPatch { private static void Prefix(FastTravelCutscene __instance) { Clear(); if (__instance is StagTravel && __instance.cinematicType == FastTravelCutscene.CinematicTypes.Normal) film = __instance; } }

    public static void Frame() {
        if (film == null) {
            if (cloth != null || picture != null) Clear();
            if (Routing.Talking is { } t) rider = t;
            return;
        }
        var target = film.cinematicSequence != null ? film.cinematicSequence.targetRenderer : null;
        if (target == null) return;
        var cloak = Plugin.Cloaks[(Coop.Slots.Contains(rider) ? rider : Coop.Slots[0]).Id].Value;
        if (player == null) player = target.GetComponent<VideoPlayer>();
        bool on = (cloak != Cloak.Red || Plugin.CloakSaturation.Value != 100) && target.enabled && player != null && player.texture != null && player.frame >= 0;
        if (cloth != null && cloth.activeSelf != on) cloth.SetActive(on);
        if (!on) return;
        if (cloth == null) { Make(target, player.texture); frame = -1; }
        if (player.frame == frame) return;
        frame = player.frame;
        Fetch(player.texture);
        Dye(cloak);
    }

    private static void Make(MeshRenderer target, Texture film) {
        picture = new Texture2D(Mathf.RoundToInt(film.width * part.width), Mathf.RoundToInt(film.height * part.height), TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        material = new Material(target.sharedMaterial) { mainTexture = picture };
        // The same corner of the same surface, so it is turned and mirrored like the film.
        var all = target.GetComponent<MeshFilter>().sharedMesh;
        var at = all.vertices; var uv = all.uv;
        Vector3 Corner(float u, float v) { int best = 0; for (int i = 1; i < uv.Length; i++) if ((uv[i] - new Vector2(u, v)).sqrMagnitude < (uv[best] - new Vector2(u, v)).sqrMagnitude) best = i; return at[best]; }
        Vector3 zero = Corner(0, 0), right = Corner(1, 0) - zero, up = Corner(0, 1) - zero;
        Vector3 Spot(float u, float v) => zero + right * u + up * v;
        mesh = new Mesh {
            vertices = new[] { Spot(part.xMin, part.yMin), Spot(part.xMax, part.yMin), Spot(part.xMin, part.yMax), Spot(part.xMax, part.yMax) },
            uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one }, colors = new[] { Color.white, Color.white, Color.white, Color.white },
            triangles = new[] { 0, 2, 1, 1, 2, 3 } };
        mesh.RecalculateBounds();
        cloth = new GameObject("SplitScreen Cloak") { layer = target.gameObject.layer };
        cloth.transform.SetParent(target.transform, false);
        cloth.transform.position += new Vector3(0, 0, -0.005f); // the black for fading is at -0.01
        cloth.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = cloth.AddComponent<MeshRenderer>();
        r.sharedMaterial = material; r.sortingLayerID = target.sortingLayerID; r.sortingOrder = target.sortingOrder;
    }

    private static void Fetch(Texture film) {
        var copy = RenderTexture.GetTemporary(picture.width, picture.height, 0, RenderTextureFormat.ARGB32);
        var was = RenderTexture.active;
        Graphics.Blit(film, copy, part.size, part.position);
        RenderTexture.active = copy;
        picture.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0, false);
        RenderTexture.active = was;
        RenderTexture.ReleaseTemporary(copy);
    }

    private static void Dye(Cloak cloak) {
        var pixels = picture.GetRawTextureData<Color32>();
        float turn = Look.Hue(cloak);
        for (int i = 0; i < pixels.Length; i++) {
            var p = pixels[i];
            int deep = p.r - p.g;
            // Pinkish red: green is the weakest, and blue not far above it. The bells are orange, the beast is nearly grey.
            if (deep < 12 || p.b <= p.g || p.b >= p.r) { pixels[i] = default; continue; }
            float full = (float) deep / p.r, pink = (float) (p.b - p.g) / deep;
            float much = Mathf.Clamp01((full - 0.2f) / 0.15f) * Mathf.Clamp01(pink / 0.12f) * Mathf.Clamp01((0.75f - pink) / 0.2f);
            if (much <= 0f) { pixels[i] = default; continue; }
            Color32 c;
            if (cloak == Cloak.Grey) { var g = (byte) (p.r * 0.3f + p.g * 0.59f + p.b * 0.11f); c = new Color32(g, g, g, 255); }
            else c = Color.HSVToRGB(Mathf.Repeat(1f - pink / 6f + turn, 1f), Mathf.Clamp01(full * Plugin.CloakSaturation.Value / 100f), p.r / 255f);
            c.a = (byte) (much * 255f);
            pixels[i] = c;
        }
        picture.Apply(false);
    }

    private static void Clear() {
        if (cloth != null) Object.Destroy(cloth);
        if (picture != null) Object.Destroy(picture);
        if (material != null) Object.Destroy(material);
        if (mesh != null) Object.Destroy(mesh);
        cloth = null; picture = null; material = null; mesh = null; player = null; film = null;
    }
}
