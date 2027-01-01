using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace SplitScreen;

/// Lifts, buttons, races and other things in a room that keep a note of one Hornet, or let go as soon as anybody leaves.
public static class Places {
    private static bool Has(TrackTriggerObjects t, Slot s) => t != null && s.Hero != null && t.insideGameObjects.Contains(s.Hero.gameObject);
    private static GameObject BodyOf(Slot s) => s.Hero.gameObject;

    // ---- platforms that carry whoever stands on them ---------------------------------------------

    private class Riders { public readonly HashSet<Slot> On = new(), Seen = new(), Falling = new(); public Slot Forced; }
    private static readonly ConditionalWeakTable<HeroPlatformStick, Riders> riders = new();
    private static readonly HashSet<HeroPlatformStick> sticks = new();
    private static Riders Of(HeroPlatformStick p) {
        if (riders.TryGetValue(p, out var r)) return r;
        riders.Add(p, r = new Riders());
        if (p.wasInside) { r.On.Add(Coop.Slots[0]); r.Seen.Add(Coop.Slots[0]); }
        return r;
    }

    private static void Carry(HeroPlatformStick p) {
        var r = Of(p);
        r.On.RemoveWhere(s => !Coop.Slots.Contains(s));
        r.Forced = p.isForcedTouching ? r.Forced ?? Routing.Toucher ?? Coop.Current : null;
        foreach (var s in Coop.Slots.ToArray()) {
            if (s.Hero == null) continue;
            bool on = !p.isInactive && s.State == Presence.Active && (r.On.Contains(s) || r.Forced == s), hangs = s.Hero.transform.parent == p.SetParent;
            if (on && !hangs) Coop.As(s, () => p.DoParent(s.Hero));
            else if (!on && hangs) Coop.As(s, () => p.DoDeparent(s.Hero));
        }
        p.wasInside = r.On.Contains(Coop.Slots[0]);
    }

    [HarmonyPatch(typeof(HeroPlatformStick), "OnEnable")]
    private static class StickPatch { private static void Postfix(HeroPlatformStick __instance) => sticks.Add(__instance); }
    [HarmonyPatch(typeof(HeroPlatformStick), "Refresh")]
    private static class CarryPatch { private static bool Prefix(HeroPlatformStick __instance) { if (!Coop.Joined) return true; Carry(__instance); return false; } }
    [HarmonyPatch(typeof(HeroPlatformStick), "OnInsideStateChanged")]
    private static class CabinPatch { private static bool Prefix() => !Coop.Joined; } // Ride looks who is inside
    [HarmonyPatch(typeof(HeroPlatformStick), nameof(HeroPlatformStick.ForceUnstick))]
    private static class UnstickPatch { private static void Prefix(HeroPlatformStick __instance) { if (!Coop.Joined) return; var r = Of(__instance); r.On.Clear(); r.Falling.Clear(); } }
    [HarmonyPatch(typeof(HeroPlatformStick), "OnCollisionEnter2D")]
    private static class LandPatch {
        private static bool Prefix(HeroPlatformStick __instance, Collision2D collision) {
            if (!Coop.Joined) return true;
            if (!__instance.insideTracker && Coop.Of(collision.gameObject.GetComponent<HeroController>()) is { } s && collision.GetSafeContact().Normal.y < 0f) Of(__instance).Falling.Add(s);
            return false;
        }
    }
    [HarmonyPatch(typeof(HeroPlatformStick), "OnCollisionExit2D")]
    private static class OffPatch {
        private static bool Prefix(HeroPlatformStick __instance, Collision2D collision) {
            if (!Coop.Joined) return true;
            if (__instance.insideTracker || Coop.Of(collision.gameObject.GetComponent<HeroController>()) is not { } s) return false;
            var r = Of(__instance); r.Falling.Remove(s); r.On.Remove(s);
            Carry(__instance);
            return false;
        }
    }

