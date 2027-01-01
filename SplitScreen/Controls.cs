using System.Collections.Generic;
using System.Reflection.Emit;
using GlobalEnums;
using HarmonyLib;
using InControl;
using UnityEngine;

namespace SplitScreen;

/// Who holds which controller.
public static class Controls {
    private static InputDevice first; // player 1's controller, if they use one
    private static float keyboardUsed = -999f, padUsed = -999f;
    public static bool KeyboardOnly => Plugin.KeyboardOnly.Value;
    private static bool given;
    private static bool started, owed, alone; // owed: player 1 is to have the next controller nobody holds. alone: keyboard only, a frame ago
    /// Player 1 may use a controller again, but the others have them all.
    public static bool Waiting => owed && !KeyboardOnly;
    private static GameManager gm => GameManager.UnsafeInstance;

    /// A set of actions like player 1's, for one controller only.
    public static HeroActions Build(InputDevice pad) {
        var set = new HeroActions { Device = pad ?? InputDevice.Null };
        Copy(set);
        return set;
    }

    /// Player 1's buttons again, or their own.
    public static void Renew(Slot s) { Copy(s.Actions); Buttons.Apply(s, s.Actions); }

    private static void Copy(HeroActions to) {
        var from = Coop.Slots[0].Actions != null && Coop.Cur != 0 ? Coop.Slots[0].Actions : gm.inputHandler.inputActions;
        foreach (var a in from.Actions) {
            var b = to.GetPlayerActionByName(a.Name);
            b.ClearBindings();
            // Confirm and cancel depend on the controller, not on whose set is copied.
            if (a == from.MenuSubmit || a == from.MenuCancel) continue;
            foreach (var x in a.Bindings) if (x is DeviceBindingSource d) b.AddBinding(new DeviceBindingSource(d.Control));
        }
        var pad = to.Device;
        to.MenuSubmit.AddBinding(new DeviceBindingSource(ConfirmOn(pad, true)));
        to.MenuCancel.AddBinding(new DeviceBindingSource(ConfirmOn(pad, false)));
        // The game sets these up for the controller of player 1 only, who may be using the keyboard.
        if (to.OpenInventory.Bindings.Count == 0) to.OpenInventory.AddBinding(new DeviceBindingSource(InputControlType.Select));
        if (to.Pause.Bindings.Count == 0) to.Pause.AddBinding(new DeviceBindingSource(InputControlType.Start));
        // Not every controller has something called Select or Start, a DualShock 4 has neither.
        // The touchpad comes first, as prompts show the first one there is.
        if (pad.DeviceStyle is InputDeviceStyle.PlayStation4 or InputDeviceStyle.PlayStation5) to.OpenInventory.AddBinding(new DeviceBindingSource(InputControlType.TouchPadButton));
        to.OpenInventory.AddBinding(new DeviceBindingSource(InputControlType.LeftCommand));
        to.Pause.AddBinding(new DeviceBindingSource(InputControlType.RightCommand));
    }

    // ---- whose kind of controller ------------------------------------------------------------

    /// The kind the game would take this controller for, as in InputHandler.SetActiveGamepadType.
    private static GamepadType TypeOf(InputDevice d) {
        if (d == null || d == InputDevice.Null) return gm.inputHandler.activeGamepadType;
        switch (d.DeviceStyle) {
            case InputDeviceStyle.Xbox360: return GamepadType.XBOX_360;
            case InputDeviceStyle.XboxOne: return GamepadType.XBOX_ONE;
            case InputDeviceStyle.XboxSeriesX: return GamepadType.XBOX_SERIES_X;
            case InputDeviceStyle.PlayStation3: return GamepadType.PS3_WIN;
            case InputDeviceStyle.PlayStation4: return GamepadType.PS4;
            case InputDeviceStyle.PlayStation5: return GamepadType.PS5;
            case InputDeviceStyle.NintendoSwitch: return GamepadType.SWITCH_PRO_CONTROLLER;
        }
        var name = d.Name.ToLowerInvariant();
        return name.Contains("xbox one") ? GamepadType.XBOX_ONE : name.Contains("xbox series") ? GamepadType.XBOX_SERIES_X
            : name.Contains("switch") ? GamepadType.SWITCH_PRO_CONTROLLER : name.Contains("ps4") ? GamepadType.PS4
            : name.Contains("ps5") ? GamepadType.PS5 : GamepadType.XBOX_360;
    }

