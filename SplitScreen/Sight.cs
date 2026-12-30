using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace SplitScreen;

/// A good deal of the game asks whether something is in the picture: thrown things are gone once they have left it, traps only
/// go off in it, enemies wake up and fall asleep by it. It asks the one camera, which is on player 1. Everybody's picture counts.
public static class Sight {
    /// Whether anybody sees it, or is about to: the picture is taken to be this wide and high from its middle, and more if it is zoomed out.
    public static bool Near(Vector2 at, float x, float y, float marginX, float marginY) {
        foreach (var s in Coop.Slots) if (s.State is Presence.Active or Presence.Waiting && s.Hero != null && Near(s, at, x, y, marginX, marginY)) return true;
        return false;
    }
    private static bool Near(Slot s, Vector2 at, float x, float y, float marginX, float marginY) {
        var d = at - Views.Middle(s);
        return Mathf.Abs(d.x) <= x * Zoom.Now + marginX && Mathf.Abs(d.y) <= y * Zoom.Now + marginY;
    }

    [HarmonyPatch(typeof(CheckOutOfCamera), "DoCheck")]
    private static class OutPatch {
        private static bool Prefix(CheckOutOfCamera __instance) {
            if (!Coop.Joined || !Coop.Playing || __instance.targetTransform == null) return true;
            var at = (Vector2) __instance.targetTransform.position; float m = __instance.margin.Value;
            // What a Hornet does herself is about her own picture.
            var own = Coop.Of(__instance.Fsm.GameObject.transform);
            bool seen = own is { Alive: true } ? Near(own, at, 15f, 9f, m, m) : Near(at, 15f, 9f, m, m);
            if (!seen && own == null) return true; // the camera may be somewhere else altogether, to show something
            var tell = seen ? __instance.insideEvent : __instance.outsideEvent;
            if (tell != null) __instance.Fsm.Event(tell);
            __instance.outsideBool.Value = !seen; __instance.insideBool.Value = seen;
            return false;
        }
    }
    [HarmonyPatch(typeof(Extensions), nameof(Extensions.IsWithinGameCameraBoundsDistance))]
    private static class BoundsPatch {
        private static void Postfix(Transform transform, Vector2 margins, ref bool __result) { if (!__result && Coop.Joined) __result = Near(transform.position, 15f, 9f, margins.x, margins.y); }
    }
    [HarmonyPatch(typeof(CameraInfoCache), nameof(CameraInfoCache.IsWithinBounds))]
    private static class CachePatch {
        private static void Postfix(Vector2 position, Vector2 buffer, ref bool __result) { if (!__result && Coop.Joined) __result = Near(position, Views.HX, Views.HY, buffer.x, buffer.y); }
    }
    [HarmonyPatch(typeof(ActionHelpers), nameof(ActionHelpers.IsVisible), typeof(GameObject), typeof(Camera), typeof(bool))]
    private static class VisiblePatch {
        private static void Postfix(GameObject go, Camera camera, ref bool __result) {
            if (!__result && Coop.Joined && go != null && GameCameras.SilentInstance is { } gc && camera == gc.mainCamera && go.GetComponent<Renderer>() != null) __result = Near(go.transform.position, Views.HX, Views.HY, 0f, 0f);
        }
    }
    /// Those who walk about begin to when the camera comes near.
    [HarmonyPatch(typeof(Walker), "UpdateWaitingForConditions")]
    private static class WalkerPatch {
        private static void Prefix(Walker __instance) {
            if (!Coop.Joined || __instance.didFulfilCameraDistanceCondition) return;
            foreach (var s in Coop.Slots) if (s.Alive && ((Vector2) __instance.transform.position - Views.Middle(s)).sqrMagnitude < 2200f) __instance.didFulfilCameraDistanceCondition = true; // 60 from a camera that stands 38 in front
        }
    }
    [HarmonyPatch(typeof(OffscreenCleanup), nameof(OffscreenCleanup.BatchedUpdate))]
    private static class CleanupPatch {
        private static bool Prefix(OffscreenCleanup __instance) {
            if (!Coop.Joined) return true;
            var d = __instance.offscreenDistance;
            if (!Near(__instance.transform.position, Views.HX, Views.HY, 2f * Views.HX * d.x, 2f * Views.HY * d.y)) return true;
            if (Near(__instance.transform.position, Views.HX, Views.HY, 0f, 0f)) __instance.hasBeenOnScreen = true;
            return false;
        }
    }
    private static bool Within(Vector2 at, float far) => Coop.Slots.Exists(s => s.State is Presence.Active or Presence.Waiting && s.Hero != null && Vector2.Distance(at, Views.Middle(s)) < far * Mathf.Max(1f, Zoom.Now));
    /// Thrown tools break at some distance from the camera.
    [HarmonyPatch(typeof(ToolBreakRangeHandler), "Update")]
    private static class BreakPatch {
        private static bool Prefix(ToolBreakRangeHandler __instance) {
            var t = __instance;
            if (!Coop.Joined || t.graceTimeLeft > 0f || !Within(t.transform.position, t.maxRange)) return true;
            if (t.wasOutsideRange) t.OnEnterRange.Invoke();
            t.OnInsideRange.Invoke();
            t.wasOutsideRange = false;
            return false;
        }
    }
    /// Enemies hear a noise only if they are more or less in the picture.
    [HarmonyPatch(typeof(CheckHeroPerformanceRegionBase), "OnNoiseCreated")]
    private static class NoisePatch {
        private static void Prefix(CheckHeroPerformanceRegionBase __instance, ref bool allowOffscreen) {
            if (!allowOffscreen && Coop.Joined && __instance.Fsm?.GameObject is { } g && g != null) allowOffscreen = Near(g.transform.position, Views.HX, Views.HY, 6f, 6f);
        }
    }
    /// How far it is to the side of the picture, for what is thrown right across it.
    [HarmonyPatch(typeof(GetCameraXEdgeDistanceForwardMin), nameof(GetCameraXEdgeDistanceForwardMin.OnEnter))]
    private static class EdgePatch {
        private static bool Prefix(GetCameraXEdgeDistanceForwardMin __instance) {
            var from = __instance.From.GetSafe(__instance);
            if (!Coop.Joined || from == null || Coop.Of(from.transform) is not { Alive: true } s) return true;
            float x = from.transform.position.x - Views.Middle(s).x, half = 8.3f * ForceCameraAspect.CurrentViewportAspect * Zoom.Now;
            float far = half + (s.Hero.cState.facingRight ? -x : x);
            __instance.StoreResult.Value = __instance.Min.IsNone ? far : Mathf.Max(far, __instance.Min.Value);
            __instance.Finish();
            return false;
        }
    }
}
