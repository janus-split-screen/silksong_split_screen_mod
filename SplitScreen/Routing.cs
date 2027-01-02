using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace SplitScreen;

/// Decides whose code is running. The game knows one Hornet, so before anything of the game runs
/// the context is switched to the player it is about: a Hornet's own parts to their owner, what
/// touches a trigger to whoever touched it, and enemies and everything else to the nearest player.
public static class Routing {
    public static int Sender = -1;  // the Hornet whose own code is running, or -1
    public static Slot Toucher;     // who set off the running trigger
    public static Fsm Running;      // the state machine that is running, if it isn't a Hornet's

    private enum Kind { World, Hero, Vitals, Interface, Fade }

    private class Binding {
        public Kind Kind;
        public Slot Slot, Owner; // Owner: whose health display it is part of
        public Transform At;
        public float Next, Head;
        public bool Loose; // made by a health display and hung onto it afterwards
        public bool Lead;  // about player 1 whoever is closer
        public bool? Stage; // does things to a Hornet, like laying them down or waking them up
        public Slot Pin;    // whose scene it is playing
        public Slot Only;   // a copy that is for one player alone
        public Slot Prey; public float Bitten; // whom it is biting, and since when
        public Slot Due; public float Until; // who has set it off without touching it
        public Slot Wounded; // whom it has left reeling or holds in its grip, to be released by a later blow
    }

    private static readonly ConditionalWeakTable<Fsm, Binding> bindings = new();
    private static readonly Dictionary<GameObject, Slot> owned = new(); // spells and other things a Hornet has let loose
    private static readonly Dictionary<GameObject, HashSet<Collider2D>> inside = new();

    public struct Scope { public bool On; public int Cur, Sender; public Slot Toucher; public Fsm Running; }

    private static Scope Save() => new() { On = true, Cur = Coop.Cur, Sender = Sender, Toucher = Toucher, Running = Running };
    public static void Back(Scope s) {
        if (!s.On) return;
        Sender = s.Sender; Toucher = s.Toucher; Running = s.Running;
        Coop.Use(s.Cur < Coop.Slots.Count ? s.Cur : 0);
    }

    // ---- state machines ------------------------------------------------------------------

    private static Binding Get(Fsm f) {
        if (bindings.TryGetValue(f, out var b)) return b;
        var go = f.GameObject;
        if (go == null) return null;
        b = new Binding { At = go.transform };
        var slot = Coop.Of(b.At);
        if (slot != null) { b.Kind = Kind.Hero; b.Slot = slot; }
        else if (go == GameCameras.instance.cameraFadeFSM.gameObject) b.Kind = Kind.Fade;
        else if (b.At.root == GameCameras.instance.transform) {
            b.Kind = Vital(b.At) ? Kind.Vitals : Kind.Interface;
            if (b.Kind == Kind.Vitals) b.Owner = Panel.OwnerOf(b.At) ?? Coop.Slots[0];
        }
        else if (go.layer == 5) b.Kind = Kind.Interface;
        else {
            // Strong enemies change their mind about their target less easily.
            var hp = go.GetComponentInParent<HealthManager>();
            b.Head = hp != null && hp.hp >= 200 ? 6f : 2f;
        }
        b.Loose = f.Name == "blue_health_display";
        b.Lead = go.name == Rules.Sickness;
        bindings.Add(f, b);
        return b;
    }

    public static void Only(Fsm f, Slot s) { if (Get(f) is { } b) b.Only = s; }

    /// Who has let this loose, or null.
    public static Slot OwnerOf(Transform t) {
        if (owned.Count > 0) for (; t != null; t = t.parent) if (owned.TryGetValue(t.gameObject, out var o)) return Coop.Slots.Contains(o) ? o : null;
        return null;
    }

    private static bool Vital(Transform t) {
        for (; t != null; t = t.parent) if (IsHud(t)) return true; // everybody has one
        return false;
    }

    /// Asking for a name makes a new string every time, and this is asked many times a frame.
    private static readonly ConditionalWeakTable<Transform, object> named = new();
    private static readonly object yes = new(), no = new();
    private static bool IsHud(Transform t) {
        if (named.TryGetValue(t, out var known)) return known == yes;
        bool hud = t.name == "Hud Canvas";
        named.Add(t, hud ? yes : no);
        return hud;
    }
    /// A copy is given its own name only after it has been made.
    public static void Renamed(Transform t) => named.Remove(t);

    public static Slot Talking => Scripts.Engaged is { } e && Coop.Slots.Contains(e) && Scripts.Blocking != null ? Scripts.AtBench(e) && Opener is { } o ? o : e : Coop.Slots.Find(s => s.Talker != null);

    // ---- scripts ---------------------------------------------------------------------------

    private class Target { public Slot Slot; public float Next; }
    private static readonly ConditionalWeakTable<MonoBehaviour, Target> targets = new();
    private static Transform ui, cameras; // where the interface hangs

    private static bool OnScreen(Transform t) {
        if (cameras == null) cameras = GameCameras.SilentInstance != null ? GameCameras.SilentInstance.transform : null;
        if (ui == null) ui = UIManager._instance != null ? UIManager._instance.transform : null;
        var root = t.root;
        return root == cameras || root == ui;
    }

    /// Whose context a script runs in, and whether it is a part of them.
    private static Slot Whose(MonoBehaviour m, bool seek, out bool part) {
        if (m == null) { part = false; return null; } // told something after it was destroyed, which the game doesn't mind
        var t = m.transform;
        part = true;
        if (Coop.Of(t) is { } s) return s;
        if (owned.Count > 0) for (var p = t; p != null; p = p.parent) if (owned.TryGetValue(p.gameObject, out var o)) { part = false; if (Coop.Slots.Contains(o)) return o; break; }
        if (OnScreen(t)) {
            if (Vital(t)) return Panel.OwnerOf(t) ?? Coop.Slots[0];
            part = false;
            return Talking ?? Opener ?? Coop.Slots[0];
        }
        part = false;
        if (Scripts.With(t, out var e)) return e;
        if (t.gameObject.layer == 5 && Talking is { } chooser) return chooser; // menus that hang nowhere, like the map of the bellways
        if (!seek) return null;
        var b = targets.GetOrCreateValue(m);
        if (b.Slot != null && Time.time < b.Next && b.Slot.Alive && Coop.Slots.Contains(b.Slot)) return b.Slot;
        b.Next = Time.time + 0.2f;
        return b.Slot = Coop.Nearest(t.position, b.Slot, 2f);
    }

    /// Whoever has opened the inventory or the map.
    public static Slot Opener {
        get {
            foreach (var s in Coop.Slots) if (s.Alive && s.Actions != null && PlayerData.instance.isInventoryOpen == false && Pressed(s, s.Index == 0)) return opener = s;
            return opener != null && opener.Alive && Coop.Slots.Contains(opener) ? opener : null;
        }
    }
    private static Slot opener;

    public static bool EnterScript(MonoBehaviour m, bool seek, out Scope scope, bool always = false) {
        scope = default;
        if (!Coop.Joined) return true;
        var s = Whose(m, seek, out bool part);
        if (s == null || s.Hero == null) return true;
        // Hornets who are hidden or waiting stand still.
        if (!always && part && s.State != Presence.Active && m is HeroController or HeroAnimationController or HeroWaterController) return false;
        scope = Save();
        Coop.Use(s.Index);
        if (part) { Sender = s.Index; Running = null; } else Sender = -1;
        Toucher = null;
        if (!part || Vital(m.transform)) Scripts.Remind(m, s.Hero);
        return true;
    }

    public static void EnterLife(MonoBehaviour m, bool waits, bool end, out Scope scope) {
        scope = default;
        if (!Coop.Joined) return;
        var s = Whose(m, false, out bool part) ?? (waits ? Coop.Slots[0] : null);
        if (s == null || s.Hero == null && Coop.Pending == null) return;
        if (waits && !part && m is TrackTriggerObjects or TriggerEnterEvent or NPCControlBase) s = Coop.Slots[0];
        scope = Save();
        Coop.Use(s.Index);
        if (part) Sender = s.Index;
        if (end && waits) Scripts.Remind(m, s.Hero);
    }

    /// False: what happens to one Hornet isn't news to the others, nor to their displays.
    public static bool Hear(EventRegister r, out Scope scope) {
        scope = default;
        if (!Coop.Joined) return true;
        var s = Whose(r, false, out bool part);
        if (!part) return true;
        // The parcel is everybody's, and player 1's display shows it.
        if (Sender >= 0 && Sender != s.Index) { if (r.GetComponent<DeliveryHudIcon>() == null) return false; }
        scope = Save();
        Coop.Use(s.Index); Sender = s.Index;
        return true;
    }

