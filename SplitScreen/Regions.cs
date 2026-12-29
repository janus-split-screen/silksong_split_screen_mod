using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using TeamCherry.SharedUtils;
using UnityEngine;

namespace SplitScreen;

/// Places that do something to "the" Hornet who is in them: slides, cold, wind, salt water, maggots. They keep notes on one person only.
public static class Regions {
    private static Slot SlotOf(GameObject g) => g == null ? null : Coop.Slots.Find(s => s.Hero != null && s.Hero.gameObject == g);
    private static bool Has(TrackTriggerObjects t, Slot s) => s?.Hero != null && t.insideGameObjects.Contains(s.Hero.gameObject);

    // ---- slides and conveyor belts: one set of notes per player ---------------------------------

    private class Notes : Dictionary<Slot, object[]> { }
    private static readonly ConditionalWeakTable<MonoBehaviour, Notes> notes = new();
    private static readonly FieldInfo[] slide = ("inputDirection inputAccelerationDirection slopeSpeedMultiplier forcedSlideTimeLeft forcedRegularSlideTimeLeft jumpGraceTimeLeft slopeDot slopeNormal " +
        "currentSlideSpeed endedOnGround slideParticlesPosition isHeroInside isHeroAttached hc enviroListener body animator heroCollider wasAbove didSetEnviroOverride heroFeetDistance").Split(' ').Select(n => AccessTools.Field(typeof(SlideSurface), n)).Where(f => f != null).ToArray();
    private static readonly FieldInfo[] belt = "conveyorMovement hc hasEntered".Split(' ').Select(n => AccessTools.Field(typeof(ConveyorZone), n)).ToArray();
    private static bool busy;

    private static object[] Take(object from, FieldInfo[] fields) => fields.Select(f => f.GetValue(from)).ToArray();
    private static void Put(object to, FieldInfo[] fields, object[] values) { for (int i = 0; i < fields.Length; i++) fields[i].SetValue(to, values == null ? fields[i].FieldType.IsValueType ? Activator.CreateInstance(fields[i].FieldType) : null : values[i]); }

    [HarmonyPatch]
    private static class NotesPatch {
        private static IEnumerable<MethodBase> TargetMethods() =>
            new[] { "OnTriggerEnter2D", "OnTriggerStay2D", "OnTriggerExit2D", "Update", "FixedUpdate", "OnHeroInterrupted", "OnDisable", "OnDestroy" }.Select(n => (MethodBase) AccessTools.Method(typeof(SlideSurface), n))
            .Concat(new[] { "OnTriggerEnter2D", "OnTriggerExit2D", "OnDisable" }.Select(n => (MethodBase) AccessTools.Method(typeof(ConveyorZone), n)));
        private static bool Prefix(MonoBehaviour __instance, object[] __args, MethodBase __originalMethod) {
            if (!Coop.Joined || busy) return true;
            string name = __originalMethod.Name;
            Slot only = null;
            if (name.StartsWith("OnTrigger")) { only = Coop.Of(((Collider2D) __args[0]).transform); if (only == null) return __instance is ConveyorZone; }
            else if (name == "OnHeroInterrupted") only = Coop.Slots[Math.Min(Routing.Sender >= 0 ? Routing.Sender : Coop.Cur, Coop.Slots.Count - 1)];
            var all = notes.GetOrCreateValue(__instance);
            var fields = __instance is SlideSurface ? slide : belt;
            foreach (var s in Coop.Slots.ToArray()) {
                if (only != null && s != only) continue;
                bool other = s.Index > 0;
                if (other && !all.ContainsKey(s) && !name.StartsWith("OnTrigger") || s.Hero == null) continue;
                object[] mine = null; int count = SlideSurface._heroInsideCount; bool sliding = SlideSurface.IsHeroSliding;
                if (other) { mine = Take(__instance, fields); Put(__instance, fields, all.TryGetValue(s, out var v) ? v : null); }
                busy = true;
                try { Routing.RunFor(s, () => __originalMethod.Invoke(__instance, __args)); }
                catch (TargetInvocationException e) { throw e.InnerException ?? e; }
                finally {
                    busy = false;
                    if (other) { all[s] = Take(__instance, fields); Put(__instance, fields, mine); SlideSurface._heroInsideCount = count; SlideSurface.IsHeroSliding = sliding; }
                }
            }
            return false;
        }
    }

