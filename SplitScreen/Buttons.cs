using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InControl;

namespace SplitScreen;

/// Everybody can have their own buttons. Until they change some, the others have player 1's. The game's own page for it
/// belongs to whoever has opened the pause menu.
public static class Buttons {
    // In the order in which they are kept in the settings.
    private static readonly Func<HeroActions, PlayerAction>[] actions = {
        a => a.Jump, a => a.Attack, a => a.Dash, a => a.Cast, a => a.SuperDash, a => a.DreamNail, a => a.QuickMap, a => a.QuickCast, a => a.Taunt };

    private static BepInEx.Configuration.ConfigEntry<string> Kept(Slot s) => Plugin.Buttons[s.Id];
    public static bool Own(Slot s) => s.Id > 0 && Read(Kept(s).Value) != null;

    private static InputControlType[] Read(string text) {
        var words = (text ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != actions.Length) return null;
        var all = new InputControlType[words.Length];
        for (int i = 0; i < words.Length; i++) if (!Enum.TryParse(words[i], true, out all[i])) return null;
        return all;
    }
    private static InputControlType Bound(PlayerAction a) { foreach (var b in a.Bindings) if (b is DeviceBindingSource d) return d.Control; return InputControlType.None; }

    /// After they have been given player 1's.
    public static void Apply(Slot s, HeroActions to) {
        if (s == null || s.Id == 0 || Read(Kept(s).Value) is not { } own) return;
        Set(to, own);
    }
    private static void Set(HeroActions to, InputControlType[] own) {
        foreach (var of in actions) of(to).ClearBindings();
        for (int i = 0; i < own.Length; i++) if (own[i] != InputControlType.None) actions[i](to).AddBinding(new DeviceBindingSource(own[i]));
    }
    private static void Keep(Slot s) => Kept(s).Value = string.Join(", ", actions.Select(of => Bound(of(s.Actions)).ToString()));

    /// Between player 1's and their own, which begin as a copy.
    public static void Switch(Slot s) {
        if (Own(s)) { Kept(s).Value = ""; Controls.Renew(s); } else Keep(s);
    }

    /// Whose buttons the page changes, or null if those are player 1's, as always.
    public static Slot Editor => Coop.Joined && Coop.Pauser is { Index: > 0, Actions: not null } s && Coop.Slots.Contains(s) && GameManager.UnsafeInstance is { isPaused: true } ? s : null;

    [HarmonyPatch]
    private static class PagePatch {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() =>
            new[] { "ShowCurrentBinding", "ListenForNewButton", "StopActionListening", "AbortRebind", "OnBindingFound", "OnBindingAdded", "OnBindingRejected" }.Select(n => (System.Reflection.MethodBase) AccessTools.Method(typeof(MappableControllerButton), n));
        public struct Was { public int Cur; public List<PlayerAction> All; public bool On; }
        private static void Prefix(MappableControllerButton __instance, out Was __state) {
            __state = default;
            if (!__instance.active || __instance.ih == null) return;
            var ih = __instance.ih; var s = Editor;
            __state = new Was { On = true, Cur = Coop.Cur, All = ih.MappableControllerActions };
            Coop.Use(s?.Index ?? 0);
            __instance.playerAction = ih.ActionButtonToPlayerAction(__instance.actionButtonType);
            // Two that change places have to be the same player's.
            if (s != null) { var a = s.Actions; ih.MappableControllerActions = actions.Select(of => of(a)).ToList(); }
        }
        private static void Finalizer(MappableControllerButton __instance, Was __state) {
            if (!__state.On) return;
            __instance.ih.MappableControllerActions = __state.All;
            Coop.Use(__state.Cur < Coop.Slots.Count ? __state.Cur : 0);
        }
    }
    [HarmonyPatch(typeof(MappableControllerButton), nameof(MappableControllerButton.OnBindingAdded))]
    private static class ChangedPatch { [HarmonyPriority(Priority.First)] private static void Postfix() { if (Editor is { } s) { Keep(s); due = s; } } }
    // The game puts back what the menus listen to, which the others' copies know nothing of. Not while it is still at it.
    private static Slot due;
    public static void Tick() { if (due is { } s) { due = null; if (Coop.Slots.Contains(s) && s.Actions != null) Controls.Renew(s); } }

    [HarmonyPatch(typeof(InputHandler), nameof(InputHandler.ResetDefaultControllerButtonBindings))]
    private static class ResetPatch {
        private static bool Prefix() {
            if (Editor is not { } s) return true;
            var m = new ControllerMapping();
            Set(s.Actions, new[] { m.jump, m.attack, m.dash, m.cast, m.superDash, m.dreamNail, m.quickMap, m.quickCast, m.taunt });
            Keep(s);
            return false;
        }
    }

    /// What the game keeps in its own settings are player 1's, whoever is changing theirs. They stay when the mod is gone.
    [HarmonyPatch]
    private static class SettingsPatch {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() { yield return AccessTools.Method(typeof(InputHandler), nameof(InputHandler.SendButtonBindingsToGameSettings)); yield return AccessTools.Method(typeof(InputHandler), nameof(InputHandler.MapControllerButtons)); }
        private static void Prefix(out int __state) { __state = Coop.Cur; if (Coop.Joined) Coop.Use(0); }
        private static void Finalizer(int __state) { if (Coop.Joined && __state < Coop.Slots.Count) Coop.Use(__state); }
    }

    /// The pages say whose controller it is. The game fills in the titles whenever it likes, so that is where it goes.
    [HarmonyPatch(typeof(UIManager), nameof(UIManager.ShowMenu))]
    private static class PageOpensPatch { private static void Prefix(MenuScreen menu) { if (menu != null) menu.transform.Find("Title")?.GetComponent<AutoLocalizeTextUI>()?.RefreshTextFromLocalization(); } }
    [HarmonyPatch(typeof(AutoLocalizeTextUI), nameof(AutoLocalizeTextUI.RefreshTextFromLocalization))]
    private static class TitlePatch {
        private static void Postfix(AutoLocalizeTextUI __instance) {
            if (!Coop.Joined || __instance.name != "Title" || UIManager._instance is not { } ui || __instance.transform.parent is not { } page) return;
            if (page != ui.gamepadMenuScreen?.transform && page != ui.remapGamepadMenuScreen?.transform) return;
            if (__instance.GetComponent<UnityEngine.UI.Text>() is { } title) title.text = title.text.Trim() + " (" + Launch.Name((Editor ?? Coop.Slots[0]).Id) + ")\n"; // it ends its titles like that
        }
    }
}
