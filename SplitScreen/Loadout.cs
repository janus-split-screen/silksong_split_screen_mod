using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace SplitScreen;

/// Everybody wears their own crest, with their own tools and skills in it. What has been found is shared, and so are the
/// places in the crests that have been opened. Player 1's things are the ones in the save. The others' are swapped in
/// while the game looks through their eyes, and kept in a file of the mod's own next to its settings.
public class Loadout {
    public string Crest, Previous; public bool Temp; // Temp: a crest that a memory has put on them for as long as it lasts
    public ToolCrestsData Equips; public FloatingCrestSlotsData Extra;
    private PlayerData of;
    // What the game has worked out from those.
    private ToolItem[] bound; private bool boundOld = true, told; private string boundFor; private bool cursed;
    private int version; private readonly Dictionary<ToolItem, bool> cache = new();

    /// Several play, and everybody has their own.
    public static bool On { get; private set; }
    private static ToolItemManager tools => ManagerSingleton<ToolItemManager>.UnsafeInstance;
    private static bool Ready => PlayerData.HasInstance && tools != null;

    // ---- whose are in use ------------------------------------------------------------------------------------------

    private static int counter;
    private static int Next() => counter = Mathf.Max(counter, ToolItemManager.Version) + 1;

    private void Read(PlayerData d) {
        of = d; Crest = d.CurrentCrestID; Previous = d.PreviousCrestID; Temp = d.IsCurrentCrestTemp; Equips = d.ToolEquips; Extra = d.ExtraToolEquips;
        var m = tools; if (m == null) return;
        bound = m.boundAttackTools; boundOld = m.queueAttackToolsChanged; boundFor = m.previousEquippedCrest; told = !m.queueEquipsChanged;
        version = ToolItemManager.Version; cursed = ToolItemManager.IsCursed;
    }
    private void Write(PlayerData d) {
        d.CurrentCrestID = Crest; d.PreviousCrestID = Previous; d.IsCurrentCrestTemp = Temp; d.ToolEquips = Equips; d.ExtraToolEquips = Extra;
        var m = tools; if (m == null) return;
        m.boundAttackTools = bound ??= new ToolItem[3]; m.queueAttackToolsChanged = boundOld; m.previousEquippedCrest = boundFor; m.queueEquipsChanged = !told;
        ToolItemManager.Version = version; ToolItemManager.IsCursed = cursed;
    }

    /// Part of Coop.Use.
    public static void Swap(Slot a, Slot b, PlayerData d) {
        if (!On || a.Gear == null || b.Gear == null) return;
        if (a.Index > 0 && a.Gear.of != d || b.Index > 0 && b.Gear.of != d) { On = false; return; } // another game has been loaded. Tick sorts it out
        a.Gear.Read(d); b.Gear.Write(d);
    }

    public static string CrestOf(Slot s) => On && s.Gear != null && s.Index != Coop.Cur ? s.Gear.Crest : PlayerData.instance.CurrentCrestID;
    public static bool Cursed(Slot s) => CrestOf(s) == GlobalSettings.Gameplay.CursedCrest.name;

    // ---- joining, leaving, changing the option ------------------------------------------------------------------------

    private static readonly Dictionary<int, Loadout> kept = new(); // of players who have left
    private static PlayerData keptOf;

    private static void Begin(PlayerData d) {
        if (keptOf == d) return;
        keptOf = d; kept.Clear(); Load(d);
    }

    /// Somebody joins, and will be the last in the list. Called while player 1's things are in use.
    public static void Arrive(Slot s) {
        if (!Plugin.OwnTools.Value || !Ready) return;
        Coop.Slots[0].Gear ??= new Loadout();
        var d = PlayerData.instance;
        if (Coop.Cur == 0) Coop.Slots[0].Gear.Read(d);
        s.Gear = For(s, d);
        On = true;
    }