    /// The button that confirms on this controller, or the one that cancels.
    private static InputControlType ConfirmOn(InputDevice pad, bool confirm) =>
        confirm != (Platform.Current.GetAcceptRejectInputStyle(TypeOf(pad)) == Platform.AcceptRejectInputStyles.JapaneseStyle) ? InputControlType.Action1 : InputControlType.Action2;

    /// The game has one kind of controller, that of whoever pressed something last, and sets up the buttons anew when
    /// that changes, which also loses the press. With several players it stays player 1's.
    [HarmonyPatch]
    private static class KindPatch {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new System.Reflection.MethodBase[] { AccessTools.Method(typeof(InputHandler), "ControllerActivated"), AccessTools.Method(typeof(InputHandler), "ControllerAttached") };
        private static bool Prefix(InputHandler __instance, InputDevice inputDevice) {
            if (!Coop.Joined) return true;
            var mine = PadOf(Coop.Slots[0]);
            // Without one of their own, whichever comes first will do.
            return mine != null ? inputDevice == mine : __instance.activeGamepadType == GamepadType.NONE;
        }
    }

    /// Whoever the interface is for just now.
    private static Slot Viewer => gm.isPaused && Coop.Pauser != null && Coop.Slots.Contains(Coop.Pauser) ? Coop.Pauser
        : Routing.Talking ?? (PlayerData.instance.isInventoryOpen ? Routing.Opener : null) ?? Coop.Current;
    private static GamepadType shown;

    /// Button pictures, and which of them stands for confirming, are those of the viewer's controller.
    [HarmonyPatch]
    private static class ViewerPatch {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new System.Reflection.MethodBase[] {
            AccessTools.Method(typeof(UIButtonSkins), "GetButtonSkinFor", new[] { typeof(InputControlType) }),
            AccessTools.PropertyGetter(typeof(InventoryItemButtonPromptData), nameof(InventoryItemButtonPromptData.MenuAction)),
            AccessTools.Method(typeof(InputModuleBinder), "BindAndApplyActions") };
        private static void Prefix(out GamepadType? __state) {
            __state = null;
            if (!Coop.Joined || gm == null || gm.inputHandler == null || PadOf(Viewer) is not { } pad) return;
            __state = gm.inputHandler.activeGamepadType;
            gm.inputHandler.activeGamepadType = TypeOf(pad);
        }
        private static void Finalizer(GamepadType? __state) { if (__state is { } was) gm.inputHandler.activeGamepadType = was; }
    }

    /// Prompts for confirming and cancelling ask player 1's buttons which those are.
    [HarmonyPatch(typeof(InputHandler), nameof(InputHandler.GetButtonBindingForAction))]
    private static class ConfirmPromptPatch {
        private static void Postfix(InputHandler __instance, PlayerAction action, ref InputControlType __result) {
            if (!Coop.Joined || action == null || gm == null) return;
            bool confirm = action.Name == __instance.inputActions.MenuSubmit.Name;
            if (!confirm && action.Name != __instance.inputActions.MenuCancel.Name) return;
            if (PadOf(Viewer) is { } pad) __result = ConfirmOn(pad, confirm);
        }
    }

