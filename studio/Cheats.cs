using System;
using System.Collections.Generic;
using System.Linq;
using GlobalEnums;
using HutongGames.PlayMaker;
using SplitScreen;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SplitScreenStudio;

/// What the players can do and have. All of it changes this save file only, like finding things does.
public static class Cheats {
    private static PlayerData d => PlayerData.instance;

    public static bool Unhurt { get => CheatManager.Invincibility == CheatManager.InvincibilityStates.FullInvincible; set => CheatManager.Invincibility = value ? CheatManager.InvincibilityStates.FullInvincible : CheatManager.InvincibilityStates.Off; }
    public static bool OneHit { get => CheatManager.NailDamage == CheatManager.NailDamageStates.InstaKill; set => CheatManager.NailDamage = value ? CheatManager.NailDamageStates.InstaKill : CheatManager.NailDamageStates.Normal; }
    public static bool EndlessTools { get => ToolItemManager.IsInfiniteToolUseEnabled; set => ToolItemManager.IsInfiniteToolUseEnabled = value; }
    /// The game multiplies this with its own, so hits and menus still stop the time.
    public static float Speed { get => TimeManager.DebugTimeScale; set => TimeManager.DebugTimeScale = value; }

    // ---- abilities ------------------------------------------------------------------------------------------------

    public static readonly (string Name, string Field)[] Abilities = {
        ("Swift Step", "hasDash"), ("Drifter's Cloak", "hasBrolly"), ("Cling Grip", "hasWalljump"), ("Clawline", "hasHarpoonDash"), ("Faydown Cloak", "hasDoubleJump"),
        ("Silk Soar", "hasSuperJump"), ("Needle Strike", "hasChargeSlash"), ("Needolin", "hasNeedolin"), ("Beastling Call", "UnlockedFastTravelTeleport"), ("Elegy of the Deep", "hasNeedolinMemoryPowerup") };
    public static bool Has(string field) => d.GetBool(field);
    public static void Set(string field, bool on) => d.SetBool(field, on);

    // ---- health and silk --------------------------------------------------------------------------------------------

    public static void Health(Slot s, int n) {
        if (!s.Alive) return;
        int now = s.Health; n = Mathf.Clamp(n, 1, d.CurrentMaxHealth);
        Coop.As(s, () => { if (n > now) s.Hero.AddHealth(n - now); else if (n < now) s.Hero.TakeHealth(now - n); });
    }
    public static void Silk(Slot s, int by) { if (s.Alive) Coop.As(s, () => { if (by > 0) s.Hero.AddSilk(by, false); else s.Hero.TakeSilk(-by); }); }

    /// As if something had hit them hard.
    public static void Down(Slot s) {
        if (!s.Alive || !Coop.Playing) return;
        bool safe = Unhurt; Unhurt = false;
        try { Coop.As(s, () => { s.Hero.cState.invulnerable = false; s.Hero.TakeDamage(s.Hero.gameObject, CollisionSide.other, 99, HazardType.ENEMY); }); } finally { Unhurt = safe; }
    }
    public static void Up(Slot s) { if (s.State == Presence.Dead) Rules.Appear(s, s.Hero.transform.position); Health(s, d.CurrentMaxHealth); }

    public static void HealAll() {
        if (!Coop.Playing) return;
        foreach (var s in Coop.Slots) { if (s.State == Presence.Dead) Up(s); else Health(s, d.CurrentMaxHealth); }
        FillSilk(true);
    }
    public static void FillSilk(bool say) {
        foreach (var s in Coop.Slots) if (s.Alive && s.Silk < d.CurrentSilkMax) Silk(s, d.CurrentSilkMax - s.Silk);
        if (say) Studio.Say("Everybody has full health and silk");
    }

    public static void Masks(int n) {
        d.maxHealth = d.maxHealthBase = n = Mathf.Clamp(n, 1, 10);
        foreach (var s in Coop.Slots) {
            if (s.Alive && s.Health > n) Health(s, n);
            var hud = Panel.Of(s)?.root ?? (s.Index == 0 ? GameCameras.instance.hudCanvasSlideOut.gameObject : null);
            if (hud == null) continue;
            foreach (Transform t in hud.transform.Find("Health")) {
                var f = t.GetComponents<PlayMakerFSM>().FirstOrDefault(x => x.FsmName == "health_display");
                if (f == null || t.name == "Health 2+") continue; // the game makes the others from that one
                int number = t.name == "Health 1" ? 1 : f.FsmVariables.GetFsmInt("Health Number").Value;
                bool shown = f.ActiveStateName != "Inactive";
                if (number > n == shown) { f.enabled = true; Routing.Run(f, s, () => f.SetState(number > n ? "Inactive" : "Idle Enter")); } // unused ones are switched off
            }
        }
        foreach (var s in Coop.Slots) Health(s, n);
    }
    public static void Spool(int n) {
        d.silkMax = Mathf.Clamp(n, 9, 18);
        if (d.IsSilkSpoolBroken) { d.IsSilkSpoolBroken = false; EventRegister.SendEvent(EventRegisterEvents.SpoolUnbroken); }
        foreach (var s in Coop.Slots) {
            var spool = Panel.Of(s)?.spool ?? (s.Index == 0 ? GameCameras.instance.silkSpool : null);
            if (spool != null) Routing.RunFor(s, () => { spool.DrawSpool(); spool.RefreshSilk(); });
        }
        FillSilk(false);
    }

    // ---- things ------------------------------------------------------------------------------------------------------

    public static IEnumerable<ToolItem> Tools(ToolItemType type) => ToolItemManager.GetAllTools().Where(t => t != null && t.Type == type);
    public static void Toggle(ToolItem t) {
        if (t.IsEquipped) { ToolItemManager.RemoveToolFromAllCrests(t); return; }
        Own(t);
        var crest = ToolItemManager.GetCrestByName(d.CurrentCrestID);
        if (crest == null || !crest.Slots.Any(s => s.Type == t.Type)) { Studio.Say("This crest has no place for " + t.DisplayName); return; }
        ToolItemManager.AutoEquip(t);
        ToolItemManager.SendEquippedChangedEvent(true);
    }
    private static void Own(ToolItem t) { if (!t.IsUnlockedNotHidden) t.Unlock(null, ToolItem.PopupFlags.None); }
    public static void Wear(ToolCrest c) { c.Unlock(); ToolItemManager.SetEquippedCrest(c.name); ToolItemManager.SendEquippedChangedEvent(true); }
    public static void OwnAll() {
        foreach (var t in ToolItemManager.GetAllTools().ToList()) if (t != null) Own(t);
        foreach (var c in ToolItemManager.GetAllCrests()) if (!c.IsHidden) c.Unlock();
        Studio.Say("You have all tools and crests");
    }
    public static void TakeOffAll() {
        var c = ToolItemManager.GetCrestByName(d.CurrentCrestID); if (c == null) return;
        ToolItemManager.SetEquippedTools(c.name, c.Slots.Select(_ => "").ToList());
        ToolItemManager.SendEquippedChangedEvent(true);
    }

    // ---- the room -------------------------------------------------------------------------------------------------------

    public static void RemoveEnemies() {
        int n = 0;
        foreach (var e in Object.FindObjectsByType<HealthManager>(FindObjectsSortMode.None)) if (e.hp > 0 && !e.isDead) { e.gameObject.SetActive(false); n++; }
        Studio.Say(n == 0 ? "No enemies here" : n == 1 ? "One enemy removed" : n + " enemies removed");
    }
}