    private static Loadout For(Slot s, PlayerData d) {
        Begin(d);
        var first = Coop.Slots[0].Gear;
        if (!kept.TryGetValue(s.Id, out var g)) g = new Loadout { Crest = first.Crest, Previous = first.Previous, Temp = first.Temp, Equips = Copy(first.Equips), Extra = Copy(first.Extra) };
        kept.Remove(s.Id);
        g.of = d; g.version = Next(); g.boundOld = true; g.told = true; g.bound = null; g.cache.Clear();
        g.Fit(first);
        g.cursed = g.Crest == GlobalSettings.Gameplay.CursedCrest.name;
        return g;
    }

    public static void Leave(Slot s) { if (s.Gear != null) { kept[s.Id] = s.Gear; s.Gear = null; } }

    /// Only player 1's things from now on. They have to be the ones in use.
    private static void End() {
        On = false;
        foreach (var s in Coop.Slots) { if (s.Index > 0) Leave(s); s.Gear = null; }
        if (Ready) ToolItemManager.RefreshEquippedState();
    }

    private static float next;
    public static void Tick() {
        if (!Ready) return;
        var d = PlayerData.instance;
        if (!Coop.Joined) { if (On || Coop.Slots[0].Gear != null) End(); return; }
        bool want = Plugin.OwnTools.Value;
        if (want && (!On || Coop.Slots.Exists(s => s.Gear == null || s.Index > 0 && s.Gear.of != d))) {
            On = false;
            (Coop.Slots[0].Gear ??= new Loadout()).Read(d);
            foreach (var s in Coop.Slots) if (s.Index > 0 && (s.Gear == null || s.Gear.of != d)) s.Gear = For(s, d);
            On = true; Announce();
        } else if (!want && On) { End(); Announce(); }
        if (!On || Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.5f;
        Settle();
    }
    private static void Announce() { foreach (var s in Coop.Slots.ToArray()) if (s.Hero != null) Coop.As(s, () => Routing.RunFor(s, () => ToolItemManager.SendEquippedChangedEvent(true))); }

    /// Whoever still wears what the story has put on them, although it is over, and whatever isn't there any more.
    private static void Settle() {
        if (!On || Coop.Cur != 0) return;
        var first = Coop.Slots[0].Gear; first.Read(PlayerData.instance);
        foreach (var s in Coop.Slots) if (s.Index > 0 && s.Gear != null && s.Gear.Fit(first)) s.Gear.Renew();
        // Also what has changed without the game saying so, but not while somebody is still choosing.
        if (!PlayerData.instance.isInventoryOpen && Coop.Slots.Find(s => s.Hero != null && s.Gear is { told: false }) is { } late) Coop.As(late, () => ToolItemManager.SendEquippedChangedEvent());
    }
    private void Renew() { told = false; boundOld = true; cache.Clear(); version = Next(); cursed = Crest == GlobalSettings.Gameplay.CursedCrest.name; }

    // ---- what is shared ------------------------------------------------------------------------------------------------

    private static ToolCrest Known(string crest) => string.IsNullOrEmpty(crest) ? null : ToolItemManager.GetCrestByName(crest);
    private static bool Hidden(string crest) => Known(crest) is { IsHidden: true };
    private bool Forced => Temp || Hidden(Crest);

    private static ToolCrestsData Copy(ToolCrestsData from) {
        var to = new ToolCrestsData();
        foreach (var p in from.Enumerate()) { var c = p.Value; c.Slots = c.Slots?.ToList(); to.SetData(p.Key, c); }
        return to;
    }
    private static FloatingCrestSlotsData Copy(FloatingCrestSlotsData from) { var to = new FloatingCrestSlotsData(); foreach (var p in from.Enumerate()) to.SetData(p.Key, p.Value); return to; }

    private static bool Usable(string tool) => ToolItemManager.GetToolByName(tool) is { } t && t != null && t.IsUnlockedNotHidden;

    /// Takes over what player 1's save says has been found. True if that changes what they wear.
    private bool Fit(Loadout first) {
        bool changed = false;
        foreach (var p in first.Equips.Enumerate()) {
            var from = p.Value; var c = Equips.GetData(p.Key);
            bool write = c.IsUnlocked != from.IsUnlocked;
            c.IsUnlocked = from.IsUnlocked;
            if (from.Slots != null) {
                if (c.Slots == null) { c.Slots = new(); c.DisplayNewIndicator = from.DisplayNewIndicator; write = true; }
                // The inventory leaves what it showed last wherever a place is missing.
                while (c.Slots.Count < from.Slots.Count) { c.Slots.Add(default); write = true; }
                for (int i = 0; i < c.Slots.Count; i++) {
                    var slot = c.Slots[i]; bool open = i < from.Slots.Count ? from.Slots[i].IsUnlocked : slot.IsUnlocked, gone = !string.IsNullOrEmpty(slot.EquippedTool) && !Usable(slot.EquippedTool);
                    if (slot.IsUnlocked == open && !gone) continue;
                    slot.IsUnlocked = open; if (gone) { slot.EquippedTool = ""; if (p.Key == Crest) changed = true; }
                    c.Slots[i] = slot;
                }
            }
            if (write) Equips.SetData(p.Key, c);
        }
        foreach (var name in Extra.GetValidNames()) { var x = Extra.GetData(name); if (!string.IsNullOrEmpty(x.EquippedTool) && !Usable(x.EquippedTool)) { x.EquippedTool = ""; Extra.SetData(name, x); changed = true; } }
        if (Forced && !first.Forced) { Crest = Previous; Temp = false; changed = true; }
        // The story has put something on everybody, which they can't take off either.
        else if (first.Forced && Crest != first.Crest) { if (!Forced) Previous = Crest; Crest = first.Crest; Temp = first.Temp; changed = true; }
        if (!Forced) {
            var c = Known(Crest);
            if (c == null || !Equips.GetData(Crest).IsUnlocked) { Crest = first.Forced && Known(first.Previous) is { IsHidden: false } ? first.Previous : first.Crest; changed = true; }
            else while (c.upgradedVersion != null && first.Equips.GetData(c.upgradedVersion.name).IsUnlocked) { c = c.upgradedVersion; Crest = c.name; changed = true; }
        }
        return changed;
    }

    private static bool busy;
    /// The same for all the others, each through their own eyes.
    private static void Others(Action<Slot> what) {
        if (!On || busy) return;
        busy = true;
        var by = Coop.Current;
        try { foreach (var s in Coop.Slots.ToArray()) if (s != by && s.Gear != null) Coop.As(s, () => what(s)); } finally { busy = false; }
    }

    /// Found by one, found by all.
    [HarmonyPatch(typeof(ToolCrest), nameof(ToolCrest.Unlock))]
    private static class FoundPatch {
        private static void Prefix(ToolCrest __instance, out bool __state) => __state = On && !__instance.IsUnlocked;
        private static void Postfix(ToolCrest __instance, bool __state) { if (__state) Others(_ => __instance.Unlock()); }
    }
    [HarmonyPatch(typeof(InventoryToolCrestSlot), nameof(InventoryToolCrestSlot.SaveData), MethodType.Setter)]
    private static class OpenedPatch {
        private static void Postfix(InventoryToolCrestSlot __instance, ToolCrestsData.SlotData value) {
            if (!On || !value.IsUnlocked || __instance.setSavedDataOverride != null || __instance.Crest == null) return;
            string crest = __instance.Crest.name; int at = __instance.SlotIndex;
            Others(_ => {
                var all = PlayerData.instance.ToolEquips; var c = all.GetData(crest); c.Slots ??= new();
                while (c.Slots.Count <= at) c.Slots.Add(default);
                var slot = c.Slots[at]; slot.IsUnlocked = true; c.Slots[at] = slot; all.SetData(crest, c);
            });
        }
    }
    /// Gone for one, gone for all; and a better one takes the place of the old one wherever that was.
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.RemoveToolFromAllCrests))]
    private static class GonePatch { private static void Postfix(ToolItem tool) => Others(_ => ToolItemManager.RemoveToolFromAllCrests(tool)); }
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.ReplaceToolEquips), typeof(ToolItem), typeof(ToolItem))]
    private static class BetterPatch { private static void Postfix(ToolItem oldTool, ToolItem newTool) => Others(_ => ToolItemManager.ReplaceToolEquips(oldTool, newTool)); }
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.ResetPreviousCrest))]
    private static class ResetPatch { private static void Postfix() => Others(_ => ToolItemManager.ResetPreviousCrest()); }

    /// The story puts something on "the" Hornet: the curse, the rags of the Slab, the crests of a memory. On all of them, and
    /// off again. A crest somebody has found and binds to is only theirs.
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.AutoEquip), typeof(ToolCrest), typeof(bool), typeof(bool))]
    private static class StoryPatch {
        private static void Postfix(ToolCrest crest, bool markTemp, bool removeTools) {
            if (!On || busy) return;
            if (crest != null && (markTemp || crest.IsHidden)) Others(_ => ToolItemManager.AutoEquip(crest, markTemp, removeTools));
            else Others(s => { if (PlayerData.instance.IsCurrentCrestTemp || Hidden(PlayerData.instance.CurrentCrestID)) ToolItemManager.AutoEquip(null, false, false); });
        }
    }
    /// A shrine loads its room anew before it hands over the crest, and by then nobody knows who has bound to it.
    private static (ToolCrest Crest, int Id) won;
    [HarmonyPatch(typeof(HutongGames.PlayMaker.Actions.ShowToolCrestUIMsg), nameof(HutongGames.PlayMaker.Actions.ShowToolCrestUIMsg.OnEnter))]
    private static class WonPatch { private static void Prefix(HutongGames.PlayMaker.Actions.ShowToolCrestUIMsg __instance) { if (On) won = (__instance.Crest.Value as ToolCrest, Coop.Current.Id); } }
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.AutoEquip), typeof(ToolCrest), typeof(bool), typeof(bool))]
    private static class WinnerPatch {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(ToolCrest crest, bool markTemp, out int __state) {
            __state = -1;
            if (!On || busy || crest == null || markTemp || crest != won.Crest) return;
            won.Crest = null;
            if (Coop.ById(won.Id) is not { Hero: not null } s || s.Index == Coop.Cur) return;
            __state = Coop.Cur; Coop.Use(s.Index);
        }
        private static void Finalizer(int __state) { if (__state >= 0 && __state < Coop.Slots.Count) Coop.Use(__state); }
    }

    /// A new skill is put in place for whoever has found it, and for whoever has none there.
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.AutoEquip), typeof(ToolItem))]
    private static class SkillPatch {
        private static void Postfix(ToolItem tool) {
            if (tool == null || tool.Type != ToolItemType.Skill) return;
            Others(_ => { if (Known(PlayerData.instance.CurrentCrestID) is { IsHidden: false } && ToolItemManager.GetBoundAttackTool(AttackToolBinding.Neutral, ToolEquippedReadSource.Hud) == null) ToolItemManager.AutoEquip(tool); });
        }
    }

    // ---- what the game remembers about them ----------------------------------------------------------------------------

    /// Tools remember whether they are equipped until this number changes. It must never be the same for two players.
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.IncrementVersion))]
    private static class VersionPatch {
        private static bool Prefix() {
            ToolItemManager.Version = Next();
            if (On) foreach (var s in Coop.Slots) if (s.Index != Coop.Cur && s.Gear != null) s.Gear.version = Next();
            return false;
        }
    }
    private static Dictionary<ToolItem, bool> Cache() => On && Coop.Current.Gear is { } g ? g.cache : ToolItemManager.toolCache;
    [HarmonyPatch]
    private static class CachePatch {
        private static IEnumerable<MethodBase> TargetMethods() {
            yield return AccessTools.Method(typeof(ToolItemManager), nameof(ToolItemManager.IsToolEquipped), new[] { typeof(ToolItem), typeof(ToolEquippedReadSource) });
            yield return AccessTools.Method(typeof(ToolItemManager), nameof(ToolItemManager.UnequipTool));
            yield return AccessTools.Method(typeof(ToolItemManager), nameof(ToolItemManager.ReplaceToolEquips), new[] { typeof(ToolItem), typeof(ToolItem) });
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code, MethodBase original) {
            var field = AccessTools.Field(typeof(ToolItemManager), "toolCache"); int n = 0;
            foreach (var c in code) {
                if (c.opcode == OpCodes.Ldsfld && Equals(c.operand, field)) { c.opcode = OpCodes.Call; c.operand = AccessTools.Method(typeof(Loadout), nameof(Cache)); n++; }
                yield return c;
            }
            if (n == 0) Plugin.Log.LogError("Own tools: the game has changed (" + original.Name + ")");
        }
    }
    [HarmonyPatch(typeof(ToolItemManager), "ClearToolCache")]
    private static class ClearPatch { private static void Prefix() { if (On) foreach (var s in Coop.Slots) s.Gear?.cache.Clear(); } }
    /// Something to throw that a scene hands out takes the place of everybody's tools, and they get theirs back with it.
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.SetCustomToolOverride), typeof(ToolItem), typeof(int?))]
    private static class HandedPatch { private static void Postfix() { if (On) foreach (var s in Coop.Slots) if (s.Index != Coop.Cur && s.Gear != null) { s.Gear.boundOld = true; s.Gear.told = false; } } } // or their display keeps the old ones

    /// Only whoever has changed something hears of it. Hornet lets go of what a crest had built up then, which would take
    /// the others by surprise in the middle of a fight.
    private static bool telling; private static int refilling;
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.SendEquippedChangedEvent))]
    private static class TellPatch {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(bool force) {
            if (!On || telling || tools == null) return true;
            telling = true;
            try {
                foreach (var s in Coop.Slots.ToArray()) {
                    if (s.Gear == null || !(s.Index == Coop.Cur ? tools.queueEquipsChanged || force : !s.Gear.told || force && refilling == 0)) continue;
                    if (s.Hero == null) { if (s.Index != Coop.Cur) s.Gear.told = true; continue; } // still being loaded, and looks by itself
                    Routing.RunFor(s, () => ToolItemManager.SendEquippedChangedEvent(true));
                }
            } finally { telling = false; }
            return false;
        }
    }
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.TryReplenishTools))]
    private static class RefillPatch { private static void Prefix() => refilling++; private static void Finalizer() => refilling--; }

    // ---- things in the room --------------------------------------------------------------------------------------------

    /// Clockwork flies go when their owner takes them off, not when somebody else does without.
    [HarmonyPatch(typeof(ClockworkHatchling), "OnEquippedStateChanged")]
    private static class FlyPatch { private static bool Prefix(ClockworkHatchling __instance) => !On || Routing.OwnerOf(__instance.transform) is not { } o || o == Coop.Current; }

    private static Slot Wearer(ToolItemManager.ToolStatus of, Vector2 at) {
        Slot best = null; float d = float.MaxValue;
        foreach (var s in Coop.Slots) {
            if (!s.Alive) continue;
            bool has = false; int was = Coop.Cur; Coop.Use(s.Index); try { has = of.IsEquipped; } finally { Coop.Use(was); }
            float x = has ? Vector2.Distance(at, s.Hero.transform.position) : 0f;
            if (has && x < d) { d = x; best = s; }
        }
        return best;
    }
    /// Rosaries and shards fly to whoever wears the magnet.
    [HarmonyPatch(typeof(CurrencyObjectBase), "MagnetToolIsEquipped")]
    private static class MagnetPatch {
        private static void Postfix(CurrencyObjectBase __instance, ref bool __result) { if (On && !__result && __instance.hasMagnetTool) __result = Wearer(__instance.magnetToolStatus, __instance.transform.position) != null; }
    }
    [HarmonyPatch(typeof(CurrencyObjectBase), "OnFixedUpdate")]
    private static class PullPatch {
        private static void Prefix(CurrencyObjectBase __instance) {
            if (On && __instance.isAttracted && __instance.hasMagnetTool && !__instance.activated && Wearer(__instance.magnetToolStatus, __instance.transform.position) is { } s) __instance.hero = s.Hero.transform;
        }
    }

    // ---- what others want to know --------------------------------------------------------------------------------------

    private static void As(Slot s) { if (s != null && s.Hero != null && Coop.Slots.Contains(s)) Coop.Use(s.Index); }
    private static Slot Whose(Component c) => Coop.Of(c.transform) ?? Routing.OwnerOf(c.transform);

    /// What an enemy leaves behind depends on what its killer wears. Poison and fire kill in the name of whoever hit it last.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<HealthManager, Slot> hitters = new();
    [HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Hit))]
    private static class HitPatch {
        private static void Prefix(HealthManager __instance, HitInstance hitInstance, out int __state) {
            __state = Coop.Cur;
            if (!On || Routing.Striker(hitInstance) is not { } s) return;
            hitters.Remove(__instance); hitters.Add(__instance, s); As(s);
        }
        private static void Finalizer(int __state) { if (On && __state < Coop.Slots.Count) Coop.Use(__state); }
    }
    [HarmonyPatch]
    private static class KillPatch {
        private static IEnumerable<MethodBase> TargetMethods() {
            yield return AccessTools.Method(typeof(HealthManager), nameof(HealthManager.Die), new[] { typeof(float?), typeof(AttackTypes), typeof(NailElements), typeof(GameObject), typeof(bool), typeof(float), typeof(bool), typeof(bool) });
            yield return AccessTools.Method(typeof(HealthManager), nameof(HealthManager.DoStealHit));
        }
        private static void Prefix(HealthManager __instance, out int __state) { __state = Coop.Cur; if (On && hitters.TryGetValue(__instance, out var s)) As(s); }
        private static void Finalizer(int __state) { if (On && __state < Coop.Slots.Count) Coop.Use(__state); }
    }
    /// Whether something thrown is poisoned, or charged, is up to whoever has thrown it.
    [HarmonyPatch]
    private static class ThrownPatch {
        private static IEnumerable<MethodBase> TargetMethods() {
            yield return AccessTools.PropertyGetter(typeof(DamageEnemies), nameof(DamageEnemies.PoisonDamageTicks));
            yield return AccessTools.PropertyGetter(typeof(DamageEnemies), nameof(DamageEnemies.ZapDamageTicks));
            yield return AccessTools.Method(typeof(ToolPin), "CheckPoison");
            yield return AccessTools.Method(typeof(SimpleProjectile), "OnEnable");
            yield return AccessTools.Method(typeof(PoisonPouchEventCaller), "OnEnable");
            yield return AccessTools.Method(typeof(ClockworkHatchlingDummy), "OnEnable");
        }
        private static void Prefix(Component __instance, out int __state) { __state = Coop.Cur; if (On) As(Whose(__instance)); }
        private static void Finalizer(int __state) { if (On && __state < Coop.Slots.Count) Coop.Use(__state); }
    }
    /// Some creatures come, or stay away, if anybody wears something.
    [HarmonyPatch]
    private static class LurePatch {
        private static bool again;
        private static IEnumerable<MethodBase> TargetMethods() { yield return AccessTools.Method(typeof(Reelbug), nameof(Reelbug.GetHasToolAttraction)); yield return AccessTools.Method(typeof(Reelbug), nameof(Reelbug.GetHasToolRepulsion)); }
        private static void Postfix(object __instance, MethodBase __originalMethod, ref bool __result) {
            if (!On || again || __result) return;
            bool any = false; again = true;
            try { foreach (var s in Coop.Slots.ToArray()) if (!any && s.Gear != null) Coop.As(s, () => any = (bool) __originalMethod.Invoke(__instance, null)); } finally { again = false; }
            __result = any;
        }
    }

    /// The map is there for everybody, so one compass is enough. It shows where its wearer is: whoever has opened the map, if they wear one.
    private static Slot Compass() {
        var tool = GlobalSettings.Gameplay.CompassTool;
        if (tool == null) return null;
        bool Has(Slot s) { if (s == null || s.Hero == null) return false; bool r = false; Coop.As(s, () => r = tool.IsEquipped); return r; }
        return Has(Routing.Opener) ? Routing.Opener : Has(Coop.Current) ? Coop.Current : Coop.Slots.Find(Has);
    }
    [HarmonyPatch]
    private static class CompassPatch {
        private static IEnumerable<MethodBase> TargetMethods() { yield return AccessTools.Method(typeof(GameMap), "PositionCompassAndCorpseNoUpdate"); yield return AccessTools.Method(typeof(GameMap), nameof(GameMap.GetCompassPositionLocalBounds)); }
        private static void Prefix(out int __state) { __state = Coop.Cur; if (On) As(Compass()); }
        private static void Finalizer(int __state) { if (On && __state < Coop.Slots.Count) Coop.Use(__state); }
    }
    [HarmonyPatch(typeof(GameMap), "Update")]
    private static class NeedlePatch {
        private static void Postfix(GameMap __instance) {
            if (!On || !__instance.displayingCompass || Compass() is not { } s) return;
            var at = __instance.GetMapPosition(s.Hero.transform.position, __instance.currentScene, __instance.currentSceneObj, __instance.currentScenePos, __instance.currentSceneSize);
            __instance.compassIcon.transform.SetLocalPosition2D(new Vector3(at.x, at.y, -1f));
        }
    }

    // ---- the inventory -------------------------------------------------------------------------------------------------

    /// It shows and changes what whoever has opened it wears, also in what it does over several frames.
    [HarmonyPatch]
    private static class PagePatch {
        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static IEnumerable<MethodBase> TargetMethods() {
            foreach (var t in new[] { typeof(InventoryToolCrest), typeof(InventoryToolCrestList), typeof(InventoryToolCrestSlot), typeof(InventoryFloatingToolSlots), typeof(InventoryItemToolManager), typeof(InventoryItemTool), typeof(InventoryItemToolBase) }) {
                foreach (var m in t.GetMethods(Own)) if (!m.IsAbstract && !m.IsSpecialName && !m.IsGenericMethod && !m.Name.StartsWith("<") && m.Name != "OnValidate" && m.GetMethodBody() != null) yield return m;
                foreach (var n in t.GetNestedTypes(BindingFlags.NonPublic)) if (typeof(System.Collections.IEnumerator).IsAssignableFrom(n) && !n.IsGenericType) yield return AccessTools.Method(n, "MoveNext");
            }
        }
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(out int __state) {
            __state = -1;
            if (!On) return;
            int by = (Routing.Opener ?? Coop.Slots[0]).Index;
            if (by == Coop.Cur) return;
            __state = Coop.Cur; Coop.Use(by);
        }
        private static void Finalizer(int __state) { if (__state >= 0) Coop.Use(__state < Coop.Slots.Count ? __state : 0); }
    }

    // ---- keeping them ----------------------------------------------------------------------------------------------------

    /// The save is written on the side while the game goes on, and with it the mod's changing from one player to the
    /// next. So what is written is a picture of player 1 at this moment.
    [HarmonyPatch(typeof(SaveGameData), MethodType.Constructor, typeof(PlayerData), typeof(SceneData))]
    private static class PicturePatch {
        private static readonly MethodInfo clone = AccessTools.Method(typeof(object), "MemberwiseClone");
        private static void Postfix(SaveGameData __instance, PlayerData playerData) {
            if (!Coop.Joined || playerData == null || !PlayerData.HasInstance || playerData != PlayerData.instance) return;
            Coop.As(Coop.Slots[0], () => {
                var d = (PlayerData) clone.Invoke(playerData, null);
                d.ToolEquips = Copy(playerData.ToolEquips); d.ExtraToolEquips = Copy(playerData.ExtraToolEquips);
                __instance.playerData = d;
            });
            Save(playerData);
        }
    }

    private static string PathOf(PlayerData d) => Path.Combine(BepInEx.Paths.ConfigPath, "splitscreen.players", "save" + GameManager.instance.profileID + ".txt");

    // One line each: 2|crest|Reaper|Hunter, 2|tools|Reaper|a|b|c, 2|extra|Defend|a
    private static void Save(PlayerData d) {
        try {
            if (keptOf != d && !On) return; // nobody has had anything of their own yet
            Begin(d);
            var lines = new List<string>();
            var all = kept.ToDictionary(p => p.Key, p => p.Value);
            foreach (var s in Coop.Slots) if (s.Index > 0 && s.Gear != null && s.Gear.of == d) all[s.Id] = s.Gear;
            foreach (var p in all.OrderBy(p => p.Key)) {
                var g = p.Value; string who = (p.Key + 1).ToString();
                bool now = Coop.Cur > 0 && Coop.Slots[Coop.Cur].Gear == g; // what is in use has been changed since
                string crest = now ? d.CurrentCrestID : g.Crest, before = now ? d.PreviousCrestID : g.Previous; bool temp = now ? d.IsCurrentCrestTemp : g.Temp;
                lines.Add(string.Join("|", who, "crest", temp ? before : crest, temp ? "" : before));
                foreach (var c in (now ? d.ToolEquips : g.Equips).Enumerate()) if (c.Value.Slots != null && c.Value.Slots.Exists(x => !string.IsNullOrEmpty(x.EquippedTool))) lines.Add(string.Join("|", new[] { who, "tools", c.Key }.Concat(c.Value.Slots.Select(x => x.EquippedTool ?? ""))));
                foreach (var x in (now ? d.ExtraToolEquips : g.Extra).Enumerate()) if (!string.IsNullOrEmpty(x.Value.EquippedTool)) lines.Add(string.Join("|", who, "extra", x.Key, x.Value.EquippedTool));
            }
            string path = PathOf(d);
            if (lines.Count == 0) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path + ".new", lines);
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".new", path);
        } catch (Exception e) { Plugin.Log.LogWarning("Could not keep the other players' tools: " + e.Message); }
    }

    private static void Load(PlayerData d) {
        try {
            string path = PathOf(d);
            if (!File.Exists(path)) return;
            foreach (var line in File.ReadAllLines(path)) {
                var w = line.Split('|');
                if (w.Length < 4 || !int.TryParse(w[0], out int id) || id < 2 || id > Coop.Max) continue;
                if (!kept.TryGetValue(--id, out var g)) kept[id] = g = new Loadout { Equips = new ToolCrestsData(), Extra = new FloatingCrestSlotsData() };
                if (w[1] == "crest") { g.Crest = w[2]; g.Previous = w[3]; }
                else if (w[1] == "tools") g.Equips.SetData(w[2], new ToolCrestsData.Data { Slots = w.Skip(3).Select(t => new ToolCrestsData.SlotData { EquippedTool = t }).ToList() });
                else if (w[1] == "extra") g.Extra.SetData(w[2], new ToolCrestsData.SlotData { EquippedTool = w[3], IsUnlocked = true });
            }
        } catch (Exception e) { kept.Clear(); Plugin.Log.LogWarning("Could not read the other players' tools: " + e.Message); }
    }
}