    /// Where every controller works, as in the pause menu, the buttons that listen are one player's. Whether a press
    /// confirms or cancels goes by the controller it was made on.
    [HarmonyPatch]
    private static class MenuPressPatch {
        private static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(typeof(Platform), nameof(Platform.GetMenuAction),
            new[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
        private static void Postfix(ref Platform.MenuActions __result) {
            if (!Coop.Joined || __result is not (Platform.MenuActions.Submit or Platform.MenuActions.Cancel)) return;
            if (gm == null || gm.GameState is not (GameState.PAUSED or GameState.CUTSCENE)) return;
            foreach (var d in InputManager.Devices) {
                if (!d.Action1.WasPressed && !d.Action2.WasPressed) continue;
                __result = d.GetControl(ConfirmOn(d, true)).WasPressed ? Platform.MenuActions.Submit : Platform.MenuActions.Cancel;
                return;
            }
        }
    }

    private static void WatchKind() {
        var ih = gm.inputHandler;
        // Somebody else may have pressed something last before they joined.
        if (Coop.Joined && Coop.Cur == 0 && PadOf(Coop.Slots[0]) is { } mine && ih.activeGamepadType != TypeOf(mine)) ih.ControllerActivated(mine);
        // What is on the screen already changes its pictures when somebody else's turn comes.
        var now = Coop.Joined && PadOf(Viewer) is { } pad ? TypeOf(pad) : ih.activeGamepadType;
        if (now != shown) { shown = now; ih.SendRefreshEvent(); }
    }

    /// The game sets up the buttons when a controller is touched for the first time, and people can change them in the options.
    [HarmonyPatch]
    private static class RemapPatch {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new System.Reflection.MethodBase[] { AccessTools.Method(typeof(InputHandler), nameof(InputHandler.MapControllerButtons)), AccessTools.Method(typeof(InputHandler), nameof(InputHandler.SendButtonBindingsToGameSettings)) };
        private static void Postfix() { foreach (var s in Coop.Slots) if (s.Index > 0 && s.Actions != null) Renew(s); }
    }

    /// The others have controller buttons only. Asked for their keyboard key, as long as nothing has been touched,
    /// a prompt on the screen would say "None".
    [HarmonyPatch(typeof(UIButtonSkins), nameof(UIButtonSkins.GetButtonSkinFor), new[] { typeof(PlayerAction) })]
    private static class PromptButtonPatch {
        private static bool Prefix(UIButtonSkins __instance, PlayerAction action, ref ButtonSkin __result) {
            if (!Coop.Joined || action == null || action.Bindings.Count == 0) return true;
            foreach (var b in action.Bindings) if (b is not DeviceBindingSource) return true;
            __result = __instance.GetControllerButtonSkinFor(action);
            return false;
        }
    }

    public static void Release() { if (gm != null) gm.inputHandler.inputActions.ExcludeDevices.Clear(); }

    private static bool Taken(InputDevice d) => Coop.Slots.Exists(s => s.Index > 0 && s.Pad == d) || Coop.Pending?.Pad == d;
    public static bool Free(InputDevice d) => d != null && d.IsAttached && !Taken(d) && (KeyboardOnly || d != first);
    /// Player 1's comes first, whichever it is.
    public static List<InputDevice> ForLaunch() { var all = InOrder(); if (!KeyboardOnly && first != null && all.Remove(first)) all.Insert(0, first); return all; }
    /// The controllers people are playing with.
    public static IEnumerable<InputDevice> Used() {
        if (first != null && !KeyboardOnly) yield return first;
        foreach (var s in Coop.Slots) if (s.Index > 0 && s.Pad != null && s.Pad.IsAttached) yield return s.Pad;
    }
    /// What this player holds, or null if that is the keyboard.
    public static InputDevice PadOf(Slot s) { var d = s.Index > 0 ? s.Pad : KeyboardOnly ? null : first; return d is { IsAttached: true } ? d : null; }
    public static InputDevice FindFree() { foreach (var d in InputManager.Devices) if (Free(d)) return d; return null; }

    public static List<InputDevice> InOrder() { var all = new List<InputDevice>(); foreach (var d in InputManager.Devices) if (d.IsAttached) all.Add(d); return all; }

    /// With several players the right stick zooms, so looking is on the directional pad.
    public static bool LookUp(HeroActions a) => Coop.Joined ? !Coop.Current.Helping && Looks(true) : a.RsUp.IsPressed;
    public static bool LookDown(HeroActions a) => Coop.Joined ? Looks(false) : a.RsDown.IsPressed;
    private static bool Looks(bool up) {
        var s = Coop.Current;
        if (s.Index == 0 && KeyboardOnly) return false;
        if (s.Index > 0 || first != null) return On(s.Index > 0 ? s.Pad : first);
        foreach (var d in InputManager.Devices) if (!Taken(d) && On(d)) return true;
        return false;
        bool On(InputDevice d) => d != null && d.IsAttached && (up ? d.DPadUp : d.DPadDown).IsPressed;
    }

    [HarmonyPatch(typeof(HeroController), "Update")]
    private static class LookPatch {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code) {
            var up = AccessTools.Field(typeof(HeroActions), nameof(HeroActions.RsUp)); var down = AccessTools.Field(typeof(HeroActions), nameof(HeroActions.RsDown));
            bool skip = false; int n = 0;
            foreach (var c in code) {
                if (skip) { skip = false; c.opcode = OpCodes.Nop; c.operand = null; yield return c; continue; } // the IsPressed that follows
                if (c.opcode == OpCodes.Ldfld && (Equals(c.operand, up) || Equals(c.operand, down))) {
                    c.operand = AccessTools.Method(typeof(Controls), Equals(c.operand, up) ? nameof(LookUp) : nameof(LookDown));
                    c.opcode = OpCodes.Call; skip = true; n++;
                }
                yield return c;
            }
            if (n != 8) Plugin.Log.LogError("Looking up and down: the game has changed (" + n + ")");
        }
    }

