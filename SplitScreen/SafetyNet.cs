using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HutongGames.PlayMaker;
using UnityEngine;

namespace SplitScreen;

/// The last resort against softlocks nobody has thought of: somebody has no control, or can't be seen, nothing at all
/// changes about them, and they keep pressing buttons. Freeing somebody during a scene would break it, so whatever might
/// be a reason for waiting counts as one.
public static class SafetyNet {
    private const float Patience = 25f, Unseen = 10f, Fall = 15f; // seconds
    private const int Tries = 3; // presses, so that nobody who only watches is disturbed

    private class Watch { public float Held, Hidden, Sunk, Next; public int Pressed; public string Look; }
    private static readonly ConditionalWeakTable<Slot, Watch> watches = new();
    private static float entered;
    public static int Freed; // for tests

    public static void NewRoom() => entered = Time.time;

    public static void Tick(Slot s) {
        var w = watches.GetOrCreateValue(s);
        var h = s.Hero; var actions = s.Index == 0 ? GameManager.UnsafeInstance.inputHandler.inputActions : s.Actions;
        // A fall into spikes is over in seconds. One that a change of room cut short never ends: they can't be hurt, and nobody
        // else gets to follow them into a room.
        var c = h.cState;
        w.Sunk = s.State == Presence.Active && !c.dead && (c.hazardDeath || c.hazardRespawning) && Coop.Playing ? w.Sunk + Time.deltaTime : 0f;
        if (w.Sunk >= Fall) {
            w.Sunk = 0f;
            c.hazardDeath = c.hazardRespawning = false; h.doingHazardRespawn = false;
            h.gameObject.layer = 9; h.heroBox.HeroBoxNormal();
            Free(s, Fall);
            h.SetState(GlobalEnums.ActorStates.idle);
            return;
        }
        if (Excused(s)) { w.Held = w.Hidden = 0f; w.Pressed = 0; return; }
        bool stuck = h.controlReqlinquished || !h.acceptingInput, unseen = !h.renderer.enabled || h.renderer.forceRenderingOff;
        // Somebody who can walk about and isn't seen has no reason to be.
        w.Hidden = unseen && !stuck ? w.Hidden + Time.deltaTime : 0f;
        if (!stuck) { w.Held = 0f; w.Pressed = 0; }
        else {
            w.Held += Time.deltaTime;
            if (actions != null && (actions.Jump.WasPressed || actions.Attack.WasPressed || actions.Dash.WasPressed || actions.Up.WasPressed || actions.Down.WasPressed || actions.Left.WasPressed || actions.Right.WasPressed)) w.Pressed++;
            if (Time.time >= w.Next) {
                w.Next = Time.time + 0.5f;
                var look = Look(s);
                if (look != w.Look) { w.Look = look; w.Held = 0f; w.Pressed = 0; }
            }
        }
        float after = w.Hidden >= Unseen ? w.Hidden : w.Held >= Patience && w.Pressed >= Tries ? w.Held : 0f;
        if (after <= 0f) return;
        // Menus of all kinds, like shops and travel maps. Looked for only now, as it takes a while.
        foreach (var pane in Object.FindObjectsByType<InventoryPaneBase>(FindObjectsSortMode.None)) if (pane.IsPaneActive) { w.Held = w.Hidden = 0f; return; }
        w.Held = w.Hidden = 0f; w.Pressed = 0;
        Free(s, after);
    }

    private static bool Excused(Slot s) {
        var h = s.Hero; var c = h.cState;
        if (!Coop.Playing || Time.timeScale == 0f || s.State != Presence.Active || s.Fallen || Time.time - entered < 20f || Rules.Ill) return true;
        if (c.dead || c.hazardDeath || c.hazardRespawning || c.transitioning || c.swimming || Scripts.AtBench(s) || PlayerData.instance.isInventoryOpen) return true;
        if (DialogueBox._instance is { } box && box != null && (box.isDialogueRunning || box.isBoxOpen) || GenericMessageCanvas.IsActive) return true;
        // Playing the needolin takes as long as they like.
        if (Prompted(s)) return true;
        bool playing = false;
        Coop.As(s, () => playing = HeroPerformanceRegion.IsPerforming);
        return playing;
    }

    /// Some finales wait as long as it takes for one button, like binding the last blow to a boss.
    private static bool Prompted(Slot s) {
        foreach (var f in Routing.Holders(s))
            foreach (var a in f.ActiveState?.Actions ?? System.Array.Empty<FsmStateAction>())
                if (a.Enabled && a.GetType().Name is var n && n.StartsWith("ListenFor") && n != "ListenForAnimationEvent") return true;
        return false;
    }

    /// Everything that changes while something is still going on.
    private static string Look(Slot s) {
        var h = s.Hero; var p = h.transform.position;
        var look = $"{Mathf.RoundToInt(p.x * 2f)},{Mathf.RoundToInt(p.y * 2f)} {h.animCtrl.animator.CurrentClip?.name} {Roar(h)?.ActiveStateName}";
        foreach (var f in Routing.Holders(s)) look += " " + f.Name + ":" + f.ActiveStateName;
        return look;
    }
    private static PlayMakerFSM Roar(HeroController h) => FSMUtility.LocateFSM(h.gameObject, "Roar and Wound States");

    private static void Free(Slot s, float after) {
        Freed++;
        var h = s.Hero; var held = "";
        foreach (var f in Routing.Holders(s)) held += $" {Path(f.GameObject)}/{f.Name} in \"{f.ActiveStateName}\"";
        if (s.Talker is InteractableBase i && i != null) held += " " + Path(i.gameObject);
        var roar = Roar(h);
        Plugin.Log.LogWarning($"Safety net: player {s.Id + 1} got control back in {GameManager.instance.sceneName} after {after:0} s (held by{(held == "" ? " nothing" : held)}; {roar?.ActiveStateName}, {h.animCtrl.animator.CurrentClip?.name}, control {!h.controlReqlinquished}/{h.acceptingInput}, seen {h.renderer.enabled})");
        Routing.Release(s);
        Coop.As(s, () => {
            int was = Routing.Sender; Routing.Sender = s.Index;
            try {
                EventRegister.SendEvent(EventRegisterEvents.FsmCancel);
                if (roar != null && roar.ActiveStateName is { } n && n != "Idle" && n != "Init") Routing.Run(roar, s, () => roar.SendEvent("ROAR WOUND CANCEL"));
                h.renderer.enabled = true; h.renderer.forceRenderingOff = false;
                h.rb2d.simulated = true; h.rb2d.isKinematic = false;
                h.SetHeroParent(null);
                h.inputBlockers.Clear();
                h.AffectedByGravity(true);
                h.RegainControl(); h.StartAnimationControl(); h.AcceptInput();
                PlayerData.instance.disablePause = false; PlayerData.instance.isInvincible = false;
            } finally { Routing.Sender = was; }
        });
    }

    private static string Path(GameObject o) {
        if (o == null) return "?";
        var path = o.name;
        for (var t = o.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
        return path;
    }
}