    // ---- scenes ----------------------------------------------------------------------------

    private static bool Held(Slot s) => s.Alive && s.Hero.controlReqlinquished && Coop.Slots.Contains(s);

    /// Scenes are often played by several objects in turn: one takes a Hornet's control away, another
    /// lays them down, a third wakes them up, and each looks for "the" Hornet. All have to mean the same.
    private static bool Stages(Fsm f, Binding b) {
        if (b.Stage is { } known) return known;
        b.Stage = false;
        if (b.At == null || b.At.GetComponentInParent<HealthManager>() != null || f.States == null) return false;
        foreach (var state in f.States) foreach (var a in state.Actions) {
            string on = a switch {
                CallMethodProper c when Control(c.methodName?.Value) => c.gameObject.GameObject?.Name,
                SendMessage m when Control(m.functionCall?.FunctionName) => m.gameObject.GameObject?.Name,
                SetMeshRenderer r => r.gameObject.GameObject?.Name,
                SetParent p => p.gameObject.GameObject?.Name,
                Tk2dPlayAnimation t => t.gameObject.GameObject?.Name,
                Tk2dPlayAnimationWithEvents t => t.gameObject.GameObject?.Name,
                _ => null };
            if (on != null && (on.StartsWith("Hero") || on.StartsWith("Knight"))) { b.Stage = true; return true; }
        }
        return false;
    }
    private static bool Control(string method) => method is "RelinquishControl" or "RegainControl" or "StopAnimationControl" or "StartAnimationControl" or "AffectedByGravity";

    /// Whoever set this off, if they are being held at the moment.
    private static void Pin(Fsm f, Binding b, FsmEvent e) {
        if (b.Kind != Kind.World) return;
        if (b.Pin != null) { if (Held(b.Pin)) return; pins.Remove(b); b.Pin = null; }
        // Benches overhear everything. What means nothing to them doesn't seat anybody, so they stay free for the others.
        if (e != null && f.Name.StartsWith("Bench Control") && !Heeds(f, e)) return;
        Slot by = Sender >= 0 && Sender < Coop.Slots.Count ? Coop.Slots[Sender] : null;
        if (by == null && Running != null && Running != f && bindings.TryGetValue(Running, out var from)) by = from.Pin ?? from.Slot;
        if (by == null || !Held(by) || !Stages(f, b)) return;
        // Benches tell the whole room that somebody sits down. A scene that is busy with somebody else goes on being about them.
        if (Holding(f, b) is { } other && other != by) return;
        b.Pin = by; pins.Add(b);
    }
    private static bool Heeds(Fsm f, FsmEvent e) => f.GlobalTransitions.Any(t => t.EventName == e.Name) || f.ActiveState is { } now && now.Transitions.Any(t => t.EventName == e.Name);
    private static readonly List<Binding> pins = new();

