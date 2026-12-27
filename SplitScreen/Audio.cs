using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SplitScreen;

/// The game has one ear, on its camera. Sounds in the level should be as loud as they are for
/// whoever is nearest to them.
///
/// The ear can't be in several places, so instead a source that is nearer to a player than to the ear
/// gets its range stretched by the same factor. It then fades as if the ear were with that player.
public static class Ears {
    private class Range { public float Min, Max, SetMin, SetMax; }
    private static readonly Dictionary<AudioSource, Range> stretched = new();
    private static readonly List<AudioSource> gone = new();
    private static Transform ear;

    private static Transform Ear() {
        var gc = GameCameras.SilentInstance;
        if (ear == null && gc != null) { var l = gc.mainCamera.GetComponentInChildren<AudioListener>(); ear = l != null ? l.transform : gc.mainCamera.transform; }
        return ear;
    }

    /// How far it is from the nearest player, listening from where the ear would be if it were over them.
    private static float Nearest(Vector3 at) {
        float d = float.MaxValue;
        foreach (var s in Coop.Slots) {
            if (!s.Alive) continue;
            Vector3 p = s.Hero.transform.position; p.z = Ear().position.z;
            d = Mathf.Min(d, Vector3.Distance(p, at));
        }
        return d;
    }

    /// After the camera has been placed.
    public static void Frame() {
        if (!Coop.Joined || Ear() == null) { Release(); return; }
        gone.Clear();
        foreach (var p in stretched) if (p.Key == null || !p.Key.isActiveAndEnabled) gone.Add(p.Key);
        foreach (var a in gone) { Restore(a, stretched[a]); stretched.Remove(a); }
        foreach (var a in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) Fit(a);
    }

    private static void Fit(AudioSource a) {
        if (a.spatialBlend <= 0f) return;
        if (!stretched.TryGetValue(a, out var r)) stretched[a] = r = new Range { Min = a.minDistance, Max = a.maxDistance };
        // The game has given it another range in the meantime.
        else if (a.minDistance != r.SetMin || a.maxDistance != r.SetMax) { r.Min = a.minDistance; r.Max = a.maxDistance; }
        Vector3 at = a.transform.position;
        float near = Nearest(at), k = near > 0.01f ? Mathf.Max(1f, Vector3.Distance(Ear().position, at) / near) : 1f;
        a.maxDistance = r.Max * k; a.minDistance = r.Min * k; // the far one first: the near one can't pass it
        r.SetMin = a.minDistance; r.SetMax = a.maxDistance;
    }

    private static void Restore(AudioSource a, Range r) {
        if (a == null) return;
        a.minDistance = r.Min; a.maxDistance = r.Max;
    }

    private static void Release() {
        foreach (var p in stretched) Restore(p.Key, p.Value);
        stretched.Clear();
    }

    /// The game doesn't even start a sound that is out of the camera's earshot.
    [HarmonyPatch(typeof(AudioEventManager), nameof(AudioEventManager.TryPlayAudioClip))]
    private static class Earshot {
        private static void Prefix(AudioSource prefab, ref Vector3 position) {
            var gc = GameCameras.SilentInstance;
            if (!Coop.Joined || prefab == null || gc == null || Ear() == null) return;
            Vector3 camera = gc.mainCamera.transform.position;
            // The position is only used to measure this distance.
            if (Nearest(position) <= prefab.maxDistance && Vector3.Distance(camera, position) > prefab.maxDistance) position = camera;
        }
    }
}