    private static readonly HashSet<(InputDevice, bool)> reported = new();

    private static bool Touched(InputDevice d) => d.LeftStick.Vector.sqrMagnitude > 0.25f || d.DPad.Vector.sqrMagnitude > 0.25f
        || d.Action1.WasPressed || d.Action2.WasPressed || d.Action3.WasPressed || d.Action4.WasPressed;

    private static bool Start(InputDevice d) => d.GetControl(InputControlType.Start).WasPressed || d.GetControl(InputControlType.Menu).WasPressed
        || d.GetControl(InputControlType.Options).WasPressed || d.GetControl(InputControlType.Plus).WasPressed;

    public static void Tick() {
        if (gm.inputHandler == null) return;
        Buttons.Tick();
        WatchKind();
        var p1 = gm.inputHandler.inputActions;
        // The pause menu listens to everybody through these, and theirs may have no button called Start.
        if (Coop.Joined && Coop.Cur == 0) p1.Pause.AddBinding(new DeviceBindingSource(InputControlType.RightCommand));
        // Alone again it must go, or a controller that wants to join would pause the game instead.
        else if (!Coop.Joined) p1.Pause.RemoveBinding(new DeviceBindingSource(InputControlType.RightCommand));
        // For finding out why a controller can't join: what each one is taken for, the first time its buttons for that are used.
        foreach (var d in InputManager.Devices)
            if (d.CommandWasPressed && reported.Add((d, d == first)))
                Plugin.Log.LogInfo($"{d.Name} ({d.DeviceStyle}): {(d == first ? "player 1's controller" : Taken(d) ? "in use" : "free")}, {(Start(d) ? "Start" : "not Start")}, {gm.GameState}");
        if (p1.LastInputType is BindingSourceType.KeyBindingSource or BindingSourceType.MouseBindingSource)
            foreach (var a in p1.Actions) if (a.IsPressed) { keyboardUsed = Time.realtimeSinceStartup; break; }
        if (first != null && !first.IsAttached && Coop.Joined) { idle = new(InOrder().FindAll(d => !Taken(d))); lostAt = Time.realtimeSinceStartup; }
        if (!Coop.Joined || first is { IsAttached: true }) idle = null;
        if (first != null && (!first.IsAttached || Taken(first))) { first = null; owed = true; } // unplugged, or somebody else's since player 1 took the keyboard
        if (!started) { started = true; alone = KeyboardOnly; }
        if (alone != KeyboardOnly) { alone = KeyboardOnly; if (!alone) { owed = first == null; given = true; } }
        if (KeyboardOnly) owed = false;
        else if (first != null) owed = false;
        // Whoever lost theirs comes first. Otherwise the one in use right now, as when it has just changed the option.
        else if (owed && !Coop.Slots.Exists(s => s.Index > 0 && s.Pad is { IsAttached: false })) {
            InputDevice next = null;
            foreach (var d in InputManager.Devices) {
                bool held = Touched(d) || d.Action1.IsPressed || Start(d);
                if (d.IsAttached && !Taken(d) && (held || next == null && idle?.Contains(d) != true)) next = d;
            }
            if (next != null) { first = next; owed = false; padUsed = Time.realtimeSinceStartup; Plugin.Log.LogInfo($"{Launch.Name(0)} has {first.Name}"); }
        }
        // From a launcher, player 1 has the first one.
        if (Launch.Players > 0 && !given && !KeyboardOnly && InOrder() is { } all && all.Count >= Launch.Players) {
            given = true;
            if (first == null && !Taken(all[0])) { first = all[0]; Plugin.Log.LogInfo($"{Launch.Name(0)} has {first.Name}"); }
        }
        foreach (var d in InputManager.Devices) {
            if (Taken(d) || !Touched(d)) continue;
            if (d == first) padUsed = Time.realtimeSinceStartup;
            // Somebody picking up a second controller while player 1 plays is not player 1.
            else if ((first == null || !Coop.Joined && !given) && !KeyboardOnly && Time.realtimeSinceStartup - Mathf.Max(padUsed, keyboardUsed) > 20f) { first = d; padUsed = Time.realtimeSinceStartup; }
        }

        var not = p1.ExcludeDevices;
        not.Clear();
        // In the pause menu and in rooms where a story is told every controller works.
        bool menu = gm.GameState is GameState.PAUSED or GameState.MAIN_MENU or GameState.CUTSCENE;
        if (!menu) foreach (var d in InputManager.Devices) if (Taken(d) || Coop.Joined && d != first || KeyboardOnly) not.Add(d);

        // Not always possible at once, as while Hornet is getting up.
        if (Wanted != null && (gm.GameState == GameState.MAIN_MENU || !Free(Wanted) || Coop.Slots.Count >= Coop.Max || Coop.Playing && Coop.Join(Wanted))) Wanted = null;
        if (Coop.Joined) WatchLost();
        foreach (var d in InputManager.Devices) {
            if (!Free(d) || !Start(d)) continue;
            var lost = Coop.Slots.Find(s => s.Index > 0 && !s.Pad.IsAttached);
            if (lost != null) { lost.Pad = d; lost.PadLost = false; lost.Actions.Device = d; Renew(lost); Plugin.Log.LogInfo($"Player {lost.Id + 1} continues on {d.Name}"); }
            else if (!Coop.Playing || !Coop.Join(d)) {
                // Not possible just now, as when a menu is up or Hornet is getting up: as soon as it is.
                if (gm.GameState is GameState.PLAYING or GameState.PAUSED && Coop.Slots.Count < Coop.Max) Wanted = d;
                continue;
            }
            if (!not.Contains(d)) not.Add(d); // this press must not pause the game as well
            swallow = Time.frameCount + 1;
            break;
        }
    }

    /// Chosen in the pause menu; joins as soon as the game goes on.
    public static InputDevice Wanted;
    private static int swallow;
    public static bool Swallow => Time.frameCount <= swallow;

    /// Pause once when somebody's controller goes away.
    private static float pause;
    // Player 1's has gone away. These lay around meanwhile, and are only theirs if somebody picks one up: their own may come back.
    private static HashSet<InputDevice> idle; private static float lostAt;
    private static void WatchLost() {
        foreach (var s in Coop.Slots) {
            if (s.Index > 0 && s.Pad == null) continue;
            // Player 1 may be playing with the keyboard.
            if (s.Index == 0 ? idle == null || KeyboardOnly || keyboardUsed > Mathf.Min(padUsed, lostAt) : s.Pad.IsAttached) s.PadLost = s.PadPause = false;
            else if (!s.PadLost && Coop.Playing) { s.PadLost = s.PadPause = true; Plugin.Log.LogInfo($"Player {s.Id + 1} lost their controller"); }
            // The game doesn't pause at any time, like while a scene is playing. Then as soon as it does.
            if (!s.PadPause) continue;
            if (gm.isPaused) s.PadPause = false;
            else if (Coop.Playing && Time.unscaledTime > pause) { pause = Time.unscaledTime + 1f; gm.StartCoroutine(gm.PauseGameToggle(true)); }
        }
    }

    /// "Press any button" listens to one controller only. Everybody's should count.
    [HarmonyPatch]
    private static class AnyPatch {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new System.Reflection.MethodBase[] { AccessTools.Method(typeof(InputHandler), "Update") };
        private static void Prefix(out (InputDevice was, InputDevice now) __state) {
            __state = default;
            var ih = InputHandler.Instance;
            if (ih == null || !Coop.Joined || ih.gameController == null || ih.gameController.AnyButton.WasPressed) return;
            foreach (var d in InputManager.Devices) if (d.IsAttached && d.AnyButton.WasPressed) { __state = (ih.gameController, d); ih.gameController = d; return; }
        }
        private static void Finalizer((InputDevice was, InputDevice now) __state) {
            var ih = InputHandler.Instance;
            if (__state.now != null && ih != null && ih.gameController == __state.now) ih.gameController = __state.was;
        }
    }

    /// Pages that fill the screen ("Needolin: hold Y") go away when anybody presses a button, and nobody plays meanwhile.
    private static UIMsgProxy page;
    private static bool Page => page != null && page.isActiveAndEnabled;
    [HarmonyPatch(typeof(UIMsgProxy), nameof(UIMsgProxy.SetIsInMsg))]
    private static class PagePatch {
        private static void Postfix(UIMsgProxy __instance, bool value) {
            page = value ? __instance : null;
            if (Coop.Joined && value) foreach (var s in Coop.Slots) if (s.Hero != null) s.Hero.AddInputBlocker(__instance);
            if (!value) foreach (var s in Coop.Slots) if (s.Hero != null) s.Hero.RemoveInputBlocker(__instance);
        }
    }
    [HarmonyPatch(typeof(InputHandler), nameof(InputHandler.WasSkipButtonPressed), MethodType.Getter)]
    private static class SkipPatch {
        private static bool again;
        private static void Postfix(InputHandler __instance, ref bool __result) {
            if (__result || again || !Coop.Joined || !Page) return;
            again = true;
            foreach (var s in Coop.Slots) if (!__result && s.Index != Coop.Cur && s.Actions != null) { bool hit = false; Routing.RunFor(s, () => hit = __instance.WasSkipButtonPressed); __result = hit; }
            again = false;
        }
    }
    /// What has been put in somebody's way is sometimes taken away in another's name.
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.RemoveInputBlocker))]
    private static class BlockerPatch {
        private static void Postfix(HeroController __instance, object blocker) { if (Coop.Joined) foreach (var s in Coop.Slots) if (s.Hero != null && s.Hero != __instance) s.Hero.inputBlockers.Remove(blocker); }
    }

    /// Called after InputHandler.Update: the other players' pause buttons.
    public static void WatchPause(InputHandler ih, bool played) {
        // For player 1 the game has already paused by itself, in this very frame.
        if (played && gm.GameState == GameState.PAUSED && Coop.Slots.Count > 0) { Coop.Pauser = Coop.Slots[0]; return; }
        if (!Coop.Joined || !ih.acceptingInput || !ih.PauseAllowed || Swallow) return;
        if (gm.GameState != GameState.PLAYING || PlayerData.instance.disablePause) return; // while paused player 1's set listens to everybody
        foreach (var s in Coop.Slots) if (s.Index > 0 && s.Actions != null && s.Actions.Pause.WasPressed) { Coop.Pauser = s; gm.StartCoroutine(gm.PauseGameToggle(true)); return; }
    }
}