    /// Traps and bosses that chew on somebody: until they let go it is the same one, no matter who comes closer.
    private static bool Reeling(Slot s) => s.Alive && FSMUtility.LocateFSM(s.Hero.gameObject, Roars)?.ActiveStateName is { } n && (n.StartsWith("Wound") || n.StartsWith("Hero Grab"));
    private static bool Bites(Binding b) => b.Prey != null && Coop.Slots.Contains(b.Prey) && (Held(b.Prey) || b.Prey.Alive && Time.time < b.Bitten + 0.3f);
    [HarmonyPatch]
    private static class ChewPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { "TakeQuickDamage", "TakeQuickDamageSimple", "TakeChompDamage" }.SelectMany(n => AccessTools.GetDeclaredMethods(typeof(HeroController)).Where(m => m.Name == n));
        private static void Prefix(HeroController __instance) {
            if (Coop.Joined && Running != null && bindings.TryGetValue(Running, out var b) && b.Kind == Kind.World && Coop.Of(__instance) is { } s) { b.Prey = s; b.Bitten = Time.time; }
        }
    }

    /// Many hits are dealt by two: what hurts tells a Hornet to reel, and strikes the last blow a moment later. It has to be the same Hornet.
    [HarmonyPatch(typeof(Fsm), nameof(Fsm.BroadcastEventToGameObject), typeof(GameObject), typeof(FsmEvent), typeof(FsmEventData), typeof(bool), typeof(bool))]
    private static class WoundPatch {
        private static void Prefix(GameObject __0, FsmEvent __1) {
            if (Coop.Joined && Running != null && __0 != null && __1 != null && __1.Name.StartsWith("MULTI ") && bindings.TryGetValue(Running, out var b) && b.Kind == Kind.World
                && Coop.Of(__0.transform) is { } s && s.Hero.gameObject == __0) { b.Prey = s; b.Bitten = Time.time; }
            if (Coop.Joined && Running != null && __0 != null && __1?.Name is "HERO GRAB" or "HERO GRAB VULNERABLE" && Coop.Of(__0.transform) is { } held && held.Hero.gameObject == __0) Grip(held);
        }
    }

    /// Whoever is grabbed belongs to the grabber until it lets go: to the machine that does it, and to those that run it as a part of theirs.
    private static void Grip(Slot s) {
        for (var f = Running; f != null; f = f.Host) if (Get(f) is { Kind: Kind.World } b) { b.Wounded = s; grips[s] = f; }
    }
    private static readonly Dictionary<Slot, Fsm> grips = new();

    /// Only the grabber frees a Hornet it has grabbed. If it is gone, or has forgotten about her, nobody would.
    public static void Loosen(Slot s) {
        if (!grips.TryGetValue(s, out var by)) return;
        var f = FSMUtility.LocateFSM(s.Hero.gameObject, Roars);
        if (f == null || f.ActiveStateName is not { } n || !n.StartsWith("Hero Grab")) { grips.Remove(s); s.Lost = 0f; return; }
        bool gone = n == "Hero Grab" && (by.GameObject == null || !by.GameObject.activeInHierarchy || by.ActiveStateName == "Idle");
        s.Lost = gone ? s.Lost + Time.deltaTime : 0f;
        if (s.Lost < 1.5f) return;
        Plugin.Log.LogWarning($"Player {s.Id + 1} was grabbed by something that is gone. Letting go");
        grips.Remove(s); s.Lost = 0f;
        Run(f, s, () => f.SendEvent("HERO GRAB RELEASE FORCED"));
    }

    /// Who dies in the grip of something is never let go of: they would stay unseen, even when they are up again.
    public static void Drop(Slot s) {
        grips.Remove(s); s.Lost = 0f;
        var f = FSMUtility.LocateFSM(s.Hero.gameObject, Roars);
        if (f?.ActiveStateName is { } n && n.StartsWith("Hero Grab")) Run(f, s, () => f.SendEvent("ROAR WOUND CANCEL"));
    }

    /// Some things have done their work when they have killed Hornet, as the room begins anew then. Here it goes on.
    public static void Sated() {
        foreach (var p in PlayMakerFSM.FsmList.ToArray())
            if (p != null && p.isActiveAndEnabled && p.ActiveStateName == "Kill Hornet" && p.Fsm.GetState("Throw Hero") != null) p.SetState("Throw Hero");
    }

    /// The same for a scene that ends with the blow that kills: it takes its other way out, and the blow after that kills as well.
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.WillDamageCauseDeath))]
    private static class LastBlowPatch {
        private static void Postfix(HeroController __instance, ref bool __result) {
            if (__result && Coop.Joined && Running?.GetState("Kill Hero") is { Transitions.Length: 0 } && Coop.Of(__instance) is { } s && Rules.DiesAlone(s)) __result = false;
        }
    }

    /// Whoever's needle, spell or tool this is.
    public static Slot Striker(HitInstance hit) {
        if (hit.Source == null) return null;
        if (Coop.Of(hit.Source.transform) is { } s) return s;
        return OwnerOf(hit.Source.transform);
    }

    /// Silk pods remember who was there when they grew. The silk is for whoever cuts them.
    [HarmonyPatch(typeof(SilkcatcherPlant), nameof(SilkcatcherPlant.Hit))]
    private static class PodPatch {
        private static void Prefix(SilkcatcherPlant __instance, HitInstance damageInstance) {
            if (Coop.Joined && Striker(damageInstance) is { Hero: not null } s) __instance.heroController = s.Hero;
        }
    }

    private static Slot striker;
    [HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Hit))]
    private static class StrikePatch {
        private static void Prefix(HitInstance hitInstance, out Slot __state) {
            __state = striker; striker = null;
            if (!Coop.Joined || hitInstance.Source == null) return;
            striker = Striker(hitInstance);
        }
        private static void Finalizer(Slot __state) => striker = __state;
    }

    /// The sand centipedes of a room have one mouth between them, which is far away. It drags down whoever stepped on them.
    private const string Bite = "CENTIPEDE DAMAGE";
    private static readonly List<Binding> prey = new();
    /// The others play on, so the camera does too.
    [HarmonyPatch(typeof(CameraController), nameof(CameraController.FreezeInPlace))]
    private static class BittenPatch { private static bool Prefix() => !Coop.Joined || Running == null || !bindings.TryGetValue(Running, out var b) || b.Prey == null; }
    [HarmonyPatch]
    private static class BitePatch {
        private static bool again;
        private static IEnumerable<MethodBase> TargetMethods() => new[] { typeof(RangeAttackGroup), typeof(RangeAttacker) }.Select(t => (MethodBase) AccessTools.Method(t, "OnCustomDamageTriggerEntered"));
        private static bool Prefix(MonoBehaviour __instance, Collider2D collision, GameObject sender, MethodBase __originalMethod) {
            if (!Coop.Joined || again || collision.gameObject.layer != 20 || Coop.Of(collision.transform) is not { } s) return true;
            prey.RemoveAll(b => b.At == null || !Bites(b));
            if (prey.Exists(b => b.Prey == s)) return false;
            if (prey.Count > 0) { // its mouth is full
                if (s.Hero.CanTakeDamageIgnoreInvul()) RunFor(s, () => s.Hero.TakeDamage(__instance.gameObject, GlobalEnums.CollisionSide.bottom, 1, GlobalEnums.HazardType.SINK));
                return false;
            }
            again = true;
            try { RunFor(s, () => __originalMethod.Invoke(__instance, new object[] { collision, sender })); } finally { again = false; }
            return false;
        }
    }
    public static bool Pinned(Slot s) => pins.Exists(b => b.Pin == s) && Held(s);

    /// The machines that are busy with them.
    public static IEnumerable<Fsm> Holders(Slot s) {
        if (s.Talker is Fsm g && g.GameObject != null) yield return g;
        foreach (var p in PlayMakerFSM.FsmList) if (p != null && p.Fsm != s.Talker && bindings.TryGetValue(p.Fsm, out var b) && b.Pin == s) yield return p.Fsm;
    }
    /// Nothing holds them any more.
    public static void Release(Slot s) {
        foreach (var b in pins.Where(b => b.Pin == s).ToList()) { b.Pin = null; pins.Remove(b); }
        s.Talker = null; grips.Remove(s); s.Lost = 0f;
    }

    /// What held a Hornet is gone and nothing else is busy with them: nobody would ever let them go.
    public static bool Abandoned(Slot s) {
        if (!Held(s)) return false;
        if (s.Talker is InteractableBase i && (i == null || !i.gameObject.activeInHierarchy)) return true;
        if (s.Talker is not Fsm g) return false;
        // Back to looking out for somebody who comes near: it has forgotten whom it holds.
        // The same when it has been switched off, though what it is part of stays.
        bool idle = g.ActiveStateName is "In Range" or "Out Of Range" || g.Name.StartsWith("Bench Control") && g.ActiveStateName is "Idle" or "Inert"
            || g.ActiveState == null || g.FsmComponent != null && !g.FsmComponent.enabled;
        if (!idle && g.GameObject != null && g.GameObject.activeInHierarchy) return false;
        return !pins.Exists(b => b.Pin == s && b.At != null && b.At.gameObject.activeInHierarchy && (!idle || b.At.gameObject != g.GameObject));
    }

    /// Whoever it has taken control of, until it lets go.
    private static Slot Holding(Fsm f, Binding b) {
        foreach (var s in Coop.Slots)
            if (s.Talker is Fsm g && s.Hero != null && s.Hero.controlReqlinquished && (g == f || g.GameObject != null && b.At != null && (g.GameObject.transform.IsChildOf(b.At) || b.At.IsChildOf(g.GameObject.transform)))) return s;
        return null;
    }

    private static Slot Choose(Fsm f, Binding b) {
        switch (b.Kind) {
            case Kind.Hero: return Coop.Slots.Contains(b.Slot) ? b.Slot : null;
            case Kind.Vitals: return Coop.Slots.Contains(b.Owner) ? b.Owner : null;
            case Kind.Fade: return Coop.Slots[0];
            case Kind.Interface:
                if (Talking is { } t) return t;
                if (pins.Find(x => x.Pin != null && Held(x.Pin)) is { } scene) return scene.Pin;
                if (Opener is { } op) return op;
                return b.Slot is { Alive: true } && Coop.Slots.Contains(b.Slot) ? b.Slot : Coop.Slots[0];
        }
        if (b.Only != null && Coop.Slots.Contains(b.Only)) return b.Only;
        // A machine that another one runs as a part of itself is about the same Hornet.
        if (f.Host is { } host && host != f && Get(host) is { Kind: Kind.World } hb) return Running == host && hb.Slot != null && Coop.Slots.Contains(hb.Slot) ? hb.Slot : Choose(host, hb);
        // Nobody else gets the blow that ends a flurry: the one it caught would stay wounded for good.
        if (b.Wounded != null) { if (Coop.Slots.Contains(b.Wounded) && Reeling(b.Wounded)) return b.Wounded; b.Wounded = null; }
        if (Bites(b)) return b.Prey;
        b.Prey = null;
        // Somebody can sit down on a bench while another one is held by a scene that has told the bench about it.
        if (b.Pin != null && Held(b.Pin) && !(Scripts.With(b.At, out var user) && user != b.Pin && Holding(f, b) != b.Pin)) return b.Pin;
        if (Holding(f, b) is { } held) return held;
        if (Scripts.With(b.At, out var engaged)) return engaged;
        if (Toucher != null) return Toucher;
        for (var t = b.At; owned.Count > 0 && t != null; t = t.parent) if (owned.TryGetValue(t.gameObject, out var o) && Coop.Slots.Contains(o)) return o;
        // Whoever plays is meant, not somebody who only stands closer.
        if (Regions.Performer(b.At) is { } player && Listens(f)) { b.Next = Time.time + 0.5f; return player; }
        if (b.Due != null) { if (Time.time < b.Until && b.Due.Alive && Coop.Slots.Contains(b.Due)) return b.Due; b.Due = null; }
        var here = b.Slot;
        if (inside.Count > 0 && b.At != null && inside.TryGetValue(b.At.gameObject, out var set) && set.Count > 0) { // others may have been here before anybody joined
            foreach (var c in set) if (c != null && Coop.Of(c.transform) is { Alive: true } s && Acted(s)) { b.Next = Time.time + 0.3f; return s; }
        }
        if (here != null && Time.time < b.Next && here.Alive && Coop.Slots.Contains(here)) return here;
        b.Next = Time.time + 0.2f;
        if (b.At == null) return here ?? Coop.Slots[0];
        return Coop.Nearest(b.At.position, here, b.Head);
    }

    private static bool Listens(Fsm f) => f.ActiveState?.Actions is { } doing && doing.Any(a => a is CheckHeroPerformanceRegionBase or GetHeroCState { VariableName: { Value: "needolinPlayingMemory" or "needolinPlaying" } });

    /// Traps that count who is in reach get whoever is, and not somebody close by.
    [HarmonyPatch]
    private static class ReachPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { typeof(CheckTrackTriggerCount), typeof(CheckTrackTriggerCountV2) }.Select(t => (MethodBase) AccessTools.Method(t, "CheckCount"));
        private static void Postfix(FsmStateAction __instance, bool __result) {
            if (!__result || !Coop.Joined || Running != __instance.Fsm || !bindings.TryGetValue(__instance.Fsm, out var b) || b.Kind != Kind.World || Busy(__instance.Fsm, b) != null) return;
            var track = __instance is CheckTrackTriggerCount one ? one.track : ((CheckTrackTriggerCountV2) __instance).track;
            if (track == null) return;
            Slot best = null; float d = float.MaxValue;
            foreach (var g in track.InsideGameObjects) {
                if (g == null || Coop.Of(g.transform) is not { Alive: true } s) continue;
                if (s == b.Slot) return;
                float x = Vector2.Distance(s.Hero.transform.position, track.transform.position);
                if (x < d) { d = x; best = s; }
            }
            if (best != null) { b.Due = best; b.Until = Time.time + 1f; }
        }
    }

    private static readonly HashSet<string> news = new() { "FSM CANCEL", "HERO DAMAGED", "HERO DAMAGED EXTRA", "HERO SURFACE ENTER", "HERO SURFACE EXIT", "HERO HAZARD DEATH", "HERO HAZARD WATER DEATH" };
    /// Whom this holds, talks to or shows something at the moment, or null.
    private static Slot Busy(Fsm f, Binding b) {
        if (b.Kind == Kind.Interface) return Talking ?? (PlayerData.instance.isInventoryOpen ? Opener : null);
        if (b.Kind != Kind.World) return null;
        if (b.Wounded != null && Coop.Slots.Contains(b.Wounded) && Reeling(b.Wounded)) return b.Wounded;
        if (Bites(b)) return b.Prey;
        if (b.Pin != null && Held(b.Pin)) return b.Pin;
        return Holding(f, b) ?? (Scripts.With(b.At, out var engaged) ? engaged : null);
    }

    private static HeroActions ActionsOf(Slot s) => s.Index == Coop.Cur ? GameManager.UnsafeInstance.inputHandler.inputActions : s.Actions;
    private static bool Acted(Slot s) { var a = ActionsOf(s); return a.Up.WasPressed || a.Down.WasPressed || a.Attack.WasPressed || a.Jump.WasPressed; }
    private static bool Pressed(Slot s, bool first) { var a = ActionsOf(s); return a.OpenInventory.WasPressed || a.QuickMap.WasPressed; }

    private static void Bind(Fsm f, Binding b, Slot to) {
        if (b.Slot == to) return;
        b.Slot = to;
        if (to.Hero != null && f.ActiveState?.Actions is { } doing) foreach (var a in doing) if (a != null) Scripts.Remind(a, to.Hero);
        if (to.Hero == null || f.Variables == null) return;
        foreach (var v in f.Variables.GameObjectVariables) {
            var go = v.Value;
            if (go == null || b.At != null && go.transform.IsChildOf(b.At)) continue;
            var whose = Coop.Of(go.transform);
            if (whose != null && whose != to) v.Value = Twin(go.transform, whose.Hero.transform, to.Hero.transform);
        }
    }

    /// The same part of another Hornet.
    private static GameObject Twin(Transform part, Transform from, Transform to) {
        if (part == from) return to.gameObject;
        string path = part.name;
        for (var t = part.parent; t != from; t = t.parent) path = t.name + "/" + path;
        var twin = to.Find(path);
        return twin != null ? twin.gameObject : part.gameObject; // something hung onto that Hornet only
    }

    private static bool Enter(Fsm f, FsmEvent e, out Scope scope) {
        scope = default;
        if (!Coop.Joined) return true;
        var b = Get(f);
        if (b == null) return true;
        if (b.Loose && b.At != null) {
            var of = Vital(b.At) ? Panel.OwnerOf(b.At) ?? Coop.Slots[0] : Running != null && bindings.TryGetValue(Running, out var maker) ? maker.Owner : null;
            if (of != null) { b.Kind = Kind.Vitals; b.Owner = of; }
        }
        // What one Hornet has run into isn't news to another one's copy.
        if (e != null && Sender >= 0 && b.Only != null && Coop.Slots.Contains(b.Only) && b.Only.Index != Sender) return false;
        if (e != null && Sender >= 0) {
            // What happens to one Hornet is announced to the whole scene. It isn't news to the others.
            if (b.Kind == Kind.Hero && b.Slot.Index != Sender) return false;
            if (b.Kind == Kind.Vitals && b.Owner.Index != Sender) return false;
            if (b.Kind == Kind.Fade && Rules.Quiet(Coop.Slots[Sender])) return false;
            // Nor to what holds somebody else, which would break off without letting go of them.
            if (news.Contains(e.Name) && Busy(f, b) is { } with && with.Index != Sender) return false;
        }
        else if (e != null && b.Kind == Kind.Hero && b.Slot.Index != Coop.Cur && e.Name == "FSM CANCEL" && Coop.Playing) return false;
        // The display itself adds the mask to the save data, so only one may.
        else if (e != null && b.Kind == Kind.Vitals && e.Name is "ADD BLUE HEALTH" or "ADD QUEUED BLUE HEALTH" or "ADD PURPLE HEALTH" && b.Owner.Index != Coop.Cur) return false;
        // Some grab by telling a Hornet that they are wounded, and never take hold of them themselves.
        if (e != null && e.Name == "WOUND START" && b.Kind == Kind.Hero && Running != null && bindings.TryGetValue(Running, out var grabber) && grabber.Kind == Kind.World) { grabber.Prey = grabber.Wounded = b.Slot; grabber.Bitten = Time.time; }
        if (Running != null || e != null && Sender >= 0 || b.Pin != null) Pin(f, b, e);
        var s = b.Lead ? Coop.Slots[0] : Choose(f, b);
        if (e != null && Sender >= 0 && e.Name == Bite && b.Kind == Kind.World) { s = Coop.Slots[Sender]; b.Prey = s; b.Bitten = Time.time; prey.Add(b); }
        // Whoever struck a guard gets the answer, not somebody who only stands closer.
        if (e != null && b.Kind == Kind.World && e.Name == "BLOCKED HIT" && striker is { Alive: true } && Coop.Slots.Contains(striker) && !Bites(b) && !(b.Pin != null && Held(b.Pin))) { s = striker; b.Next = Time.time + 0.3f; }
        if (s == null) return true;
        // What they have set off goes on being about them, until it has taken hold of them or has had the time to.
        if (e != null && b.Kind == Kind.World && s == Toucher && s.Alive) { b.Due = s; b.Until = Time.time + 0.5f; }
        scope = Save();
        Coop.Use(s.Index);
        if (b.Kind == Kind.Hero) { Sender = s.Index; Running = null; Toucher = null; }
        else { Sender = b.Kind == Kind.Vitals ? s.Index : -1; Running = f; Bind(f, b, s); }
        return true;
    }

    /// As if they had touched it.
    public static void Touched(Slot s, Action what) {
        var scope = Save();
        try { Coop.Use(s.Index); Sender = -1; Toucher = s; Running = null; what(); } finally { Back(scope); }
    }

    public static void RunFor(Slot s, Action what) {
        var scope = Save();
        try { Coop.Use(s.Index); Sender = s.Index; Toucher = null; Running = null; what(); } finally { Back(scope); }
    }

    /// Does something to a state machine from outside, as if it did it itself.
    public static void Run(PlayMakerFSM p, Slot s, Action what) {
        var scope = Save();
        try { Coop.Use(s.Index); Sender = s.Index; Toucher = null; Running = p.Fsm; what(); } finally { Back(scope); }
    }

    [HarmonyPatch]
    private static class FsmPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { "Update", "FixedUpdate", "LateUpdate", "Start", "OnEnable", "OnDisable" }.Select(n => (MethodBase) AccessTools.Method(typeof(Fsm), n, Type.EmptyTypes));
        private static void Prefix(Fsm __instance, out Scope __state) => Enter(__instance, null, out __state);
        private static void Finalizer(Scope __state) => Back(__state);
    }

    [HarmonyPatch(typeof(Fsm), nameof(Fsm.ProcessEvent))]
    private static class EventPatch {
        private static bool Prefix(Fsm __instance, FsmEvent fsmEvent, out Scope __state) {
            __state = default;
            if (!Coop.Joined) return true;
            if (fsmEvent != null && fsmEvent.Name == "BG CLOSE") Rules.GatesClose();
            if (fsmEvent != null && fsmEvent.Name == "AUTO CLOSE" && Toucher is { Alive: true } climber && __instance.ActiveStateName == "Opened") Rules.GatesClose(climber);
            return Enter(__instance, fsmEvent, out __state);
        }
        private static void Finalizer(Scope __state) => Back(__state);
    }

    /// Tools are shared, so everybody hears of a change, whoever made it.
    [HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.SendEquippedChangedEvent))]
    private static class EquipPatch {
        private static void Prefix(out Scope __state) { __state = default; if (!Coop.Joined || Loadout.On) return; __state = Save(); Sender = -1; Toucher = null; Running = null; }
        private static void Finalizer(Scope __state) => Back(__state);
    }

    /// Benches tell everybody who has put their name down.
    [HarmonyPatch(typeof(EventRegister), nameof(EventRegister.SendEvent), typeof(int), typeof(GameObject))]
    private static class RestPatch {
        private static readonly int rest = "BENCHREST".GetHashCode();
        private static void Prefix(int eventNameHash, out Scope __state) {
            __state = default;
            if (eventNameHash == rest) { Coop.Left.Clear(); if (Coop.Joined) Rules.Rested(); }
            // Water, lifts and the like tell "the" Hornet to stop what they are doing. Others would lose their dash or bind and never get control back.
            else if (Coop.Joined && Sender < 0 && Coop.Playing && personal.Contains(eventNameHash)) { __state = Save(); Sender = Coop.Cur; }
        }
        private static void Finalizer(Scope __state) => Back(__state);
        private static readonly HashSet<int> personal = new() { EventRegisterEvents.FsmCancel, EventRegisterEvents.HeroSurfaceEnter, EventRegisterEvents.HeroSurfaceExit, EventRegisterEvents.HeroHazardDeath, EventRegisterEvents.HeroHazardWaterDeath, EventRegisterEvents.HeroDamaged, EventRegisterEvents.HeroDamagedExtra, EventRegisterEvents.AddBlueHealth, EventRegisterEvents.AddQueuedBlueHealth };
    }

    /// There is one quick map on the screen. It stays open until the last one who is looking at it puts it away.
    [HarmonyPatch(typeof(EventRegister), nameof(EventRegister.SendEvent), typeof(int), typeof(GameObject))]
    private static class MapPatch {
        private static readonly int open = "OPEN QUICK MAP".GetHashCode(), close = "CLOSE QUICK MAP".GetHashCode();
        private static bool Prefix(int eventNameHash) => eventNameHash != open && eventNameHash != close || !Coop.Joined || !Coop.Playing || Sender < 0 || !Coop.Slots.Exists(s => s.Index != Sender && Reads(s));
        private static bool Reads(Slot s) => s.Alive && FSMUtility.LocateFSM(s.Hero.gameObject, "Map Control")?.ActiveStateName is "Open Map" or "Map Idle" or "Walk Left" or "Walk Right" or "Turn L?" or "Turn R?";
    }

    /// Hornets tell "the" HUD that they have been healed. Opening and closing is copied by Panel.
    [HarmonyPatch(typeof(Fsm), nameof(Fsm.BroadcastEventToGameObject), typeof(GameObject), typeof(FsmEvent), typeof(FsmEventData), typeof(bool), typeof(bool))]
    private static class HudPatch {
        private static void Prefix(ref GameObject go, FsmEvent fsmEvent) {
            int by = Sender >= 0 ? Sender : Coop.Cur;
            if (!Coop.Joined || by <= 0 || by >= Coop.Slots.Count || go == null || go.layer != 5 || fsmEvent == null || fsmEvent.Name is "IN" or "OUT" or "OUT INSTANT") return;
            var hud = GameCameras.instance.hudCanvasSlideOut.gameObject;
            if (go != hud && go.transform.parent != hud.transform || Panel.Of(Coop.Slots[by]) is not { } p) return;
            if (go == hud) go = p.root;
            else if (p.root.transform.Find(go.name) is { } part) go = part.gameObject; // benches talk to "Health"
        }
    }

    private static readonly Dictionary<Slot, Slot> roared = new(); // who holds their ears because somebody else was roared at
    private static float deaf;

    /// The roar is over for the one it was meant for, so it is for everybody.
    public static void Unroar() {
        if (roared.Count == 0) { deaf = 0f; return; }
        Slot stuck = null;
        foreach (var r in roared) {
            bool gone = !Coop.Slots.Contains(r.Key) || r.Key.Hero == null;
            if (gone || !Locked(r.Key)) { roared.Remove(r.Key); return; }
            if (!Coop.Slots.Contains(r.Value) || r.Value.Hero == null || !Locked(r.Value)) stuck = r.Key;
        }
        deaf = stuck != null ? deaf + Time.deltaTime : 0f;
        if (deaf < 0.5f) return;
        deaf = 0f; roared.Remove(stuck);
        Plugin.Log.LogInfo($"Player {stuck.Id + 1} was left covering their ears");
        var f = FSMUtility.LocateFSM(stuck.Hero.gameObject, "Roar and Wound States");
        Run(f, stuck, () => f.SendEvent("ROAR EXIT"));
    }
    private static bool Locked(Slot s) => FSMUtility.LocateFSM(s.Hero.gameObject, "Roar and Wound States")?.ActiveStateName is { } n && n != "Idle" && n != "Init";

    /// A boss that roars at one Hornet roars at all of them. By the end of it another one may be nearest, so the end is for all, too.
    [HarmonyPatch]
    private static class RoarPatch {
        private static bool busy;
        private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[] {
            AccessTools.Method(typeof(FSMUtility), nameof(FSMUtility.SendEventToGameObject), new[] { typeof(GameObject), typeof(FsmEvent), typeof(bool) }),
            AccessTools.Method(typeof(Fsm), nameof(Fsm.BroadcastEventToGameObject), new[] { typeof(GameObject), typeof(FsmEvent), typeof(FsmEventData), typeof(bool), typeof(bool) }) };
        private static void Prefix(GameObject __0, FsmEvent __1, out Slot __state) {
            __state = null;
            if (!Coop.Joined || busy || __0 == null || __1 == null || !__1.Name.StartsWith("ROAR")) return;
            if (Coop.Of(__0.transform) is not { } s || s.Hero.gameObject != __0) return;
            __state = s; busy = true;
        }
        private static void Finalizer(Slot __state) { if (__state != null) busy = false; }
        private static void Postfix(GameObject __0, FsmEvent __1, Slot __state) {
            if (__state is not { } s) return;
            bool enter = __1.Name.Contains("ENTER");
            if (enter) Rules.Wake();
            // A scene that wakes "the" Hornet itself doesn't know about the others.
            var ev = __1.Name == "ROAR EXIT SCENE" ? FsmEvent.GetFsmEvent("ROAR EXIT") : __1;
            var from = FSMUtility.LocateFSM(__0, Roars);
            foreach (var o in Coop.Slots) {
                if (o == s || o.Hero == null || enter && !o.Alive) continue;
                if (enter && Occupied(o)) { spared[o] = o.Talker; continue; }
                bool freed = !enter && __1.Name.StartsWith("ROAR EXIT") && spared.TryGetValue(o, out var with) && with == o.Talker && o.Hero.controlReqlinquished && !Occupied(o);
                if (enter || __1.Name.StartsWith("ROAR EXIT")) spared.Remove(o);
                if (freed) {
                    // The conversation has ended meanwhile, and left it to the roar to let go of them.
                    Coop.As(o, () => { o.Hero.RegainControl(); o.Hero.StartAnimationControlToIdle(); });
                    continue;
                }
                var to = FSMUtility.LocateFSM(o.Hero.gameObject, Roars);
                if (to == null) continue;
                if (enter && from != null) {
                    foreach (var v in from.FsmVariables.GameObjectVariables) if (v.Name == "Roar Wave Emitter") to.FsmVariables.FindFsmGameObject(v.Name).Value = v.Value;
                    to.FsmVariables.FindFsmFloat("Push Strength").Value = from.FsmVariables.FindFsmFloat("Push Strength").Value;
                }
                Run(to, o, () => to.SendEvent(ev.Name));
                if (enter) roared[o] = s; else roared.Remove(o);
            }
        }
    }
    /// Whoever sits or is in the middle of a conversation doesn't listen to roars. One that is over doesn't count: many bosses
    /// talk first, and whoever has talked to them is only let go when the roar ends.
    private static bool Occupied(Slot s) {
        if (s.Talker == null || !s.Hero.controlReqlinquished) return false;
        if (s.Talker is Fsm f && f.Name.StartsWith("Bench Control")) return true;
        return DialogueBox._instance is { } box && box != null && (box.isDialogueRunning || box.isBoxOpen) || Open(DialogueYesNoBox._instance) || Open(QuestYesNoBox._instance);
    }
    private static bool Open(YesNoBox b) => b != null && b.pane != null && b.pane.IsPaneActive;
    private static readonly Dictionary<Slot, object> spared = new(); // who didn't listen, and what they were busy with
    private const string Roars = "Roar and Wound States";

    [HarmonyPatch(typeof(FindGameObject), "Find")]
    private static class FindPatch {
        private static void Postfix(FindGameObject __instance) {
            if (!Coop.Joined || __instance.store?.Value == null) return;
            var s = Coop.Of(__instance.store.Value.transform);
            if (s != null && s != Coop.Current && Coop.Current.Hero != null) __instance.store.Value = Twin(__instance.store.Value.transform, s.Hero.transform, Coop.Current.Hero.transform);
        }
    }

    // ---- triggers ------------------------------------------------------------------------

    /// Returns false if the game shouldn't hear about it: somebody leaves while somebody else stays.
    private static bool Touch(Component self, Collider2D other, bool enter, bool exit, out Scope scope) {
        scope = default;
        if (!Coop.Joined || other == null) return true;
        var s = Coop.Of(other.transform);
        if (s == null) return true;
        if (enter || exit) {
            inside.TryGetValue(self.gameObject, out var set);
            if (enter) { if (set == null) inside[self.gameObject] = set = new(); set.Add(other); }
            else {
                if (set != null) {
                    set.Remove(other);
                    foreach (var c in set) if (c != null && c.isActiveAndEnabled && c.name == other.name && Coop.Of(c.transform) is { Alive: true } o && o != s) return false;
                }
                if (StillIn(self, other, s)) return false;
            }
        }
        scope = Save();
        Coop.Use(s.Index);
        Sender = -1; Toucher = s;
        return true;
    }

    /// Somebody leaves while somebody else stays.
    public static bool Others(Component area, Collider2D left) => Coop.Joined && area != null && left != null && Coop.Of(left.transform) is { Hero: not null } s && StillIn(area, left, s);

    /// Somebody may have been in there before anybody counted, like player 1 when the others join.
    private static bool StillIn(Component self, Collider2D other, Slot leaving) {
        bool body = other == leaving.Hero.col2d;
        if (!body && other.gameObject != leaving.Hero.heroBox.gameObject) return false;
        var areas = self.GetComponents<Collider2D>();
        foreach (var o in Coop.Slots) {
            if (o == leaving || !o.Alive) continue;
            var theirs = body ? o.Hero.col2d : o.Hero.heroBox.GetComponent<Collider2D>();
            foreach (var a in areas) if (a.isActiveAndEnabled && theirs != null && a.IsTouching(theirs)) return true;
        }
        return false;
    }

    /// Waits for somebody to walk in, and then locks the doors.
    private static readonly ConditionalWeakTable<Fsm, HashSet<string>> arenas = new();
    private static bool Arena(Fsm f) {
        if (!arenas.TryGetValue(f, out var doors)) {
            doors = new HashSet<string>();
            if (f.States.Any(s => s.Actions.Any(a => a is SendEventByName { sendEvent: { Value: "BG CLOSE" or "BG QUICK CLOSE" } } or CallMethodProper { methodName: { Value: "StartBattle" or "LockInBattle" or "DoStartBattle" } }))) // a state that leads there without somebody walking in again
                foreach (var s in f.States) if (s.Actions.Any(a => a is Trigger2dEvent or Trigger2dEventLayer) && s.Transitions.Length > 0) doors.Add(s.Name);
            arenas.Add(f, doors);
        }
        return doors.Count > 0 && doors.Contains(f.ActiveStateName);
    }

    [HarmonyPatch]
    private static class ArenaPatch {
        private static IEnumerable<MethodBase> TargetMethods() => from t in new[] { typeof(Trigger2dEvent), typeof(Trigger2dEventLayer) } from n in new[] { "DoTriggerEnter2D", "DoTriggerStay2D" } select (MethodBase) AccessTools.DeclaredMethod(t, n) into m where m != null select m;
        private static bool Prefix(FsmStateAction __instance, Collider2D __0, MethodBase __originalMethod) {
            if (!Coop.Joined || __0 == null || Coop.Of(__0.transform) is not { } who || !Arena(__instance.Fsm)) return true;
            if (__instance is Trigger2dEvent t) {
                if (!__originalMethod.Name.Contains((int) t.trigger == (int) PlayMakerUnity2d.Trigger2DType.OnTriggerEnter2D ? "Enter" : (int) t.trigger == (int) PlayMakerUnity2d.Trigger2DType.OnTriggerStay2D ? "Stay" : "none")) return true;
                if (!t.collideTag.IsNone && !string.IsNullOrEmpty(t.collideTag.Value) && t.collideTag.Value != "Untagged" && !__0.CompareTag(t.collideTag.Value)) return true;
            }
            return Rules.EnterArena(who, __instance.Fsm.GameObject, who.Hero.transform == __0.transform);
        }
    }

    /// The same if the machine is somewhere else than the place it watches.
    [HarmonyPatch]
    private static class FarArenaPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { "TriggerEnter2D", "TriggerStay2D" }.Select(n => (MethodBase) AccessTools.DeclaredMethod(typeof(Trigger2dEvent), n));
        private static bool Prefix(Trigger2dEvent __instance, Collider2D __0, MethodBase __originalMethod) {
            if (!Coop.Joined || __0 == null || __instance.gameObject.OwnerOption == OwnerDefaultOption.UseOwner || Coop.Of(__0.transform) is not { } who || !Arena(__instance.Fsm)) return true;
            if (!__originalMethod.Name.Contains((int) __instance.trigger == (int) PlayMakerUnity2d.Trigger2DType.OnTriggerEnter2D ? "Enter" : (int) __instance.trigger == (int) PlayMakerUnity2d.Trigger2DType.OnTriggerStay2D ? "Stay" : "none")) return true;
            if (__instance.collideTag is { IsNone: false, Value: { Length: > 0 } tag } && tag != "Untagged" && !__0.CompareTag(tag) || __instance.gameObject.GameObject.Value is not { } place || place == null) return true;
            return Rules.EnterArena(who, place, who.Hero.transform == __0.transform, __instance.Fsm.GameObject);
        }
    }

    /// Hornet falling ill is player 1's part of the story. Somebody who runs ahead doesn't start it.
    [HarmonyPatch(typeof(Trigger2dEvent), "TriggerEnter2D")]
    private static class SicknessPatch {
        private static bool Prefix(Trigger2dEvent __instance, Collider2D __0) => !Coop.Joined || __0 == null || Coop.Of(__0.transform) is not { Index: > 0 } || __instance.Fsm.GameObject is not { } o || o.name != Rules.Sickness;
    }

    private static Collider2D ColliderOf(object o) => o as Collider2D ?? (o as Collision2D)?.collider;

    // Scripts that remember only that "somebody" is inside.
    private static readonly HashSet<Type> yesOrNo = new() { typeof(PlayMakerUnity2DProxy), typeof(HeroDetect), typeof(GrimmEnemyRange), typeof(EnemyWakeRegion), typeof(RegionSetAudio), typeof(RainVibrationRegion), typeof(SceneryTriggerCircle), typeof(TriggerActivateComponent), typeof(GradeTrigger), typeof(Remasker), typeof(ActivationRange), typeof(FadeGroup), typeof(PlayParticleEffects), typeof(PlayParticleOnEntry), typeof(HeroVibrationRegionBasic), typeof(TriggerEvent), typeof(WaterfallRegion) };

    [HarmonyPatch]
    private static class ScriptTouchPatch {
        private static IEnumerable<MethodBase> TargetMethods() {
            foreach (var t in typeof(HeroController).Assembly.GetTypes()) {
                if (!typeof(MonoBehaviour).IsAssignableFrom(t) || t.IsGenericType) continue;
                foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!m.IsAbstract && m.ReturnType == typeof(void) && m.Name is "OnTriggerEnter2D" or "OnTriggerStay2D" or "OnTriggerExit2D" or "OnCollisionEnter2D" or "OnCollisionStay2D" or "OnCollisionExit2D" && m.GetParameters().Length == 1) yield return m;
            }
        }
        private static bool Prefix(MonoBehaviour __instance, object __0, MethodBase __originalMethod, out Scope __state) {
            __state = default;
            if (!Coop.Joined) return true;
            // A part of somebody, or something they have thrown: its own business.
            if (Whose(__instance, false, out bool part) is { } own && (part || !OnScreen(__instance.transform) && !Scripts.With(__instance.transform, out _))) {
                __state = Save();
                Coop.Use(own.Index); if (part) { Sender = own.Index; Running = null; Toucher = null; }
                return true;
            }
            bool known = yesOrNo.Contains(__instance.GetType());
            bool go = Touch(__instance, ColliderOf(__0), known && __originalMethod.Name == "OnTriggerEnter2D", known && __originalMethod.Name == "OnTriggerExit2D", out __state);
            if (go && __state.On) Scripts.Remind(__instance, Coop.Current.Hero);
            return go;
        }
        private static void Finalizer(Scope __state) => Back(__state);
    }

    [HarmonyPatch]
    private static class FsmTouchPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { "OnTriggerEnter2D", "OnTriggerStay2D", "OnTriggerExit2D", "OnCollisionEnter2D", "OnCollisionStay2D", "OnCollisionExit2D" }.Select(n => (MethodBase) AccessTools.Method(typeof(Fsm), n));
        private static bool Prefix(Fsm __instance, object __0, MethodBase __originalMethod, out Scope __state) {
            __state = default;
            if (!Coop.Joined) return true;
            var b = Get(__instance);
            if (b == null) return true;
            if (b.Kind == Kind.Hero) return Enter(__instance, null, out __state); // landing ends a sprint
            if (b.Only != null && ColliderOf(__0) is { } c && Coop.Of(c.transform) is { } other && other != b.Only) return false;
            return Touch(__instance.FsmComponent, ColliderOf(__0), __originalMethod.Name == "OnTriggerEnter2D", __originalMethod.Name == "OnTriggerExit2D", out __state);
        }
        private static void Finalizer(Scope __state) => Back(__state);
    }

    /// Places that are watched by a machine somewhere else tell it through these.
    [HarmonyPatch]
    private static class ProxyTouchPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { "Enter", "Stay", "Exit" }.Select(n => (MethodBase) AccessTools.Method(typeof(Fsm).Assembly.GetType("PlayMakerTrigger" + n + "2D"), "OnTrigger" + n + "2D"));
        private static bool Prefix(MonoBehaviour __instance, Collider2D __0, MethodBase __originalMethod, out Scope __state) {
            __state = default;
            if (!Coop.Joined || Coop.Of(__instance.transform) != null || OwnerOf(__instance.transform) != null) return true;
            return Touch(__instance, __0, __originalMethod.Name == "OnTriggerEnter2D", __originalMethod.Name == "OnTriggerExit2D", out __state);
        }
        private static void Finalizer(Scope __state) => Back(__state);
    }

    // ---- the Hornets' own parts ------------------------------------------------------------

    [HarmonyPatch]
    private static class HeroPatch {
        private static readonly HashSet<string> messages = new() { "Start", "OnEnable", "OnDisable", "Update", "FixedUpdate", "LateUpdate", "LateFixedUpdate", "TakeDamage", "TakeQuickDamage", "TakeQuickDamageSimple", "TakeFrostDamage", "DoSpecialDamage", "AddHealth", "AddSilk", "TakeSilk", "AddSilkParts", "MaxHealth", "TakeHealth", "Die" };
        private static IEnumerable<MethodBase> TargetMethods() {
            foreach (var t in new[] { typeof(HeroController), typeof(HeroBox) })
                foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (messages.Contains(m.Name) && m.ReturnType == typeof(void)) yield return m;
        }
        private static bool Prefix(MonoBehaviour __instance, MethodBase __originalMethod, out Scope __state) => EnterScript(__instance, false, out __state, __originalMethod.Name is "Start" or "OnEnable" or "OnDisable");
        private static void Finalizer(Scope __state) => Back(__state);
    }

    /// Starting up, a Hornet drops parcels that are in a hurry. Not when somebody joins.
    [HarmonyPatch(typeof(DeliveryQuestItem), nameof(DeliveryQuestItem.BreakTimedNoEffects))]
    private static class ParcelPatch { private static bool Prefix() => !Coop.Joined || Coop.Cur == 0; }

    /// A Hornet's coroutines go on in their own context. This looks at all that are started, because
    /// the methods that make them are so short that the runtime copies them into their callers, where
    /// a patch doesn't reach them.
    [HarmonyPatch(typeof(MonoBehaviour), nameof(MonoBehaviour.StartCoroutine), typeof(System.Collections.IEnumerator))]
    private static class CoroutinePatch {
        private static readonly Dictionary<Type, FieldInfo> self = new();
        private static void Prefix(MonoBehaviour __instance, ref System.Collections.IEnumerator routine) {
            if (!Coop.Joined || routine == null || Coop.Wrapped(routine)) return;
            var type = routine.GetType(); var from = routine;
            Note(from, type);
            if (type.DeclaringType == typeof(GameManager)) {
                if (type.Name.StartsWith("<PlayerDeadFromHazard>")) routine = Coop.Wrap(Coop.Current, Rules.HazardAlone(Coop.Current));
                return; // the others move everybody
            }
            if (type.DeclaringType == typeof(HeroController)) {
                if (!self.TryGetValue(type, out var f)) self[type] = f = AccessTools.Field(type, "<>4__this");
                if (f?.GetValue(routine) is not HeroController h || Coop.Of(h) is not { } s) return;
                routine = Coop.Wrap(s, type.Name.StartsWith("<Die>") && (Rules.DiesAlone(s) || Rules.Ending(s)) ? Rules.DieAlone(s) : routine);
            } else if (type.DeclaringType == typeof(BouncePod) || type.DeclaringType == typeof(BounceShared) || type.DeclaringType == typeof(BounceBalloon)) {
                // Pulling somebody onto a flower or balloon goes on being about them, not about player 1.
                if (!self.TryGetValue(type, out var f)) self[type] = f = AccessTools.Field(type, "hc");
                var s = Coop.Of(f?.GetValue(routine) is HeroController h ? h : HeroController.instance);
                if (s == null) return;
                routine = Coop.Wrap(s, routine);
            } else if (__instance != null && type.Assembly == typeof(HeroController).Assembly && __instance is not (GameManager or UIManager or CameraController or InputHandler)) {
                // What somebody has set off goes on being about them.
                var s = Whose(__instance, false, out bool part);
                s ??= Toucher ?? (Sender >= 0 && Sender < Coop.Slots.Count ? Coop.Slots[Sender] : null) ?? (striker != null && Coop.Slots.Contains(striker) ? striker : null) ?? (Running != null ? Coop.Current : null);
                if (s == null || s.Hero == null) return;
                routine = Coop.Wrap(s, routine, part);
            }
            if (routine != from) { wrapped.Remove(from); wrapped.Add(from, routine); }
        }
    }
    private static readonly ConditionalWeakTable<System.Collections.IEnumerator, System.Collections.IEnumerator> wrapped = new();

    // Coroutines keep the Hornet they began with in their own variables, like the black thread that lies in wait for them.
    private static readonly List<WeakReference> routines = new();
    private static readonly Dictionary<Type, FieldInfo[]> kept = new();
    private static void Note(System.Collections.IEnumerator routine, Type type) {
        if (!kept.TryGetValue(type, out var fields))
            kept[type] = fields = type.Assembly != typeof(HeroController).Assembly ? Array.Empty<FieldInfo>()
                : AccessTools.GetDeclaredFields(type).Where(f => f.FieldType == typeof(HeroController) || f.FieldType == typeof(Transform) || f.FieldType == typeof(GameObject)).ToArray();
        if (fields.Length == 0) return;
        if (routines.Count % 64 == 63) routines.RemoveAll(w => !w.IsAlive);
        routines.Add(new WeakReference(routine));
    }

    /// Somebody leaves the game: who was waiting for them turns to somebody else.
    public static void Release(HeroController gone, HeroController stays) {
        foreach (var w in routines) {
            if (w.Target is not { } routine) continue;
            foreach (var f in kept[routine.GetType()]) {
                var v = f.GetValue(routine);
                object now = ReferenceEquals(v, gone) ? stays : ReferenceEquals(v, gone.transform) ? stays.transform : ReferenceEquals(v, gone.gameObject) ? stays.gameObject : null;
                if (now != null) f.SetValue(routine, now);
            }
        }
    }
    [HarmonyPatch(typeof(MonoBehaviour), nameof(MonoBehaviour.StopCoroutine), typeof(System.Collections.IEnumerator))]
    private static class StopPatch { private static void Prefix(ref System.Collections.IEnumerator routine) { if (routine != null && wrapped.TryGetValue(routine, out var w)) routine = w; } }

    [HarmonyPatch(typeof(HeroController), "Awake")]
    private static class AwakePatch {
        private static void Prefix(HeroController __instance) { if (Coop.Pending is { Hero: null }) Coop.Arrive(__instance); }
    }

    /// Things in a room ask to be told when the Hornet has arrived. One that is gone by then throws, which
    /// ends the arrival halfway, and as it never takes its name off the list, every later one as well.
    [HarmonyPatch(typeof(HeroController), "SendHeroInPosition")]
    private static class ArrivalPatch {
        private static readonly FieldInfo[] lists = new[] { "heroInPosition", "heroInPositionDelayed" }.Select(n => AccessTools.Field(typeof(HeroController), n)).ToArray();
        private static bool Prefix(HeroController __instance, bool forceDirect) {
            if (!Coop.Joined) return true;
            if (!__instance.isHeroInPrePosition) __instance.SendPreHeroInPosition(forceDirect);
            __instance.isHeroInPosition = true;
            __instance.animCtrl.waitingToEnter = false;
            if (Coop.Cur == 0) GameManager.UnsafeInstance.cameraCtrl.ResetStartTimer();
            foreach (var list in lists) {
                if (list.GetValue(__instance) is not HeroController.HeroInPosition all) continue;
                foreach (var one in all.GetInvocationList()) {
                    try { ((HeroController.HeroInPosition) one)(false); }
                    catch (Exception e) {
                        list.SetValue(__instance, Delegate.Remove((Delegate) list.GetValue(__instance), one));
                        Plugin.Log.LogWarning($"Player {Coop.Of(__instance)?.Id + 1} arrived, but {one.Method.DeclaringType} is gone: {e.GetType().Name}");
                    }
                }
            }
            __instance.vignetteFSM.SendEvent("RESET");
            return false;
        }
    }

    /// Remember which scene object has taken control of a Hornet.
    [HarmonyPatch]
    private static class ControlPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { "RelinquishControl", "RelinquishControlNotVelocity", "RegainControl" }.Select(n => (MethodBase) AccessTools.Method(typeof(HeroController), n));
        private static void Postfix(HeroController __instance, MethodBase __originalMethod) {
            if (!Coop.Joined || Coop.Of(__instance) is not { } s) return;
            if (__originalMethod.Name == "RegainControl" || Gone(s.Talker)) s.Talker = null; // whoever sets off on a journey is still held by the last room when the next one takes over
            if (__originalMethod.Name == "RegainControl") return;
            if (Running != null) s.Talker ??= Running;
            else if (Scripts.Blocking is { } i && i != null && Scripts.Engaged == s) s.Talker ??= i;
        }
    }

    private static bool Gone(object talker) => talker is UnityEngine.Object o && o == null || talker is Fsm f && f.GameObject == null;

    /// Scenes wait until a Hornet has turned round. Who dies or is struck meanwhile never ends the turn, and the scene would wait for good.
    private static readonly List<HeroTurnToFace> turns = new();
    [HarmonyPatch(typeof(HeroTurnToFace), nameof(HeroTurnToFace.OnEnter))]
    private static class TurnPatch { private static void Postfix(HeroTurnToFace __instance) { if (Coop.Joined && __instance.heroAnimator != null) turns.Add(__instance); } }
    public static void Unturn() {
        for (int i = turns.Count - 1; i >= 0; i--) {
            var t = turns[i];
            bool over = t.heroAnimator == null || !t.Active || t.Fsm?.GameObject == null;
            if (!over && t.heroAnimator.IsPlaying("TurnWalk")) continue;
            turns.RemoveAt(i);
            if (over) continue;
            var s = Coop.Of(t.hc);
            t.OnExit();
            if (s is { State: Presence.Active }) Coop.As(s, s.Hero.StartAnimationControl);
            t.Finish();
        }
        for (int i = poses.Count - 1; i >= 0; i--) {
            var (p, clip) = poses[i];
            bool over = p.sprite == null || !p.Active || p.Fsm?.GameObject == null;
            if (!over && p.sprite.CurrentClip == clip && p.sprite.Playing) continue;
            poses.RemoveAt(i);
            if (over) continue;
            p.Fsm.Event(p.AnimationCompleteEvent);
            p.Finish();
        }
    }
    /// Somebody has left the game while a scene waited for a movement of theirs, which will never end now.
    public static void Excuse(Slot gone) {
        var body = gone.Hero.GetComponent<tk2dSpriteAnimator>();
        foreach (var p in PlayMakerFSM.FsmList.ToArray()) {
            if (p == null || p.Fsm?.ActiveState is not { } state || p.transform.IsChildOf(gone.Hero.transform) || state.Actions == null) continue;
            foreach (var a in state.Actions.ToArray()) {
                if (p.Fsm.ActiveState != state) break;
                if (a == null || !a.Active || a.Finished) continue;
                var fields = AccessTools.GetDeclaredFields(a.GetType());
                if (!fields.Exists(f => f.FieldType == typeof(tk2dSpriteAnimator) && ReferenceEquals(f.GetValue(a), body))) continue;
                foreach (var f in fields) if (f.FieldType == typeof(FsmEvent) && f.GetValue(a) is FsmEvent e && p.Fsm.ActiveState == state) p.Fsm.Event(e);
                a.Finish();
            }
        }
    }
    /// The same with any other movement of theirs. The game has made a second version of this step that does it by itself, but still uses the first in many places.
    private static readonly List<(Tk2dPlayAnimationWait, tk2dSpriteAnimationClip)> poses = new();
    [HarmonyPatch(typeof(Tk2dPlayAnimationWait), nameof(Tk2dPlayAnimationWait.OnEnter))]
    private static class PosePatch {
        private static void Postfix(Tk2dPlayAnimationWait __instance) {
            if (Coop.Joined && __instance.sprite != null && !__instance.Finished && Coop.Slots.Exists(s => s.Hero != null && s.Hero.gameObject == __instance.sprite.gameObject)) poses.Add((__instance, __instance.sprite.CurrentClip));
        }
    }

    /// This step, which takes control of Hornet and gives it back in a hundred places, goes on using the first one it has ever seen.
    [HarmonyPatch(typeof(HeroControllerMethods), nameof(HeroControllerMethods.OnEnter))]
    private static class MethodsPatch { private static void Prefix(HeroControllerMethods __instance) { if (Coop.Joined && Coop.Current?.Hero is { } h && h != null) __instance.heroController = h; } }

    /// What comes after a movement of a Hornet's is about her.
    [HarmonyPatch(typeof(tk2dSpriteAnimator), nameof(tk2dSpriteAnimator.UpdateAnimation))]
    private static class MovedPatch {
        private static void Prefix(tk2dSpriteAnimator __instance, out Scope __state) {
            __state = default;
            if (!Coop.Joined) return;
            foreach (var s in Coop.Slots) if (s.Index != Coop.Cur && s.Hero != null && s.Hero.gameObject == __instance.gameObject) { __state = Save(); Coop.Use(s.Index); return; }
        }
        private static void Finalizer(Scope __state) => Back(__state);
    }

    // ---- things that fly about ---------------------------------------------------------------

    [HarmonyPatch(typeof(ObjectPool), nameof(ObjectPool.Spawn), typeof(GameObject), typeof(Transform), typeof(Vector3), typeof(Quaternion))]
    private static class SpawnPatch {
        private static void Postfix(GameObject __result) {
            if (!Coop.Joined || __result == null) return;
            if (Sender >= 0) owned[__result] = Coop.Slots[Sender]; else owned.Remove(__result);
        }
    }

    // ---- housekeeping ----------------------------------------------------------------------

    public static object BenchOf(HeroController h) {
        RestBench best = null; float d = float.MaxValue;
        foreach (var b in UnityEngine.Object.FindObjectsByType<RestBench>(FindObjectsSortMode.None)) {
            if (b.GetComponent<HeroController>() != null) continue;
            float x = Vector2.Distance(b.transform.position, h.transform.position);
            if (x < d) { d = x; best = b; }
        }
        return best != null ? best.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName.StartsWith("Bench Control"))?.Fsm ?? (object) best : null;
    }

    /// Somebody is leaving: whatever was busy with them turns to the others. Their Hornet still exists.
    public static void Forget(Slot s) {
        foreach (var p in PlayMakerFSM.FsmList)
            if (p != null && p.Fsm != null && bindings.TryGetValue(p.Fsm, out var b) && b.Slot == s && b.Kind != Kind.Hero)
                Bind(p.Fsm, b, Coop.Slots.Count > 2 && b.At != null ? Coop.Nearest(b.At.position) : Coop.Slots[0]);
        foreach (var k in owned.Where(p => p.Value == s).Select(p => p.Key).ToList()) owned.Remove(k);
    }

    /// A new Hornet has arrived. Some of its parts may have started before anybody knew whose they are.
    public static void Adopt(HeroController h) {
        foreach (var p in h.GetComponentsInChildren<PlayMakerFSM>(true)) if (p.Fsm != null) bindings.Remove(p.Fsm);
    }

    /// A Hornet cancels everything when it starts. State machines that were still waiting to look around (the quick map does) never do it then.
    public static void SetUp(HeroController h) {
        foreach (var p in h.GetComponentsInChildren<PlayMakerFSM>()) {
            if (p.Fsm is not { Started: true } f || f.GetState("Init") is not { } init) continue;
            if (init.Actions.Any(a => a is GetOwner { storeGameObject.Value: null } or FindChild { storeResult.Value: null } or FindGameObject { store.Value: null })) f.SetState("Init");
        }
    }

    public static void Clean() {
        foreach (var b in pins.Where(b => b.At == null || b.Pin == null || !Held(b.Pin)).ToList()) { b.Pin = null; pins.Remove(b); }
        foreach (var k in owned.Keys.Where(k => k == null).ToList()) owned.Remove(k);
        foreach (var k in inside.Keys.Where(k => k == null).ToList()) inside.Remove(k);
    }
}