    private static void Ride() {
        sticks.RemoveWhere(p => p == null);
        foreach (var p in sticks.ToArray()) {
            if (!p.isActiveAndEnabled) continue;
            var r = Of(p); bool changed = false;
            if (p.insideTracker) foreach (var s in Coop.Slots) {
                bool now = Has(p.insideTracker, s);
                if (now == r.Seen.Contains(s)) continue;
                if (now) { r.Seen.Add(s); r.On.Add(s); } else { r.Seen.Remove(s); r.On.Remove(s); }
                changed = true;
            }
            else if (r.Falling.Count > 0) changed = r.Falling.RemoveWhere(s => { if (!Coop.Slots.Contains(s) || s.Hero == null) return true; if (!s.Hero.cState.onGround) return false; r.On.Add(s); return true; }) > 0;
            if (changed) Carry(p);
        }
    }

    /// Platforms of which Hornet uses one and everything else the other.
    [HarmonyPatch(typeof(HeroPlatformCollisionSplit), "Start")]
    private static class SplitPatch { private static void Postfix(HeroPlatformCollisionSplit __instance) { if (Coop.Joined) Split(__instance); } }
    [HarmonyPatch(typeof(HeroPlatformCollisionSplit), "OnOthersEnterDetectorEntered")]
    private static class OthersPatch { private static bool Prefix(Collider2D collider) => !Coop.Joined || Coop.Of(collider.transform) == null; }
    private static void Split(HeroPlatformCollisionSplit p) {
        if (p.othersPlatform) foreach (var s in Coop.Slots) if (s.Hero != null && s.Hero.col2d != null) Physics2D.IgnoreCollision(s.Hero.col2d, p.othersPlatform);
    }
    /// Somebody has joined in the middle of a room.
    public static void Arrived() { foreach (var p in Object.FindObjectsByType<HeroPlatformCollisionSplit>(FindObjectsSortMode.None)) Split(p); }