    private static T Note<T>(SlideSurface s, string field, Slot who) {
        int i = Array.FindIndex(slide, f => f.Name == field);
        if (who.Index == 0 || busy) return (T) slide[i].GetValue(s);
        return notes.TryGetValue(s, out var n) && n.TryGetValue(who, out var v) ? (T) v[i] : default;
    }
    private static bool AnySlide(Func<SlideSurface, bool> test) { foreach (var s in SlideSurface._slideSurfaces) if (s != null && test(s)) return true; return false; }

    [HarmonyPatch(typeof(SlideSurface), nameof(SlideSurface.IsHeroInside), MethodType.Getter)]
    private static class InsidePatch { private static void Postfix(ref bool __result) { if (Coop.Joined) __result = AnySlide(s => Note<bool>(s, "isHeroInside", Coop.Current)); } }
    [HarmonyPatch(typeof(SlideSurface), nameof(SlideSurface.IsInJumpGracePeriod), MethodType.Getter)]
    private static class GracePatch { private static void Postfix(ref bool __result) { if (Coop.Joined) __result = AnySlide(s => Note<float>(s, "jumpGraceTimeLeft", Coop.Current) > 0f); } }
    [HarmonyPatch(typeof(SlideSurface), nameof(SlideSurface.IsHeroSliding), MethodType.Getter)]
    private static class SlidingPatch { private static void Postfix(ref bool __result) { if (Coop.Joined && !busy) __result = AnySlide(s => Note<bool>(s, "isHeroAttached", Coop.Current)); } }
    /// Looks ahead of player 1.
    [HarmonyPatch(typeof(CameraTarget), nameof(CameraTarget.SetSliding))]
    private static class LeadPatch { private static bool Prefix() => !Coop.Joined || Coop.Cur == 0; }

    // ---- cold, deep salt, places without clinging or climbing, wind --------------------------------

    [HarmonyPatch(typeof(TrackTriggerObjects), nameof(TrackTriggerObjects.IsInside), MethodType.Getter)]
    private static class MinePatch {
        private static void Postfix(TrackTriggerObjects __instance, ref bool __result) { if (__result && Coop.Joined && __instance is FrostRegion or DeepSaltRegion) __result = Has(__instance, Coop.Current); }
    }
    [HarmonyPatch(typeof(NoClamberRegion), nameof(NoClamberRegion.IsClamberBlocked), MethodType.Getter)]
    private static class ClamberPatch { private static void Postfix(ref bool __result) { if (__result && Coop.Joined) __result = NoClamberRegion.InsideRegions.Any(r => r != null && Has(r, Coop.Current)); } }
    [HarmonyPatch(typeof(NoWallClingRegion), nameof(NoWallClingRegion.IsWallClingBlocked), MethodType.Getter)]
    private static class ClingPatch { private static void Postfix(ref bool __result) { if (__result && Coop.Joined) __result = NoWallClingRegion.InsideRegions.Any(r => r != null && Has(r, Coop.Current)); } }

    private static readonly HashSet<WindRegion> winds = new();
    [HarmonyPatch(typeof(TrackTriggerObjects), "OnEnable")]
    private static class WindPatch { private static void Postfix(TrackTriggerObjects __instance) { if (__instance is WindRegion w) winds.Add(w); } }
    /// The first who goes in is told. The others have to be as well.
    [HarmonyPatch(typeof(TrackTriggerObjects), "OnTriggerEnter2D")]
    private static class SecondPatch {
        private static void Prefix(TrackTriggerObjects __instance, out int __state) => __state = __instance.insideGameObjects.Count;
        private static void Postfix(TrackTriggerObjects __instance, Collider2D __0, int __state) {
            if (Coop.Joined && __state > 0 && __instance.insideGameObjects.Count > __state && __instance is FrostRegion f && Mathf.Abs(f.addOnEnter) > Mathf.Epsilon && SlotOf(__0.gameObject) is { } s) Routing.RunFor(s, () => s.Hero.AddFrost(f.addOnEnter));
        }
    }

    // ---- updrafts ------------------------------------------------------------------------------

    // One script for the whole stream: it tells whoever goes in first, and whoever it picks when somebody leaves.
    // So the streams are watched here, for each player.
    private static readonly HashSet<PlayMakerFSM> updrafts = new();
    private static readonly HashSet<Slot> blown = new();
    private static bool Updraft(Fsm f) => f?.Variables.FindFsmGameObject("Enter Region") != null && f.Variables.FindFsmFloat("Speed") != null;

    [HarmonyPatch(typeof(PlayMakerFSM), "Awake")]
    private static class UpdraftFoundPatch { private static void Postfix(PlayMakerFSM __instance) { if (Updraft(__instance.Fsm)) updrafts.Add(__instance); } }

