using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace SplitScreen;

/// Which tools there are is shared, how often each can still be used is not. Player 1's uses are the ones
/// in the save, the others' are only kept here.
public static class Ammo {
    /// By save data, or by the game's temporary counts while it uses those. Both go away with what they belong to.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Dictionary<(int Player, string Tool), int>> all = new();

    private static Dictionary<(int Player, string Tool), int> Counts(PlayerData d) => all.GetOrCreateValue((object) d.toolAmountsOverride ?? d);

    private static void Forget(PlayerData d, System.Func<(int Player, string Tool), bool> which) {
        var counts = Counts(d);
        foreach (var key in counts.Keys.Where(which).ToList()) counts.Remove(key);
    }

    [HarmonyPatch(typeof(PlayerData), nameof(PlayerData.GetToolData))]
    private static class GetPatch {
        private static void Postfix(PlayerData __instance, string toolName, ref ToolItemsData.Data __result) {
            if (!Coop.Joined || Coop.Cur == 0) return;
            var counts = Counts(__instance);
            var key = (Coop.Current.Id, toolName);
            // Somebody new has as many as player 1.
            if (!counts.TryGetValue(key, out int n)) counts[key] = n = __result.AmountLeft;
            __result.AmountLeft = n;
        }
    }

    [HarmonyPatch(typeof(PlayerData), nameof(PlayerData.SetToolData))]
    private static class SetPatch {
        private static void Prefix(PlayerData __instance, string toolName, ref ToolItemsData.Data data) {
            var saved = __instance.Tools.GetData(toolName);
            if (!saved.IsUnlocked && data.IsUnlocked) Forget(__instance, k => k.Tool == toolName); // new to everybody
            if (!Coop.Joined || Coop.Cur == 0) return;
            Counts(__instance)[(Coop.Current.Id, toolName)] = data.AmountLeft;
            // Player 1's stay as they are.
            data.AmountLeft = __instance.toolAmountsOverride != null && __instance.toolAmountsOverride.TryGetValue(toolName, out int n) ? n : saved.AmountLeft;
        }
    }

    /// Resting fills up everybody's, each at the usual price.
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.TryReplenishTools))]
    private static class ReplenishPatch {
        private static bool busy;
        private static void Postfix(bool doReplenish, ToolItemManager.ReplenishMethod method) {
            if (!doReplenish || busy || method == ToolItemManager.ReplenishMethod.QuickCraft) return;
            // Whoever isn't here gets as many as player 1 on coming back.
            Forget(PlayerData.instance, k => Coop.ById(k.Player) == null);
            if (!Coop.Joined) return;
            var by = Coop.Current;
            busy = true;
            try { foreach (var s in Coop.Slots) if (s != by) Coop.As(s, () => ToolItemManager.TryReplenishTools(true, ToolItemManager.ReplenishMethod.BenchSilent)); }
            finally { busy = false; }
        }
    }

    /// Everybody's display shows their own, although all of them hear of every change.
    [HarmonyPatch]
    private static class DisplayPatch {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new System.Reflection.MethodBase[] { AccessTools.Method(typeof(RadialHudIcon), "UpdateDisplay") };
        private static void Prefix(RadialHudIcon __instance, out int __state) {
            __state = Coop.Cur;
            if (Coop.Joined && __instance is ToolHudIcon) Coop.Use((Panel.OwnerOf(__instance.transform) ?? Coop.Slots[0]).Index);
        }
        private static void Finalizer(int __state) { if (Coop.Joined) Coop.Use(__state); }
    }

    /// Only whoever tried sees that it didn't work.
    [HarmonyPatch(typeof(ToolHudIcon), "OnBoundAttackToolFailed")]
    private static class FailedPatch {
        private static bool Prefix(ToolHudIcon __instance) => !Coop.Joined || (Panel.OwnerOf(__instance.transform) ?? Coop.Slots[0]) == Coop.Current;
    }

    /// Only so many tacks and the like may lie about, and the oldest break. Everybody's own, not those of the others.
    private class Thrower { public Slot Slot; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ToolItemLimiter, Thrower> throwers = new();
    [HarmonyPatch(typeof(ToolItemLimiter), "RecordSpawn")]
    private static class ThrownPatch { private static void Postfix(ToolItemLimiter __instance) { if (Coop.Joined) throwers.GetOrCreateValue(__instance).Slot = Coop.Current; } }
    [HarmonyPatch(typeof(ToolItemLimiter), nameof(ToolItemLimiter.ReportToolUsed))]
    private static class LimitPatch {
        private static void Prefix(ToolItem thrownTool, out System.Collections.Generic.List<ToolItemLimiter> __state) {
            __state = null;
            if (!Coop.Joined || !ToolItemLimiter._lookup.TryGetValue(thrownTool, out var all)) return;
            __state = new(all.ActiveLimiters);
            foreach (var t in __state) if (throwers.TryGetValue(t, out var by) && by.Slot != Coop.Current && Coop.Slots.Contains(by.Slot)) all.ActiveLimiters.Remove(t);
        }
        // Back in their places, without what has broken.
        private static void Finalizer(ToolItem thrownTool, System.Collections.Generic.List<ToolItemLimiter> __state) {
            if (__state == null || !ToolItemLimiter._lookup.TryGetValue(thrownTool, out var all)) return;
            all.ActiveLimiters.Clear();
            foreach (var t in __state) if (t != null && t.activeNode != null) t.activeNode = all.ActiveLimiters.AddLast(t);
        }
    }
}