    /// Raised platforms come back for whoever is below, not for player 1 only.
    [HarmonyPatch]
    private static class CrankPatch {
        private static MethodBase TargetMethod() => AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(CrankPlat), "HitRoutine"));
        private static void Prefix(object __instance) {
            if (!Coop.Joined) return;
            Slot low = null;
            foreach (var s in Coop.Slots) if (s.State == Presence.Active && s.Hero != null && (low == null || s.Hero.transform.position.y < low.Hero.transform.position.y)) low = s;
            if (low != null) Scripts.Remind(__instance, low.Hero);
        }
    }

    /// The lift of the weavers takes whoever stands on its plate when it goes, not whoever has set it off and left.
    [HarmonyPatch(typeof(WeaverLift), "Teleport")]
    private static class LiftPatch {
        private static bool again;
        private static bool Prefix(WeaverLift __instance) {
            if (!Coop.Joined || again) return true;
            foreach (var plate in Object.FindObjectsByType<CollisionDepress>(FindObjectsSortMode.None)) {
                bool mine = false;
                for (int i = 0; i < plate.onDepress.GetPersistentEventCount(); i++) mine |= plate.onDepress.GetPersistentTarget(i) == __instance;
                if (!mine) continue;
                var on = Coop.Slots.Where(s => s.State == Presence.Active && s.Hero != null && plate.collided.Contains(s.Hero.col2d)).ToList();
                if (on.Count == 0) { __instance.CancelTransport(); return false; }
                again = true;
                try { Routing.Touched(on.Contains(Coop.Current) ? Coop.Current : on[0], __instance.Teleport); } finally { again = false; }
                return false;
            }
            return true;
        }
    }

    /// A lift called from afar jumps most of the way to spare the wait. With others in the game somebody may be on it
    /// or looking at it, so it drops there fast instead.
    [HarmonyPatch]
    private static class CallPatch {
        private static readonly ConditionalWeakTable<LiftControl, StrongBox<(float Y, int Frame)>> called = new();

        /// Heard before the game's own listener, which moves the lift.
        [HarmonyPatch(typeof(LiftControl), "Awake"), HarmonyPrefix]
        private static void Listen(LiftControl __instance, LiftControl.LiftStop[] ___stops) {
            foreach (var stop in ___stops)
                foreach (var plate in stop.CallPlates)
                    if (plate != null) plate.Activated += () => called.GetOrCreateValue(__instance).Value = (__instance.transform.position.y, Time.frameCount);
        }

        [HarmonyPatch(typeof(LiftControl), "MoveRoutine"), HarmonyPostfix]
        private static void Move(LiftControl __instance, ref IEnumerator __result) {
            if (Coop.Joined) __result = Drop(__instance, __result);
        }

        private static IEnumerator Drop(LiftControl lift, IEnumerator then) {
            var t = lift.transform;
            if (called.TryGetValue(lift, out var was) && was.Value.Frame == Time.frameCount && Mathf.Abs(t.position.y - was.Value.Y) > 0.1f) {
                float to = t.position.y, speed = 0f;
                var moved = AccessTools.Method(typeof(LiftControl), "PositionUpdated");
                t.SetPositionY(was.Value.Y);
                while (t.position.y != to) {
                    // About as Hornet falls, so that somebody on top stays with it.
                    speed = Mathf.Min(speed + 60f * Time.deltaTime, 25f);
                    t.SetPositionY(Mathf.MoveTowards(t.position.y, to, speed * Time.deltaTime));
                    moved.Invoke(lift, null);
                    yield return null;
                }
            }
            while (then.MoveNext()) yield return then.Current;
        }
    }

    // ---- what somebody has left while another one is still there --------------------------------------

    [HarmonyPatch]
    private static class StayPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[] {
            AccessTools.Method(typeof(SimpleButton), "OnTriggerExited"), AccessTools.Method(typeof(HeroVibrationRegion), "OnTriggerExited"),
            AccessTools.Method(typeof(MapSceneRegion), "OnTriggerExitEvent"), AccessTools.Method(typeof(TriggerEnterEventSubscribe), "SendExitedEvent") };
        private static bool Prefix(object __instance, Collider2D __0) => !Routing.Others(__instance switch {
            SimpleButton b => b.trigger, HeroVibrationRegion v => v.heroDetector, MapSceneRegion m => m.trigger, TriggerEnterEventSubscribe t => t.trigger.Value as TriggerEnterEvent, _ => null }, __0);
    }
    [HarmonyPatch(typeof(TimedEventCaller), nameof(TimedEventCaller.Stop))]
    private static class CallerPatch { private static bool Prefix(TimedEventCaller __instance) => !Coop.Joined || __instance.runOnEnable || Routing.Toucher == null || !__instance.runOnTrigger || On(__instance.runOnTrigger, Routing.Toucher) == null; }

    private static Slot On(Component area, Slot but) {
        var here = area.GetComponents<Collider2D>();
        return Coop.Slots.Find(s => s != but && s.State == Presence.Active && s.Hero != null && here.Any(c => c.isActiveAndEnabled && (c.IsTouching(s.Hero.col2d) || s.Hero.heroBox.TryGetComponent(out Collider2D box) && c.IsTouching(box))));
    }

    [HarmonyPatch(typeof(PressurePlateBase), "OnTouchEnd")]
    private static class PlatePatch {
        private static void Postfix(PressurePlateBase __instance, GameObject touchingPlayer) {
            if (!Coop.Joined || __instance.player != null) return;
            if (On(__instance.dropOnTrigger ? __instance.dropOnTrigger : __instance, Coop.Of(touchingPlayer.transform)) is { } s) __instance.player = BodyOf(s);
        }
    }

    /// A treadmill changes its speed as they run, and tells only the one who got on last.
    [HarmonyPatch(typeof(ConveyorBelt), "UpdateHero")]
    private static class BeltSpeedPatch {
        private static void Postfix(ConveyorBelt __instance) {
            if (!Coop.Joined || __instance.vertical || !__instance.TryGetComponent(out Collider2D belt)) return;
            foreach (var s in Coop.Slots) if (s.Alive && s.Hero != __instance.hc && s.Hero.cState.onConveyor && s.Hero.col2d.IsTouching(belt)) s.Hero.SetConveyorSpeed(__instance.speed * __instance.speedMultiplier);
        }
    }

    /// A belt knows one rider. Whoever steps off has to be let go of, and another one who stays on it takes their place.
    [HarmonyPatch(typeof(ConveyorBelt), "OnCollisionExit2D")]
    private static class BeltPatch {
        private static readonly FieldInfo boarded = AccessTools.Field(typeof(ConveyorBelt), "CapturedHero");
        private static void Prefix(ConveyorBelt __instance, Collision2D collision) {
            if (!Coop.Joined || collision.gameObject.GetComponent<HeroController>() is not { } h) return;
            __instance.hc = h; __instance.hcConveyorMove = h.GetComponent<ConveyorMovementHero>();
        }
        private static void Postfix(ConveyorBelt __instance, Collision2D collision) {
            if (!Coop.Joined || __instance.hc != null || collision.gameObject.GetComponent<HeroController>() is not { } gone) return;
            var here = __instance.GetComponents<Collider2D>();
            if (Coop.Slots.Find(s => s.Alive && s.Hero != gone && here.Any(c => c.IsTouching(s.Hero.col2d))) is not { } on) return;
            __instance.hc = on.Hero; __instance.hcConveyorMove = on.Hero.GetComponent<ConveyorMovementHero>();
            (boarded.GetValue(__instance) as System.Action<HeroController>)?.Invoke(on.Hero);
        }
    }

    /// The light of a place is on the whole screen. It stays while anybody is there.
    private static bool closing;
    [HarmonyPatch(typeof(SceneAppearanceRegion), "OnDisable")]
    private static class ClosePatch { private static void Prefix() => closing = true; private static void Finalizer() => closing = false; }
    [HarmonyPatch]
    private static class LightPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[] { AccessTools.Method(typeof(CustomSceneManager), "RemoveInsideAppearanceRegion"), AccessTools.Method(typeof(BloomOptimized), "RemoveInside") };
        private static bool Prefix(SceneAppearanceRegion __0) => !Coop.Joined || closing || __0 == null || !__0.insideObjs.Any(g => g != null && Coop.Of(g.transform) is { State: Presence.Active } s && s != Coop.Current && g == BodyOf(s));
    }

    /// Clouds that eat silk know the first who has come in.
    private static readonly ConditionalWeakTable<SilkAcidRegion, HashSet<HeroSilkAcid>> eaten = new();
    [HarmonyPatch(typeof(SilkAcidRegion), "Entered")]
    private static class AcidInPatch {
        private static void Prefix(SilkAcidRegion __instance, GameObject obj) {
            if (Coop.Joined && __instance.hero && obj.GetComponent<HeroSilkAcid>() is { } h && h != null && h != __instance.hero && eaten.GetOrCreateValue(__instance).Add(h)) h.AddInside(__instance);
        }
    }
    [HarmonyPatch(typeof(SilkAcidRegion), "OnTriggerExit2D")]
    private static class AcidOutPatch {
        private static bool Prefix(SilkAcidRegion __instance, Collider2D collision) {
            if (!Coop.Joined || collision.GetComponent<HeroSilkAcid>() is not { } h || h == null || !eaten.TryGetValue(__instance, out var more)) return true;
            more.RemoveWhere(m => m == null);
            if (more.Remove(h)) { h.RemoveInside(__instance); return false; }
            if (h != __instance.hero || more.Count == 0) return true;
            h.RemoveInside(__instance);
            __instance.hero = more.First(); more.Remove(__instance.hero);
            return false;
        }
    }
    [HarmonyPatch(typeof(SilkAcidRegion), nameof(SilkAcidRegion.Dispel))]
    private static class AcidEndPatch {
        private static void Postfix(SilkAcidRegion __instance) {
            if (!eaten.TryGetValue(__instance, out var more)) return;
            foreach (var h in more) if (h != null) h.RemoveInside(__instance);
            more.Clear();
        }
    }

    /// Places where the water does nothing to Hornet: to those who are in them.
    [HarmonyPatch(typeof(NoWaterInteractionRegion), nameof(NoWaterInteractionRegion.HeroInside), MethodType.Getter)]
    private static class DryPatch {
        private static void Postfix(ref bool __result) { if (__result && Coop.Joined) __result = NoWaterInteractionRegion.noWaterInteractionRegions.Any(r => r != null && r.heroColliders.Any(c => c != null && Coop.Of(c.transform) == Coop.Current)); }
    }

    // ---- washing maggots off --------------------------------------------------------------------------

    private static readonly HashSet<UnMaggotRegion> baths = new();
    private static readonly Dictionary<Slot, float> washed = new();
    [HarmonyPatch(typeof(UnMaggotRegion), "Start")]
    private static class BathPatch { private static void Postfix(UnMaggotRegion __instance) { if (!(__instance.maggotRegion && __instance.maggotRegion.IsActive)) baths.Add(__instance); } }
    private static bool Bathes(UnMaggotRegion b, Slot s) => b != null && b.isActiveAndEnabled && s.State == Presence.Active && s.Hero != null && (b.surfaceWater ? Regions.Swims(b.surfaceWater, s) : Has(b.alertRange, s));
    [HarmonyPatch(typeof(UnMaggotRegion), nameof(UnMaggotRegion.IsInsideAny), MethodType.Getter)]
    private static class BathedPatch {
        private static bool Prepare() => typeof(UnMaggotRegion).GetProperty("IsInsideAny") != null; // not in 1.1.33404
        private static void Postfix(ref bool __result) { if (__result && Coop.Joined) __result = baths.Any(b => Bathes(b, Coop.Current)); }
    }
    /// The bath itself washes one at a time, and stops when anybody gets out.
    private static void Wash() {
        baths.RemoveWhere(b => b == null);
        foreach (var s in Coop.Slots) {
            var bath = s.Hero != null && s.Hero.cState.isMaggoted ? baths.FirstOrDefault(b => Bathes(b, s)) : null;
            if (bath == null) { washed.Remove(s); continue; }
            washed[s] = (washed.TryGetValue(s, out float t) ? t : 0f) + Time.deltaTime;
            if (washed[s] < 1.2f) continue;
            washed.Remove(s);
            var at = s.Hero.transform.position;
            bath.maggotsBurstPrefab.Spawn(at); bath.maggotsBurstAudio.SpawnAndPlayOneShot(at);
            Routing.RunFor(s, () => MaggotRegion.SetIsMaggoted(false));
        }
    }

    // ---- races, challenges, parcels --------------------------------------------------------------------

    /// Whoever has started the race runs it. The others may be anywhere.
    private static Slot racer;
    [HarmonyPatch(typeof(SprintRaceController), nameof(SprintRaceController.StartTracking))]
    private static class RacePatch { private static void Prefix() => racer = Coop.Joined ? Routing.Talking ?? Coop.Current : null; }
    [HarmonyPatch(typeof(SprintRaceLapMarker), "OnTriggerEntered")]
    private static class RingPatch { private static bool Prefix(Collider2D col) => !Coop.Joined || racer == null || !Coop.Slots.Contains(racer) || Coop.Of(col.GetComponent<HeroController>()) is not { } s || s == racer; }

    /// Everybody who stands before a boss can challenge it, and nobody goes on being able to somewhere else.
    private static readonly HashSet<PlayMakerFSM> challenges = new();
    private static readonly HashSet<(PlayMakerFSM, Slot)> able = new();
    [HarmonyPatch(typeof(PlayMakerFSM), "Awake")]
    private static class ChallengePatch { private static void Postfix(PlayMakerFSM __instance) { if (__instance.FsmName == "Challenge" && __instance.FsmVariables.FindFsmGameObject("Taunt Region") != null) challenges.Add(__instance); } }
    private static void Challenge() {
        if (able.Count > 0) foreach (var gone in able.Where(a => a.Item1 == null || !Coop.Slots.Contains(a.Item2)).ToList()) { able.Remove(gone); Able(gone.Item2, false); }
        challenges.RemoveWhere(c => c == null);
        foreach (var c in challenges) {
            var region = c.isActiveAndEnabled && c.ActiveStateName == "In Region" ? c.FsmVariables.FindFsmGameObject("Taunt Region").Value : null;
            var walls = region != null ? region.GetComponents<Collider2D>() : new Collider2D[0];
            foreach (var s in Coop.Slots) {
                if (s.Hero == null) continue;
                bool now = s.State == Presence.Active && walls.Any(w => w.IsTouching(s.Hero.col2d));
                if (now ? able.Add((c, s)) : able.Remove((c, s))) Able(s, now);
            }
        }
    }
    private static void Able(Slot s, bool on) {
        if (s.Hero != null && FSMUtility.LocateFSM(s.Hero.gameObject, "Silk Specials") is { } f && f != null && f.FsmVariables.FindFsmBool("In Challenge Region") is { } b) b.Value = on;
    }

    /// A parcel that is in a hurry belongs to all of them, so it has one clock.
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.SetupDeliveryItems))]
    private static class ClockPatch {
        private static bool Prefix(HeroController __instance) {
            if (!Coop.Joined || __instance.currentTimedDeliveries != null) return true;
            var clock = Coop.Slots.Select(s => s.Hero).FirstOrDefault(h => h != null && h != __instance && h.currentTimedDeliveries != null);
            if (clock == null) return true;
            __instance.currentTimedDeliveries = clock.currentTimedDeliveries; // who has just joined doesn't wind it up again
            return false;
        }
        private static void Postfix(HeroController __instance) { if (Coop.Joined) foreach (var s in Coop.Slots) if (s.Hero != null) s.Hero.currentTimedDeliveries = __instance.currentTimedDeliveries; }
    }
    [HarmonyPatch(typeof(HeroController), "TickDeliveryItems")]
    private static class TickPatch { private static bool Prefix(HeroController __instance) => !Coop.Joined || Coop.Slots.Find(s => s.State == Presence.Active) is not { } first || first.Hero == __instance; }

    // ---- walls that a boss puts up without telling anybody ---------------------------------------------

    private static readonly HashSet<string> walls = new() { "Battle Roof", "Gates", "Wall L", "Wall R", "Gate L", "Gate R" };
    private static readonly List<GameObject> shut = new();
    [HarmonyPatch(typeof(ActivateGameObject), "DoActivateGameObject")]
    private static class ShutPatch {
        private static void Prefix(ActivateGameObject __instance, out GameObject __state) {
            __state = null;
            if (Coop.Joined && __instance.activate.Value && __instance.Fsm.GetOwnerDefaultTarget(__instance.gameObject) is { } g && g != null && !g.activeSelf && walls.Contains(g.name)) __state = g;
        }
        private static void Postfix(GameObject __state) {
            if (__state != null && __state.activeInHierarchy && __state.GetComponentsInChildren<Collider2D>().Any(c => c.gameObject.layer == 8 && !c.isTrigger)) shut.Add(__state);
        }
    }

    /// Enemies that wait for somebody to come near, or attack from afar, look at whoever is closest and not at player 1.
    [HarmonyPatch]
    private static class ThreadedPatch {
        private static readonly Dictionary<System.Type, FieldInfo> self = new();
        private static IEnumerable<MethodBase> TargetMethods() => new[] { "WaitForInRange", "ThreadAttackTest" }.Select(n => (MethodBase) AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(BlackThreadState), n)));
        private static void Prefix(object __instance, out Routing.Scope __state) {
            __state = default;
            if (!Coop.Joined) return;
            var type = __instance.GetType();
            if (!self.TryGetValue(type, out var f)) self[type] = f = AccessTools.Field(type, "<>4__this");
            if (f?.GetValue(__instance) is not BlackThreadState b || b == null) return;
            Routing.EnterScript(b, true, out __state);
            if (__state.On) Scripts.Remind(__instance, Coop.Current.Hero);
        }
        private static void Finalizer(Routing.Scope __state) => Routing.Back(__state);
    }

    public static void Tick() {
        if (!Coop.Joined) { shut.Clear(); washed.Clear(); return; }
        Ride(); Wash(); Challenge();
        if (shut.Count == 0) return;
        shut.RemoveAll(g => g == null);
        if (shut.Count > 0) Rules.GatesClose(null, shut);
        shut.Clear();
    }
}