    [HarmonyPatch]
    private static class UpdraftPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { nameof(HeroController.EnterUpdraft), nameof(HeroController.ExitUpdraft) }.Select(n => (MethodBase) AccessTools.Method(typeof(HeroController), n));
        private static bool Prefix() => !Coop.Joined || !Updraft(Routing.Running);
    }

    private static void Blow() {
        updrafts.RemoveWhere(u => u == null);
        blown.RemoveWhere(s => !Coop.Slots.Contains(s));
        foreach (var s in Coop.Slots) {
            if (s.Hero == null) continue;
            var stream = updrafts.FirstOrDefault(u => u.isActiveAndEnabled && u.ActiveStateName is "Active" or "Enter" or "Exit" or "Wait For Enter"
                && u.FsmVariables.FindFsmGameObject("Enter Region").Value is { } g && g != null && g.GetComponent<TrackTriggerObjects>() is { } t && Has(t, s));
            // Only on the way in and out: what the game takes away in between, such as when hurt, stays away.
            if (stream != null) { if (blown.Add(s) && !s.Hero.cState.inUpdraft) Routing.RunFor(s, () => s.Hero.EnterUpdraft(stream.FsmVariables.FindFsmFloat("Speed").Value)); }
            else if (blown.Remove(s)) Routing.RunFor(s, () => s.Hero.ResetUpdraft());
        }
    }

    public static void Tick() {
        if (!Coop.Joined) { blown.Clear(); return; }
        Blow();
        winds.RemoveWhere(w => w == null);
        int everywhere = WindRegion._insideWindyRegions;
        foreach (var w in winds) if (w.setHeroWindy && w.wasInside) everywhere--;
        foreach (var s in Coop.Slots) if (s.Hero != null) s.Hero.cState.inWindRegion = everywhere > 0 || winds.Any(w => w.setHeroWindy && w.isActiveAndEnabled && Has(w, s));
    }

    /// The dark is drawn around player 1, whose rim serves every view.
    [HarmonyPatch(typeof(DarknessRegion), nameof(DarknessRegion.SetDarknessLevel))]
    private static class DarkPatch {
        private static bool Prefix(int darknessLevel) { if (!Coop.Joined || Coop.Cur == 0) return true; Routing.RunFor(Coop.Slots[0], () => DarknessRegion.SetDarknessLevel(darknessLevel)); return false; }
    }

    // ---- salt water and maggots ---------------------------------------------------------------------

    public static bool Swims(SurfaceWaterRegion w, Slot s) => s.Alive && s.Hero.GetComponent<HeroWaterController>() is { IsInWater: true } && w.Bounds.Contains(new Vector3(s.Hero.transform.position.x, Mathf.Min(s.Hero.transform.position.y, w.Bounds.max.y - 0.01f), w.Bounds.center.z));

    [HarmonyPatch(typeof(SaltWater), "OnHeroEnteredWater")]
    private static class SaltInPatch {
        private static void Prefix(SaltWater __instance, out bool __state) => __state = __instance.insideHero;
        private static void Postfix(SaltWater __instance, HeroController hc, bool __state) { if (Coop.Joined && __state && __instance.insideHero != hc && __instance.IsActive) hc.EnteredSalt(); }
    }
    [HarmonyPatch(typeof(SaltWater), "OnHeroExitedWater")]
    private static class SaltOutPatch {
        private static bool Prefix(SaltWater __instance, HeroController hc) {
            if (!Coop.Joined || SaltWater.IsForced) return true;
            var still = Coop.Slots.Find(s => s.Hero != null && s.Hero != hc && Swims(__instance.surfaceWater, s));
            if (still == null) return true;
            __instance.insideHero = still.Hero;
            return false;
        }
    }
    [HarmonyPatch(typeof(SaltWater), nameof(SaltWater.IsInside))]
    private static class SaltPatch {
        private static void Postfix(ref bool __result, ref float maxSaltSpeed) {
            if (!__result || !Coop.Joined || SaltWater.IsForced || Coop.Current?.Hero?.GetComponent<HeroWaterController>() is { IsInWater: true }) return;
            __result = false; maxSaltSpeed = 0f;
        }
    }

    /// Every other player gets a swarm of their own.
    private static readonly Dictionary<(MaggotRegion, Slot), MaggotRegion> swarms = new();
    private static readonly Dictionary<MaggotRegion, Slot> whose = new();
    private static MaggotRegion Swarm(MaggotRegion from, Slot s) {
        if (swarms.TryGetValue((from, s), out var m) && m != null) return m;
        foreach (var dead in swarms.Where(p => p.Key.Item1 == null || p.Value == null).Select(p => p.Key).ToArray()) swarms.Remove(dead);
        foreach (var dead in whose.Keys.Where(k => k == null).ToArray()) whose.Remove(dead);
        var g = new GameObject(from.name + " " + (s.Id + 1)); g.SetActive(false);
        g.transform.SetParent(from.transform.parent, false); g.transform.position = from.transform.position;
        m = g.AddComponent<MaggotRegion>();
        foreach (var f in typeof(MaggotRegion).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) if (f.IsDefined(typeof(SerializeField), false)) f.SetValue(m, f.GetValue(from));
        m.overrideActive = new OverrideBool { IsEnabled = true, Value = false }; m.forceSwampColour = false; // it doesn't listen itself
        swarms[(from, s)] = m; whose[m] = s;
        g.SetActive(true);
        return m;
    }
    [HarmonyPatch]
    private static class SwarmPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { "OnHeroEnteredWater", "OnHeroExitedWater" }.Select(n => (MethodBase) AccessTools.Method(typeof(MaggotRegion), n));
        private static bool Prefix(MaggotRegion __instance, HeroController hc, MethodBase __originalMethod) {
            // Who went down in it and got up again enters twice.
            if (Coop.Joined && __originalMethod.Name == "OnHeroEnteredWater" && __instance.heroMaggotsRoutine != null) __instance.OnHeroExitedWater(hc);
            if (!Coop.Joined || whose.ContainsKey(__instance) || Coop.Slots.Find(s => s.Hero == hc) is not { Index: > 0 } who) return true;
            bool comes = __originalMethod.Name == "OnHeroEnteredWater";
            if (!comes && !swarms.ContainsKey((__instance, who))) return false;
            var m = Swarm(__instance, who);
            Routing.RunFor(who, () => { if (comes) m.OnHeroEnteredWater(hc); else m.OnHeroExitedWater(hc); });
            return false;
        }
    }
    [HarmonyPatch(typeof(MaggotRegion), nameof(MaggotRegion.IsInsideAny), MethodType.Getter)]
    private static class MaggotPatch {
        private static void Postfix(ref bool __result) { if (__result && Coop.Joined) __result = MaggotRegion._insideRegions.Any(r => r != null && (whose.TryGetValue(r, out var s) ? s : Coop.Slots[0]) == Coop.Current); }
    }

    // ---- playing the needolin ---------------------------------------------------------------------------

    /// The world listens to everybody who plays. Each Hornet has a stage of her own.
    private static HeroPerformanceRegion Stage(Slot s) => s?.Hero == null ? null : s.Hero.GetComponentInChildren<HeroPerformanceRegion>(true);
    /// The closest of those who play, or null.
    public static Slot Performer(Transform at) {
        Slot best = null; float d = float.MaxValue;
        if (at != null) foreach (var s in Coop.Slots) {
            if (s.Hero == null || !(s.Hero.cState.needolinPlayingMemory || Stage(s) is { isPerforming: true })) continue;
            float x = Vector2.Distance(at.position, s.Hero.transform.position);
            if (x < d) { d = x; best = s; }
        }
        return best;
    }
    [HarmonyPatch(typeof(HeroPerformanceRegion), nameof(HeroPerformanceRegion.IsPerforming), MethodType.Getter)]
    private static class PlayPatch {
        private static void Postfix(ref bool __result) { if (!__result && Coop.Joined) foreach (var s in Coop.Slots) if (Stage(s) is { isPerforming: true }) { __result = true; return; } }
    }
    [HarmonyPatch]
    private static class HeardPatch {
        private static bool again;
        private static IEnumerable<MethodBase> TargetMethods() => new[] { "GetAffectedState", "GetAffectedStateWithRadius", "IsPlayingInRange" }.Select(n => (MethodBase) AccessTools.Method(typeof(HeroPerformanceRegion), n));
        // Only of those who play: somebody who stands about would be heard as well.
        private static bool Prefix(object[] __args, MethodBase __originalMethod, ref object __result) {
            if (!Coop.Joined || again) return true;
            var was = HeroPerformanceRegion._instance;
            foreach (var s in Coop.Slots) {
                if (Stage(s) is not { isPerforming: true } r) continue;
                again = true; HeroPerformanceRegion._instance = r;
                try { __result = __originalMethod.Invoke(null, __args); } finally { again = false; HeroPerformanceRegion._instance = was; }
                if (Convert.ToInt32(__result) != 0) break;
            }
            return false;
        }
    }
}
