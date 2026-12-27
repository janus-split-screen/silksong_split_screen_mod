using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace SplitScreen;

/// Flowers to dive onto. They were made for one Hornet: what they were hit with goes onto one list for
/// all of them, and whichever flower looks first bounces "the" Hornet off the flower nearest to her.
public static class Bounce {
    private static readonly Dictionary<BouncePod, Slot> pulling = new(); // whom a flower is pulling towards it
    /// Set while one player's hits are dealt with: Scripts leaves the context alone then.
    public static bool Dealing { get; private set; }
    private static readonly System.Reflection.FieldInfo Routines = AccessTools.Field(typeof(BouncePod), "bouncePullRoutines");

    private static Slot By(HitInstance hit) => hit.Source == null ? null : Coop.Of(hit.Source.transform) ?? Routing.OwnerOf(hit.Source.transform);

    /// Everybody's hits are dealt with on their own, as theirs.
    [HarmonyPatch(typeof(BouncePod), "LateUpdate")]
    private static class QueuePatch {
        private static bool Prefix(BouncePod __instance) {
            if (!Coop.Joined || Dealing || BouncePod._queuedBounceHits.Count + BouncePod._queuedInertHits.Count == 0) return true;
            var bounces = BouncePod._queuedBounceHits.ToList(); var others = BouncePod._queuedInertHits.ToList();
            Dealing = true;
            try {
                foreach (var s in Coop.Slots.ToArray()) {
                    BouncePod._queuedBounceHits.Clear(); BouncePod._queuedInertHits.Clear();
                    // A hit that is nobody's goes to player 1, as without the mod.
                    BouncePod._queuedBounceHits.AddRange(bounces.Where(q => (By(q.hit) ?? Coop.Slots[0]) == s));
                    BouncePod._queuedInertHits.AddRange(others.Where(q => (By(q.hit) ?? Coop.Slots[0]) == s));
                    if (s.Hero == null || BouncePod._queuedBounceHits.Count + BouncePod._queuedInertHits.Count == 0) continue;
                    // The game takes bounces first and throws the rest away.
                    Routing.RunFor(s, () => __instance.LateUpdate());
                }
            } finally {
                Dealing = false;
                BouncePod._queuedBounceHits.Clear(); BouncePod._queuedInertHits.Clear();
            }
            return false;
        }
    }

    // ---- a used flower ---------------------------------------------------------------------------

    /// Until when a flower is closed to each player. The game shuts it to "the" Hornet for a moment after
    /// she has used it, which mustn't keep out somebody who comes along just after.
    private static readonly Dictionary<(BouncePod, Slot), float> used = new();

    private static void Used(BouncePod pod) {
        if (!Coop.Joined || !pod.hitInert) return;
        used[(pod, Coop.Current)] = Time.time + pod.hitInertTime;
        if (pod.collider != null && !pod.isBroken && pod.IsActive) pod.collider.enabled = true; // for the others
    }

    [HarmonyPatch(typeof(BouncePod), "SendInertHit")]
    private static class SidePatch { private static void Postfix(BouncePod __instance) => Used(__instance); }

    [HarmonyPatch]
    private static class OpenPatch {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[] { "Hit", "WillRespond" }.Select(n => (System.Reflection.MethodBase) AccessTools.Method(typeof(BouncePod), n));
        private static void Prefix(BouncePod __instance, HitInstance damageInstance, out float __state) {
            __state = 0f;
            if (!Coop.Joined || __instance.inertTimeLeft <= 0f || By(damageInstance) is not { } s || used.TryGetValue((__instance, s), out var until) && Time.time < until) return;
            __state = __instance.inertTimeLeft; __instance.inertTimeLeft = 0f;
        }
        // It still has to open and look it, unless this hit has closed it anew.
        private static void Finalizer(BouncePod __instance, float __state) { if (__state > 0f && __instance.inertTimeLeft <= 0f) __instance.inertTimeLeft = __state; }
    }

    /// A flower stops its last pull when it starts one. Not when that one is somebody else's, who would never get their bounce.
    [HarmonyPatch(typeof(BouncePod), "DoBounce")]
    private static class PullPatch {
        private static void Postfix(BouncePod __instance) => Used(__instance);
        private static void Prefix(BouncePod __instance) {
            if (!Coop.Joined) return;
            if (pulling.TryGetValue(__instance, out var s) && s != Coop.Current) {
                var list = Routines.GetValue(__instance); // a Stack, which the build can't name
                AccessTools.Method(list.GetType(), "Clear").Invoke(list, null);
                __instance.doingBouncePull = false;
            }
            pulling[__instance] = Coop.Current;
        }
    }
}
