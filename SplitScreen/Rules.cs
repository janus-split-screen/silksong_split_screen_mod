using System.Collections;
using System.Collections.Generic;
using GlobalEnums;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace SplitScreen;

/// A way out of the room that somebody is waiting at.
public class Exit { public string Key; public Bounds Area; public GatePosition Side; public bool Fight; public GameObject Arena; public Vector2 Stand; public bool Floats, Swims, There;
    /// Set once they have changed their mind: they are on the way back from From to Home.
    public Vector2? Home; public Vector2 From; public float Way; public Vector2? Mark; }

/// What happens when players die, reach exits, or run into something scripted.
public static class Rules {
    private static GameManager gm => GameManager.UnsafeInstance;
    private static readonly Dictionary<Slot, List<Vector2>> trails = new();
    private static readonly HashSet<Slot> quiet = new(); // respawning alone, without the screen going black
    private static float sample, gates = -99f;
    private static string room;

    public static bool Quiet(Slot s) => quiet.Contains(s);
    private static bool Living(Slot s) => s.State is Presence.Active or Presence.Waiting;

    // ---- presence ------------------------------------------------------------------------

    /// Ends whatever a Hornet was in the middle of, like swimming, focusing or a crystal dash.
    private static void Cancel(HeroController h, int index) {
        int was = Routing.Sender; Routing.Sender = index;
        try {
            h.CancelDownspike(); h.CancelAttack();
            EventRegister.SendEvent(EventRegisterEvents.FsmCancel);
            var water = h.GetComponent<HeroWaterController>();
            if (water != null && water.IsInWater) water.ExitWaterRegionIfInside();
        } finally { Routing.Sender = was; }
    }

    private static void Freeze(Slot s) {
        Routing.Drop(s);
        Coop.As(s, () => {
            var h = s.Hero;
            Cancel(h, s.Index);
            h.SetHeroParent(null);
            Object.DontDestroyOnLoad(h.gameObject);
            h.ResetMotion(); h.ResetAttacks(); h.ResetLook();
            h.IgnoreInput();
            h.rb2d.linearVelocity = Vector2.zero;
            h.rb2d.simulated = false;
            Box(h, false);
            PlayerData.instance.isInvincible = true;
            s.Talker = null; s.Locks.Clear();
            Rinse(h);
        });
    }

    /// The part of a Hornet that gets hurt and caught has a body of its own, so it stays solid to traps unless it is switched off too.
    private static void Box(HeroController h, bool on) { if (h.heroBox.TryGetComponent(out Collider2D c)) c.enabled = on; }

    /// The deep sea's salt shakes the screen and the controller until it is washed off. The game does that when it puts them
    /// back, which somebody who is down or off the stage never is.
    private static void Rinse(HeroController h) {
        if (!h.cState.inSaltWater && !h.cState.isSalted && h.saltAmount <= 0f) return;
        foreach (var r in new[] { h.saltDeathAnticCameraRumble, h.saltDeathAnticScreenRumble, h.saltedCameraRumble, h.saltedScreenRumble, h.slightlySaltedCameraRumble, h.slightlySaltedScreenRumble }) r.CancelShake();
        foreach (var f in new[] { h.saltWaterFlash, h.saltAnticFlash }) if (h.spriteFlash.IsFlashing(true, f)) h.spriteFlash.CancelRepeatingFlash(f);
        h.saltWaterFlash = h.saltAnticFlash = default;
        h.cState.inSaltWater = h.cState.isSalted = false;
        h.ResetSaltEffect();
        EventRegister.SendEvent(EventRegisterEvents.SaltUpdateHealth);
    }

    /// Where the story makes Hornet ill, the game takes hold of player 1 and darkens the room around them.
    internal const string Sickness = "Weakness Scene";
    /// The states of that scene while Hornet is ill. It comes to rest in several others, before and after.
    private static readonly HashSet<string> ill = new() { "Take Control", "Weakness Start", "Weak Walk Start", "Weak Walk Idle", "Walk In Extra", "Weak Rise To Idle",
        "Facing L?", "Facing R?", "Turn", "Restart Weak Idle", "Walk L", "Walk R", "Try Attack", "Attack Antic", "Jump Antic", "Jump", "Start Fall", "Fall", "Land",
        "Weak Start", "Fade", "Audio Fade", "Get Up" };
    private static PlayMakerFSM sickness; private static float look;

    // Not whether they have control: falling on spikes gives it back for a while.
    internal static bool Ill => sickness != null && sickness.isActiveAndEnabled && ill.Contains(sickness.ActiveStateName);

    /// The others are ill with them: they walk along, and step out again when player 1 is well.
    private static void Unwell(Slot lead) {
        if (sickness == null && Time.time >= look) { look = Time.time + 1f; var o = GameObject.Find(Sickness); if (o != null) sickness = o.LocateMyFSM("Control"); }
        if (!Ill || lead.State != Presence.Active || lead.Hero == null) return;
        foreach (var s in Coop.Slots) if (s.Index > 0 && s.Hero != null && s.Health > 0 && s.State is Presence.Active or Presence.Waiting) { Hide(s); walkers.Add(s); }
    }

    /// Those who came through an exit behind player 1, and are seen walking in behind them.
    private static readonly HashSet<Slot> walkers = new();

    /// They can't be moved by the game yet, so they are shown doing what player 1 does, a step behind. The same on the way out, for those who were there.
    private static void WalkIn(Slot s, Slot lead) {
        var h = s.Hero; var first = lead.Hero;
        bool leaving = gm.GameState == GameState.EXITING_LEVEL && h.renderer.enabled;
        bool shown = walkers.Contains(s) && lead.State == Presence.Active && first != null && first.renderer.enabled && !first.cState.dead && !first.cState.hazardDeath
            && (leaving || first.isHeroInPosition && gm.GameState is GameState.ENTERING_LEVEL or GameState.PLAYING);
        if (first != null) {
            var to = first.transform.position + (shown ? Vector3.right * ((first.cState.facingRight ? -1.1f : 1.1f) * s.Index) : Vector3.zero);
            // On the way out nobody steps back: who is already further along goes on.
            float pace = first.rb2d.linearVelocity.x;
            if (leaving && shown && Mathf.Abs(pace) > 0.1f && (h.transform.position.x - to.x) * pace > 0f) to = h.transform.position + Vector3.right * (pace * Time.deltaTime);
            // When player 1 turns round they cross to the other side on foot.
            else if (leaving && shown && Vector2.Distance(h.transform.position, to) < 8f) to = Vector3.MoveTowards(h.transform.position, to, (first.rb2d.linearVelocity.magnitude + 4f) * Time.deltaTime);
            else if (shown && h.renderer.enabled) to.x = Mathf.MoveTowards(h.transform.position.x, to.x, (Mathf.Abs(first.rb2d.linearVelocity.x) + 4f) * Time.deltaTime);
            h.transform.position = to;
        }
        if (h.renderer.enabled != shown) h.renderer.enabled = shown;
        if (!shown) return;
        var scale = h.transform.localScale; scale.x = first.transform.localScale.x; h.transform.localScale = scale;
        h.cState.facingRight = first.cState.facingRight;
        h.StopAnimationControl();
        var theirs = h.animCtrl.animator; var shownNow = first.animCtrl.animator; var clip = shownNow.CurrentClip;
        if (clip != null && (theirs.CurrentClip != clip || !theirs.Playing && shownNow.Playing)) theirs.Play(clip);
    }

    /// Takes a Hornet off the stage. They follow player 1 until they can step out again.
    public static void Hide(Slot s) {
        if (s.Hero == null) return;
        Freeze(s);
        s.Hero.renderer.enabled = false;
        s.State = Presence.Following;
        s.Exit = null; s.Timer = 0f;
    }

    /// Puts a Hornet into the room and hands them over to their player.
    public static void Appear(Slot s, Vector2 at) {
        var h = s.Hero;
        if (h == null) return;
        bool dead = s.State == Presence.Dead || s.Health <= 0;
        s.State = Presence.Active; s.Exit = null; s.Timer = 0f; s.Talker = null; walkers.Remove(s);
        Coop.As(s, () => {
            Cancel(h, s.Index);
            h.StopAllCoroutines();
            h.hazardInvulnRoutine = null; h.takeDamageCoroutine = null;
            h.SetHeroParent(null);
            h.rb2d.simulated = true; h.rb2d.isKinematic = false;
            Box(h, true);
            h.transform.position = new Vector3(at.x, at.y, 0.004f);
            h.transform.rotation = Quaternion.identity;
            h.gameObject.layer = 9; h.heroBox.HeroBoxNormal(); HeroBox.Inactive = false;
            h.frostAmount = h.saltAmount = 0f; h.isSilkRegenBlocked = false;
            h.renderer.enabled = true; h.renderer.forceRenderingOff = false;
            h.ResetMotion();
            h.cState.dead = h.cState.hazardDeath = h.cState.hazardRespawning = h.cState.recoiling = h.cState.recoilFrozen = h.cState.invulnerable = h.cState.superDashing = h.cState.spellQuake = h.cState.isFrostDeath = h.cState.swimming = h.cState.isBinding = false;
            h.exitedSuperDashing = h.exitedQuake = h.exitedSprinting = h.exitedSwimming = h.enterWithoutInput = false; // or they would wait for the rest of a sprint, without control
            h.SetLockStates(HeroLockStates.None);
            h.invPulse.StopInvulnerablePulse();
            // What the game clears on leaving a room, it only clears for player 1.
            h.cState.ClearInvulnerabilitySources(); h.inputBlockers.Clear(); h.IsStunned = h.BlockSceneTransition = false;
            h.sceneEntryGate = null;
            h.controlReqlinquished = true; h.isHeroInPosition = true;
            h.RegainControl();
            h.StartAnimationControl();
            if (dead) {
                int was = Routing.Sender; Routing.Sender = s.Index;
                try { h.ClearEffectsInstant(); } finally { Routing.Sender = was; } // maggots and the like, as the game does it for player 1
                Revive(s.Back); s.Back = 1f; if (s.Fallen) healed.Remove(s); }
            h.FinishedEnteringScene(true, false);
            h.AcceptInput();
            PlayerData.instance.disablePause = false; PlayerData.instance.atBench = false;
        });
        s.Safe = at; s.HasSafe = true;
        Trail(s).Clear();
        Surface(s);
    }

    private static void Revive(float part) {
        var d = PlayerData.instance;
        d.health = Mathf.Max(1, Mathf.CeilToInt(d.CurrentMaxHealth * part)); d.healthBlue = 0;
        healed.Add(Coop.Current);
    }
    private static readonly HashSet<Slot> healed = new(); // the health displays have to hear who is back

    /// The smoke over the last mask only starts when somebody is hurt. Who gets up with one mask has to be shown it too.
    private static void LastMask(Slot s) {
        foreach (var p in PlayMakerFSM.FsmList.ToArray())
            if (p != null && p.FsmName == "Low Health FX" && (Panel.OwnerOf(p.transform) ?? Coop.Slots[0]) == s) Routing.Run(p, s, () => p.SendEvent("HERO DAMAGED"));
    }

    private static List<Vector2> Trail(Slot s) { if (!trails.TryGetValue(s, out var t)) trails[s] = t = new(); return t; }

    [HarmonyPatch(typeof(BattleScene), "OnTriggerEnter2D")]
    private static class BattlePatch {
        private static bool Prefix(BattleScene __instance, Collider2D collision) {
            if (!Coop.Joined || !collision.CompareTag("Player") || collision.GetComponent<HeroController>() is not { isHeroInPosition: true } h || Coop.Of(h) is not { } s) return true;
            if (__instance.currentWave != 0 || __instance.completed || __instance.started || __instance.loopsUntilDeactivate > 0) return true;
            return EnterArena(s, __instance.gameObject, true);
        }
    }
    /// Walls that shoot up behind whoever walks on, like the Splinter Queen's thorns.
    [HarmonyPatch(typeof(ActivateChildrenOnContact), "OnTriggerEnter2D")]
    private static class WallPatch {
        private static bool Behind(Slot o, Slot s, Transform t) {
            float wall = t.TransformPoint(t.GetComponent<Collider2D>().offset).x; // asleep it has no bounds
            return (o.Hero.transform.position.x - wall) * Mathf.Sign(s.Hero.transform.position.x - wall) < 2.5f;
        }
        private static bool Wall(Transform t) => t.gameObject.layer == 8 && t.GetComponent<Collider2D>() is { isTrigger: false };
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(ActivateChildrenOnContact __instance, Collider2D collision, out Slot __state) {
            __state = null;
            if (!Coop.Joined || !__instance.setActive || !collision.CompareTag("Player") || Coop.Of(collision.transform) is not { } s) return true;
            bool walls = false, split = false;
            foreach (Transform t in __instance.transform) {
                if (t.gameObject.activeSelf || !Wall(t)) continue;
                walls = true;
                foreach (var o in Coop.Slots) split |= o != s && Living(o) && Behind(o, s, t);
            }
            if (!walls) return true;
            if (split && !EnterArena(s, __instance.gameObject, true)) return false;
            __state = s;
            return true;
        }
        private static void Postfix(ActivateChildrenOnContact __instance, Slot __state) {
            if (__state == null) return;
            foreach (Transform t in __instance.transform) {
                if (!Wall(t)) continue;
                foreach (var o in Coop.Slots) {
                    if (o == __state || o.Hero == null || !Behind(o, __state, t)) continue;
                    if (Living(o)) Appear(o, __state.Hero.transform.position);
                    else if (o.State == Presence.Dead) { var p = __state.Hero.transform.position; p.z = o.Hero.transform.position.z; o.Hero.transform.position = p; o.Safe = p; }
                }
            }
        }
    }

    [HarmonyPatch(typeof(BattleScene), nameof(BattleScene.LockInBattle))]
    private static class LockPatch { private static void Prefix() { if (Coop.Joined) GatesClose(); } }

    // ---- exits ---------------------------------------------------------------------------

    /// Somebody isn't at this exit (yet). Everybody has to want the same one.
    private static bool Apart(Slot s, string key) => Coop.Joined && Plugin.Exits.Value == ExitRule.WaitForEverybody
        && Coop.Slots.Exists(o => o != s && Living(o) && (o.State != Presence.Waiting || o.Exit.Key != key || o.Exit.Home != null));

    private static void Park(Slot s, Exit e) {
        e.Swims = s.Hero.cState.swimming;
        Freeze(s);
        s.State = Presence.Waiting; s.Exit = e; s.Timer = 0f;
        var h = s.Hero; var p = h.transform.position; var b = e.Area;
        // Step back into the room so the waiting player can be seen.
        switch (e.Side) {
            case GatePosition.left: p.x = b.max.x + 1f; break;
            case GatePosition.right: p.x = b.min.x - 1f; break;
            case GatePosition.top: p.y = b.min.y - 2f; break;
            case GatePosition.bottom: p.y = b.max.y + 2f; break;
        }
        Stand(s, e, p); // they glide there from where they are
        h.renderer.enabled = true;
        Coop.As(s, () => h.animCtrl.StopControl());
        Pose(s, "Fall");
        Settle(s);
    }

    /// Where to wait. At a way up or down: in the air, always. Elsewhere on the ground below, or else on the ledge they
    /// have come from, or else in the air.
    private static void Stand(Slot s, Exit e, Vector2 p) {
        const float reach = 9f;
        float feet = Feet(s);
        int place = Coop.Slots.FindAll(o => o != s && o.State == Presence.Waiting && o.Exit.Key == e.Key).Count;
        bool right = s.Hero.transform.localScale.x < 0f;
        if (e.Swims || e.Side is GatePosition.top or GatePosition.bottom) { e.Floats = true; e.Stand = p + Vector2.right * ((right ? -1.6f : 1.6f) * place); return; }
        var hit = Physics2D.Raycast(p, Vector2.down, reach, 1 << 8);
        var floor = new Vector2(p.x, hit.point.y + feet);
        if (hit.collider != null && hit.distance > 0.05f && Dry(floor)) e.Stand = floor;
        else if (!e.Fight && s.HasSafe && Trail(s).FindLastIndex(t => Vector2.Distance(t, p) < reach && Floored(s, t)) is >= 0 and var k) e.Stand = Trail(s)[k];
        else { e.Floats = true; e.Stand = p + Vector2.right * ((right ? -1.6f : 1.6f) * place); return; }
        if (place > 0) e.Stand = Beside(e.Stand, right, place);
    }
    private static float Feet(Slot s) {
        var box = (BoxCollider2D) s.Hero.col2d; // frozen it has no bounds
        return (box.size.y / 2f - box.offset.y) * Mathf.Abs(box.transform.lossyScale.y) + 0.02f;
    }
    /// A place that was safe once may have opened since, like a hatch in the floor.
    private static bool Floored(Slot s, Vector2 at) => Grounded(s, at) && Dry(at);
    private static bool Grounded(Slot s, Vector2 at) => Physics2D.Raycast(at, Vector2.down, Feet(s) + 0.3f, 1 << 8).collider != null && !Hurts(at);
    private static bool Hurts(Vector2 p) => System.Array.Exists(Physics2D.OverlapCircleAll(p, 0.6f), c => c.GetComponent<DamageHero>() is { hazardType: not HazardType.ENEMY and not HazardType.NON_HAZARD });
    private static bool Dry(Vector2 p) {
        foreach (var c in Physics2D.OverlapCircleAll(p, 0.6f))
            if (c.GetComponentInParent<SurfaceWaterRegion>() != null || c.GetComponent<DamageHero>() is { hazardType: not HazardType.ENEMY and not HazardType.NON_HAZARD }) return false;
        return true;
    }

    private static void Pose(Slot s, string clip) => Coop.As(s, () => {
        // Without a cloak there is none to drop with, and the ordinary pictures of that have one.
        if (clip is "Fall" or "Umbrella Float" && s.Hero.Config is { ForceBareInventory: true } bare && bare.GetAnimationClip("Airborne") != null) clip = "Airborne";
        s.Hero.animCtrl.animator.Play(s.Hero.animCtrl.GetClip(clip));
    });

    /// They drop to where they wait, and stand or drift there.
    private static void Settle(Slot s) {
        var e = s.Exit; var t = s.Hero.transform; var p = (Vector2) t.position;
        if (e.Home is { } home) {
            // In an arc, so that they come down onto a ledge and don't cut through its side.
            e.Way = Mathf.MoveTowards(e.Way, 1f, Time.deltaTime / Mathf.Clamp(Vector2.Distance(e.From, home) / 18f, 0.2f, 1.2f));
            float u = Mathf.SmoothStep(0f, 1f, e.Way), lift = Mathf.Abs(home.x - e.From.x) > 0.5f ? 1.5f : 0f;
            var over = new Vector2((e.From.x + home.x) / 2f, Mathf.Max(e.From.y, home.y) + lift);
            p = lift > 0f ? Vector2.Lerp(Vector2.Lerp(e.From, over, u), Vector2.Lerp(over, home, u), u) : Vector2.Lerp(e.From, home, u);
        } else if (!e.There) {
            p = Vector2.MoveTowards(p, e.Stand, 22f * Time.deltaTime);
            if (Vector2.Distance(p, e.Stand) < 0.01f) { e.There = true; s.Timer = Mathf.Max(s.Timer, 0.01f); Pose(s, e.Floats ? "Umbrella Float" : "Idle"); }
        } else if (e.Floats) p = e.Stand + Vector2.up * (0.18f * Mathf.Sin(s.Timer * 2.2f));
        t.position = new Vector3(p.x, p.y, t.position.z);
        if (e.Home is { } end && e.Way >= 1f) Appear(s, end);
    }

    /// A place to stand closer to the exit than the given one: where the game itself puts Hornet back after spikes there, or a
    /// ledge in sight, below a way up and above a way down.
    private static Vector2? Nearer(Slot s, Exit e, Vector2? than) {
        var b = e.Area; float feet = Feet(s);
        Vector2? best = null; float near = than is { } old ? Vector2.Distance(old, e.Stand) : float.MaxValue;
        void Try(float x, float y, float depth, bool seen) {
            var hit = Physics2D.Raycast(new Vector2(x, y), Vector2.down, depth, 1 << 8);
            if (hit.collider == null || hit.distance <= 0.05f) return;
            var at = new Vector2(x, hit.point.y + feet);
            float far = Vector2.Distance(at, e.Stand);
            if (far >= near || !Away(at, e) || !Floored(s, at)) return;
            // Ground under both feet and room to stand, or it is the side of a wall.
            if (seen && (!Floored(s, new Vector2(x - 0.5f, at.y)) || !Floored(s, new Vector2(x + 0.5f, at.y))
                || Physics2D.OverlapBox(at + Vector2.up * 0.2f, new Vector2(0.9f, 2f * feet - 0.6f), 0f, 1 << 8) != null
                || Physics2D.Linecast(e.Stand, at, 1 << 8).collider != null)) return;
            best = at; near = far;
        }
        if (e.Mark is { } mark) Try(mark.x, mark.y + 1f, 6f, false);
        float low = e.Side == GatePosition.top ? b.min.y - 60f : b.min.y, high = e.Side == GatePosition.top ? b.min.y : b.max.y + 26f;
        for (float x = b.min.x - 10f; x <= b.max.x + 10f; x += 1f)
            for (float y = low; y <= high; y += 2f) Try(x, y, 2.5f, true);
        return best;
    }

    /// Back from where they wait: they stay there if they stand on the ground, and otherwise go to where they stood last.
    private static void GoBack(Slot s) {
        var t = Trail(s); var e = s.Exit; if (e.Home != null) return; var at = s.HasSafe ? s.Safe : (Vector2) s.Hero.transform.position;
        int k = t.FindLastIndex(p => Away(p, e) && Floored(s, p));
        if (k < 0) k = t.FindLastIndex(p => Floored(s, p));
        // A swimmer stands nowhere on the way, so what is remembered may be from the other end of the room: they stay at this exit.
        if (e.Swims) at = e.Stand;
        else if (!e.Fight && !e.Floats && Floored(s, e.Stand)) at = e.Stand;
        // After a long climb or drop the last stood spot is far off, and there may be somewhere nearer the exit.
        else if (!e.Fight && Nearer(s, e, k >= 0 ? t[k] : null) is { } near) at = near;
        else if (k >= 0) at = t[k];
        else if (s.HasSafe && Floored(s, s.Safe)) { } // they have only just come in, or back
        // Where they waded is no place to be set down from the air, but it is still theirs: never the other end of the room.
        else if ((k = t.FindLastIndex(p => Away(p, e) && Grounded(s, p))) >= 0) at = t[k];
        else if (s.HasSafe && Grounded(s, s.Safe)) { }
        else if (!e.Fight && !e.Floats && Grounded(s, e.Stand)) at = e.Stand;
        else if (Coop.Slots.Find(o => o != s && o.HasSafe && Floored(o, o.Safe)) is { } mate) at = mate.Safe;
        else Coop.As(s, () => at = PlayerData.instance.hazardRespawnLocation);
        if (e.Side == GatePosition.top) {
            Vector2 here = s.Hero.transform.position;
            var below = Physics2D.Raycast(here, Vector2.down, 14f, 1 << 8);
            var floor = new Vector2(here.x, below.point.y + Feet(s));
            if (below.collider != null && below.distance > 0.05f && Dry(floor)) at = floor;
        }
        e.From = s.Hero.transform.position; e.Home = at; e.Way = 0f;
        Pose(s, e.Floats ? "Umbrella Float" : "Fall");
    }
    private static bool Away(Vector2 p, Exit e) => Mathf.Sqrt(e.Area.SqrDistance(new Vector3(p.x, p.y, e.Area.center.z))) > 3f;

    /// After somebody has left the game the rest may be complete at an exit: let the first go through again.
    public static void CheckExits() {
        var w = Coop.Slots.Find(s => s.State == Presence.Waiting && !s.Exit.Fight && s.Exit.Home == null);
        if (w != null && !Apart(w, w.Exit.Key)) GoBack(w);
    }

    [HarmonyPatch(typeof(TransitionPoint), "TryDoTransition")]
    private static class GatePatch {
        private static bool Prefix(TransitionPoint __instance, Collider2D heroCollider) {
            if (!Coop.Joined || __instance.isADoor || heroCollider.gameObject.layer != 9) return true;
            var s = Coop.Of(heroCollider.transform);
            if (s == null) return true;
            if (s.State != Presence.Active) return false;
            if (gm.GameState != GameState.PLAYING || string.IsNullOrEmpty(__instance.targetScene) || TransitionPoint.IsTransitionBlocked) return true;
            var side = __instance.GetGatePosition();
            var c = s.Hero.cState;
            bool right = s.Hero.transform.localScale.x < 0f != c.isBackSprinting;
            if (c.recoiling || c.isInCutsceneMovement || c.isBinding && Loadout.CrestOf(s) != "Spell" || s.Hero.BlockSceneTransition || side == GatePosition.right && !right || side == GatePosition.left && right) return true; // only bumped into it
            string key = __instance.targetScene + "/" + __instance.entryPoint;
            if (!Apart(s, key)) return true;
            Park(s, new Exit { Key = key, Area = __instance.collider.bounds, Side = side,
                Mark = __instance.respawnMarker != null ? (Vector2) __instance.respawnMarker.transform.position : null });
            return false;
        }
    }

    /// The one everybody watches, until the room ends.
    public static Slot Star { get; private set; }

    /// Doors are entered by pressing up. Stop before the screen goes dark.
    [HarmonyPatch(typeof(TransitionPoint), nameof(TransitionPoint.Interact))]
    private static class DoorPatch {
        private static bool Prefix(TransitionPoint __instance) {
            if (!Coop.Joined) return true;
            var s = Coop.Current;
            string key = __instance.targetScene + "/" + __instance.entryPoint;
            if (!Apart(s, key)) return true;
            Park(s, new Exit { Key = key, Area = new Bounds(s.Hero.transform.position, Vector3.zero), Side = GatePosition.door });
            return false;
        }
    }

    /// Everybody is down, and the game has begun to take them back to the bench. That takes a few seconds, and it gets the room there
    /// ready at once. If a scene took them somewhere else in the meantime, neither room would ever begin.
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.PlayerDead))]
    private static class OverPatch { private static void Prefix() => over = Time.time; }
    private static float over = -99f;

    /// Everybody changes rooms together. The game moves player 1; the others follow.
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.BeginSceneTransition))]
    private static class TransitionPatch {
        private static bool Prefix(GameManager __instance, GameManager.SceneLoadInfo info, out int __state) {
            __state = Coop.Cur;
            if (__instance.RespawningHero) over = -99f;
            else if (Coop.Joined && Time.time - over < 15f && Coop.Slots.Exists(s => s.Alive && s.Hero.cState.dead)) { Plugin.Log.LogInfo($"Everybody is down: not going to {info.SceneName}"); return false; }
            if (__instance.RespawningHero) Coop.Left.Clear();
            if (!Coop.Joined) return true;
            var by = Coop.Current; var lead = Coop.Slots[0];
            bool wiped = __instance.RespawningHero;
            // The others take the fallen along.
            foreach (var s in Coop.Slots) {
                bool body = !wiped && (s != by || s.Fallen && !__instance.IsGameplayScene()) && Helpable && (s.State == Presence.Dead || s.Fallen);
                s.Rest = body && s.State == Presence.Dead ? s.Timer : body ? s.Rest : 0f;
                s.Fallen = s.Brought = body; s.Back = body ? 0f : s.Back; s.Rest2 = 0f;
            }
            bool sunk = false;
            changes++;
            foreach (var s in Coop.Slots) if (Recall(s) && s == lead) sunk = !wiped;
            // Swimming, one only leaves to the side. Otherwise a scene takes everybody along while player 1 is in the water somewhere.
            if (!wiped && info.HeroLeaveDirection is not (GatePosition.left or GatePosition.right)) Dry(lead);
            if (by != lead || lead.State != Presence.Active || sunk) {
                if (wiped) { lead.State = Presence.Active; lead.Hero.rb2d.simulated = true; Box(lead.Hero, true); lead.Hero.cState.dead = true; } // only the dead are given new health
                else {
                    var right = by.Hero.cState.facingRight;
                    Dry(lead);
                    // Waiting right there, they walk out from where they stand: no jump to where the other one is.
                    bool beside = lead.State == Presence.Waiting && lead.Exit.There && !lead.Exit.Floats && lead.Hero.renderer.enabled
                        && Mathf.Abs(lead.Hero.transform.position.y - by.Hero.transform.position.y) < 0.5f && Mathf.Abs(lead.Hero.transform.position.x - by.Hero.transform.position.x) < 4f;
                    Appear(lead, beside ? lead.Hero.transform.position : by.Hero.transform.position);
                    lead.Hero.renderer.forceRenderingOff = lead.Fallen; // the game needs them to walk in, but nobody has to see that
                    if (by.Hero.enterWithoutInput) { lead.Hero.enterWithoutInput = true; by.Hero.enterWithoutInput = false; }
                    Coop.As(lead, () => { if (right) lead.Hero.FaceRight(); else lead.Hero.FaceLeft(); });
                }
            }
            if (!wiped && lead.Hero != null) lead.Hero.renderer.forceRenderingOff = lead.Fallen;
            foreach (var s in Coop.Slots) {
                if (s == lead) continue;
                if (wiped) Coop.As(s, () => { PlayerData.instance.health = 0; PlayerData.instance.silk = 0; s.Back = 1f; });
                bool there = s.Hero != null && s.Hero.renderer.enabled && lead.Hero != null && Vector2.Distance(s.Hero.transform.position, lead.Hero.transform.position) < 8f;
                Hide(s);
                if (wiped || s.Fallen || s.Health <= 0) continue;
                walkers.Add(s);
                if (there) s.Hero.renderer.enabled = true; // seen leaving
            }
            // The game takes the silk of whoever dies last. Player 1 may have been lying there with theirs.
            if (wiped) Coop.As(lead, () => { PlayerData.instance.silk = PlayerData.instance.silkParts = 0; });
            quiet.Clear();
            Coop.Use(0);
            return true;
        }
        /// Whoever leaves swimming expects to come out swimming, and would walk on for good, looking for the water.
        private static void Dry(Slot lead) {
            if (lead.Hero != null && lead.Hero.GetComponent<HeroWaterController>() is { IsInWater: true } water) Coop.As(lead, () => { water.ExitWaterRegionIfInside(); lead.Hero.exitedSwimming = false; });
        }
        private static void Finalizer(int __state) { if (Coop.Joined) Coop.Use(__state); }
    }

    // ---- death ---------------------------------------------------------------------------

    /// The last one is dying already, and everybody starts again. Twice at once would leave the game loading for good.
    public static bool Ending(Slot s) => Coop.Slots.Exists(o => o != s && o.State == Presence.Active && o.Hero != null && o.Hero.cState.dead);
    public static bool DiesAlone(Slot s) => Plugin.Death.Value != DeathRule.Restart && Coop.Slots.Exists(o => o != s && (Living(o) || Coming(o)) && o.Hero != null && !o.Hero.cState.dead);
    /// Well, and only not in the room yet.
    private static bool Coming(Slot s) => s.State == Presence.Following && !s.Fallen && s.Health > 0;

    public static IEnumerator DieAlone(Slot s) {
        var h = s.Hero;
        if (h.cState.dead || s.State == Presence.Dead) yield break;
        h.CancelRecoilHorizontal(); h.ResetSilkRegen(); h.StopTilemapTest();
        h.audioCtrl.StopSound(HeroSounds.FOOTSTEPS_WALK); h.audioCtrl.StopSound(HeroSounds.FOOTSTEPS_RUN);
        EventRegister.SendEvent(EventRegisterEvents.HeroDeath);
        if (h.vibrationCtrl) h.vibrationCtrl.PlayHeroDeath();
        h.takeHitDoubleEffectPrefab.Spawn(h.transform.position);
        LieDown(s);
        Plugin.Log.LogInfo("Player " + (s.Id + 1) + " died");
        // The room doesn't begin anew: what waits for that has to hear that it can go on.
        yield return new WaitForSeconds(0.65f);
        Reload(); Routing.Sated();
        // Cogs stand still until whoever they have caught is back.
        foreach (var c in UnityEngine.Object.FindObjectsByType<CogMultiHitter>(FindObjectsSortMode.None)) if (c.damagingHc == h && h != null) c.OnHeroHazardRespawn();
    }

    /// The game announces it when Hornet comes back from spikes and the like. Grinders, gates and flies wait for it.
    private static void Reload() {
        int was = Routing.Sender; Routing.Sender = -1;
        try { PlayMakerFSM.BroadcastEvent("HAZARD RELOAD"); EventRegister.SendEvent(EventRegisterEvents.HazardReload); } finally { Routing.Sender = was; }
    }

    /// Holding Up means helping then, and not sitting down.
    public static bool CanHelp(Slot o) => Helpable && o.Health >= HelpCosts && Coop.Slots.Exists(s => s.State == Presence.Dead && s.Hero != null && Beside(s, o));
    private static bool Helpable => Plugin.Death.Value is DeathRule.Revive or DeathRule.Respawn;

    /// The scene says where to come back to from now on, because the old place is going under, like in the fight against the Radiance.
    private static bool moved;
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.SetHazardRespawn))]
    private static class RefugePatch {
        private static void Postfix(Vector3 position, bool facingRight) {
            if (!Coop.Joined || !Coop.Playing || Routing.Sender >= 0) return;
            moved = true;
            Vector2 floor = Coop.Current.Hero.FindGroundPoint(position, true);
            foreach (var s in Coop.Slots) {
                if (s.Hero == null) continue;
                Coop.As(s, () => PlayerData.instance.SetHazardRespawn(position, facingRight));
                Trail(s).Clear(); s.Safe = floor; s.HasSafe = true;
                if (s.State == Presence.Dead) s.Hero.transform.position = new Vector3(floor.x, floor.y, s.Hero.transform.position.z);
            }
        }
    }
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeDamage))]
    private static class HazardPatch {
        private static void Prefix(HeroController __instance, HazardType hazardType) { var s = Coop.Of(__instance.transform); if (s != null) s.Sunk = hazardType != HazardType.NON_HAZARD && hazardType != HazardType.ENEMY && hazardType != HazardType.EXPLOSION; }
    }

    private static void LieDown(Slot s) {
        var h = s.Hero; Vector2 at = h.transform.position;
        if (moved && s.Sunk && s.State == Presence.Active) { s.Safe = h.FindGroundPoint(s.Hazard, true); s.HasSafe = true; at = s.Safe; }
        // Where the others can get to: not in the spikes, and not in the air.
        if (s.HasSafe && (!h.cState.onGround || h.cState.hazardDeath || Vector2.Distance(at, s.Safe) > 3f)) {
            // Who jumps into a fight and never gets to stand there would lie outside the gates, where nobody can help them.
            var inside = Fenced(at, at.y) && !Fenced(s.Safe, at.y) ? Coop.Slots.Find(o => o != s && o.Alive && (o.HasSafe && Fenced(o.Safe, at.y) || o.Hero.cState.onGround && Fenced(o, at.y))) : null;
            if (inside != null) s.Safe = inside.HasSafe && Fenced(inside.Safe, at.y) ? inside.Safe : inside.Hero.transform.position;
            at = s.Safe;
        }
        if ((!Floor(at) || s.Sunk && s.Sinks > 0 && Time.time - s.SankAt < 5f) && Firm(s) is { } mate) { at = mate.Safe; s.Safe = at; }
        Freeze(s);
        h.transform.position = new Vector3(at.x, at.y, h.transform.position.z);
        s.State = Presence.Dead; s.Under = null;
        s.Timer = Plugin.RespawnDelay.Value;
        s.Help = 0f; s.Helper = null;
        s.Back = Plugin.Death.Value == DeathRule.Revive ? 0f : 0.5f;
        h.renderer.enabled = Helpable; h.renderer.forceRenderingOff = false;
        if (Helpable) Coop.As(s, () => { PlayerData.instance.health = 0; h.animCtrl.StopControl(); h.animCtrl.animator.Play(h.animCtrl.GetClip("Prostrate")); });
    }

    /// A boat or a raft goes up and down, and whoever lies on it goes along.
    private static void Ride(Slot s) {
        var t = s.Hero.transform; var at = (Vector2) t.position;
        // Somebody may have laid them elsewhere in the meantime.
        if (s.Under != null && at == s.Lay) { t.position += s.Under.position - s.UnderAt; }
        else s.Under = Physics2D.Raycast(at, Vector2.down, Feet(s) + 1f, 1 << 8).transform;
        if (s.Under != null) s.UnderAt = s.Under.position;
        s.Lay = t.position;
    }

    public const int HelpCosts = 2; // masks somebody needs to have
    public static bool Beside(Slot down, Slot o) => o != down && o.Alive && Vector2.Distance(o.Hero.transform.position, down.Hero.transform.position) < 2.2f;

    /// Hold Up next to somebody who is down: the two share what the helper has left.
    private static bool Up(Slot s) => (s.Index == Coop.Cur ? gm.inputHandler.inputActions : s.Actions)?.Up.IsPressed == true;
    private static void Help(Slot s) {
        Slot by = null;
        if (Helpable && Coop.Playing)
            foreach (var o in Coop.Slots) {
                if (!Beside(s, o) || o.Health < HelpCosts || o.Hero.controlReqlinquished || !o.Hero.cState.onGround || !o.Hero.acceptingInput) continue;
                if (Up(o)) { by = o; break; }
            }
        s.Helper = by;
        if (by != null) by.Helping = true;
        s.Help = Mathf.Max(0f, s.Help + Time.deltaTime * (by != null ? 1f / 1.2f : -2f));
        if (s.Help < 1f) return;
        int all = by.Health, share = all / 2;
        Coop.As(by, () => {
            int was = Routing.Sender; Routing.Sender = by.Index;
            try { PlayerData.instance.prevHealth = all; PlayerData.instance.health = all - share; by.Hero.proxyFSM.SendEvent("HeroCtrl-HeroDamaged"); } finally { Routing.Sender = was; }
        });
        s.Help = 0f; s.Helper = null;
        Vector2 at = s.Hero.transform.position;
        Appear(s, at);
        Coop.As(s, () => {
            PlayerData.instance.health = share; healed.Add(s);
            s.Hero.invulnerableFreezeDuration = 0f; s.Hero.invulnerableDuration = 1.5f;
            s.Hero.hazardInvulnRoutine = s.Hero.StartCoroutine(s.Hero.Invulnerable());
        });
        Plugin.Log.LogInfo($"Player {by.Id + 1} revived player {s.Id + 1}: {all} masks became {all - share} and {share}");
    }

    /// Spikes and acid: back to safe ground, while the others play on.
    private static bool Between(List<GameObject> walls, Slot a, Slot b) => walls != null && System.Array.Exists(Physics2D.LinecastAll(a.Hero.transform.position, b.Hero.transform.position, 1 << 8), h => walls.Exists(w => h.collider.transform.IsChildOf(w.transform)));

    /// Rising lava and the like stop when somebody falls in, until they are back.
    public static void Surface(Slot s) {
        if (!s.InHazard) return;
        s.InHazard = false;
        int was = Routing.Sender; Routing.Sender = -1;
        try { EventRegister.SendEvent(EventRegisterEvents.HazardRespawnReset); } finally { Routing.Sender = was; }
    }
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.HazardRespawnReset))]
    private static class SurfacePatch { private static void Postfix(HeroController __instance) { if (Coop.Of(__instance) is { } s) s.InHazard = false; } }

    /// The room changes while somebody is on their way back from spikes: they come along, instead of being put back somewhere in the new room.
    private static bool Recall(Slot s) {
        var h = s.Hero;
        if (h == null || !(s.InHazard || h.cState.hazardDeath || h.cState.hazardRespawning || h.doingHazardRespawn)) return false;
        if (coming.TryGetValue(s, out var way) && way != null) h.StopCoroutine(way);
        coming.Remove(s); quiet.Remove(s);
        Surface(s);
        h.doingHazardRespawn = h.cState.hazardRespawning = h.cState.hazardDeath = false;
        return true;
    }
    private static int changes; // of the room

    public static IEnumerator HazardAlone(Slot s) {
        int here = changes;
        if (!s.Hero.cState.hazardDeath) yield break; // the room has changed since
        s.InHazard = true;
        yield return new WaitForSeconds(0.35f);
        if (here != changes) yield break;
        { int was = Routing.Sender; Routing.Sender = -1; try { EventRegister.SendEvent(EventRegisterEvents.HazardFade); } finally { Routing.Sender = was; } }
        yield return new WaitForSeconds(0.35f);
        if (here != changes) yield break;
        Reload();
        if (s.State != Presence.Active) { Surface(s); yield break; }
        // The old place may be gone, or no longer safe: then back to somebody who stands well.
        s.Sinks = Time.time - s.SankAt < 5f ? s.Sinks + 1 : 0; s.SankAt = Time.time;
        if ((s.Sinks > 0 || !Floor(s.Hazard)) && Firm(s) is { } mate) {
            PlayerData.instance.hazardRespawnLocation = mate.Safe; s.Safe = mate.Safe; s.HasSafe = true; s.Sinks = 0;
            Plugin.Log.LogInfo($"Player {s.Id + 1} comes back next to player {mate.Id + 1}");
        }
        // Into the spikes again while still coming back from them: the game takes the first way back for this one, and nobody
        // would come back from the second time.
        var h = s.Hero;
        if (h.doingHazardRespawn && h.cState.hazardDeath) {
            if (coming.TryGetValue(s, out var old) && old != null) h.StopCoroutine(old);
            h.doingHazardRespawn = h.cState.hazardRespawning = false;
        }
        quiet.Add(s); coming[s] = h.StartCoroutine(h.HazardRespawn());
    }
    private static readonly Dictionary<Slot, Coroutine> coming = new();
    private static bool Floor(Vector2 p) => Physics2D.Raycast(p, Vector2.down, 8f, 1 << 8);
    private static Slot Firm(Slot s) => Coop.Slots.Find(o => o != s && o.Alive && o.HasSafe && !o.Hero.cState.hazardDeath && !o.Hero.cState.hazardRespawning && Floor(o.Safe));

    /// Where a body from the last room is put down: on the floor next to somebody who stands there.
    private static void PutDown(Slot s, Slot by) {
        float rest = s.Rest;
        if (s.State != Presence.Active) Appear(s, by.Safe);
        healed.Remove(s);
        s.Hero.transform.position = new Vector3(by.Safe.x, by.Safe.y, 0.004f); s.Safe = by.Safe; s.HasSafe = true;
        LieDown(s);
        s.Fallen = false; s.Rest = s.Rest2 = 0f;
        if (rest > 0f) s.Timer = rest;
    }

    /// Rooms where there is something to see or to fight from the start.
    private static bool Special => gm.IsMemoryScene();

    /// Memories begin with full health, and afterwards everything is as it was before. The game sees to player 1.
    [HarmonyPatch(typeof(GameManager), "EnteredNewMapZone")]
    private static class MemoryPatch {
        private static void Prefix(out (bool Stored, bool Full) __state) { var d = PlayerData.instance; __state = (d.HasStoredMemoryState, d.PreMemoryState.DoFullHeal); }
        private static void Postfix((bool Stored, bool Full) __state) {
            bool now = PlayerData.instance.HasStoredMemoryState;
            if (now == __state.Stored) return;
            foreach (var s in Coop.Slots) {
                if (!Coop.Joined || s.Hero == null) continue;
                var before = s.Memory;
                s.Memory = now ? (s.Fallen ? 0 : s.Health, s.Vitals.Silk) : null;
                if (now) s.Back = 1f;
                else if (before is { Health: > 0 } && s.Fallen) { s.Fallen = s.Brought = false; s.Rest = 0f; s.Hero.renderer.forceRenderingOff = false; } // what happened in there didn't happen
                if (s.Index == 0) continue;
                Coop.As(s, () => {
                    var d = PlayerData.instance;
                    if (now) { if (!s.Fallen) { d.health = d.CurrentMaxHealth; healed.Add(s); } }
                    else if (before is { } b) { d.health = __state.Full ? d.CurrentMaxHealth : Mathf.Clamp(b.Health, 1, d.CurrentMaxHealth); d.silk = Mathf.Min(b.Silk, d.CurrentSilkMax); s.Back = 1f; healed.Add(s); }
                });
            }
        }
    }

    /// Something starts that nobody should miss: those who were brought here get up, with one mask.
    public static void Wake() {
        foreach (var s in Coop.Slots) {
            if (!s.Brought || s.Hero == null) continue;
            s.Brought = s.Fallen = false; s.Rest = s.Rest2 = 0f; s.Hero.renderer.forceRenderingOff = false;
            if (s.State == Presence.Dead) Return(s, 0f); else if (s.State == Presence.Active) healed.Add(s);
        }
    }

    private static void Return(Slot s, float health) {
        var near = Coop.Slots.Find(o => o != s && o.Alive) ?? Coop.Slots.Find(o => o != s && Living(o));
        if (near == null) return;
        var at = Beside(near.HasSafe ? near.Safe : (Vector2) near.Hero.transform.position, near.Hero.cState.facingRight, 1);
        Appear(s, at);
        Coop.As(s, () => {
            Revive(health); s.Back = 1f;
            PlayerData.instance.hazardRespawnLocation = at;
            quiet.Add(s);
            coming[s] = s.Hero.StartCoroutine(s.Hero.HazardRespawn());
        });
        Views.StartAt(s, near);
        Plugin.Log.LogInfo("Player " + (s.Id + 1) + " is back");
    }

    /// Resting heals everybody and brings back the dead.
    public static void Rested() {
        var by = Coop.Current;
        foreach (var s in Coop.Slots) {
            if (s == by || s.Hero == null) continue;
            if (s.State == Presence.Dead) Return(s, 1f);
            else if (Living(s)) Coop.As(s, () => { int was = Routing.Sender; Routing.Sender = s.Index; try { s.Hero.MaxHealth(); } finally { Routing.Sender = was; } });
        }
    }

    // ---- fights behind locked doors ----------------------------------------------------------

    private static float gathered = -99f;
    private static bool Arrived(Slot o, Bounds area) => o.State == Presence.Waiting && o.Exit.Fight && o.Exit.Home == null || o.State == Presence.Active && (Within(area, o) || Fenced(o, area.center.y));
    private static bool Within(Bounds b, Slot s) { var p = s.Hero.transform.position; return p.x >= b.min.x && p.x <= b.max.x && p.y >= b.min.y && p.y <= b.max.y; }

    /// Between the doors that are going to close.
    private static bool Fenced(Slot s, float level) => Fenced((Vector2) s.Hero.transform.position, level);
    private static bool Fenced(Vector2 at, float level) {
        if (doors == null) { doors = new List<Vector2>(); foreach (var p in PlayMakerFSM.FsmList) if (p != null && p.gameObject.name.StartsWith("Battle Gate")) doors.Add(p.transform.position); }
        float l = float.MaxValue, r = float.MinValue, x = at.x;
        foreach (var d in doors) if (Mathf.Abs(d.y - level) < 14f) { l = Mathf.Min(l, d.x); r = Mathf.Max(r, d.x); }
        return r - l > 8f && x > l + 1f && x < r - 1f && Mathf.Abs(at.y - level) < 14f;
    }
    private static List<Vector2> doors;

    /// The one who started a fight: between the doors, or nearest to the strongest enemy.
    private static Slot Fighter() {
        foreach (var s in Coop.Slots) if (s.Alive && Fenced(s, s.Hero.transform.position.y)) return s;
        HealthManager boss = null;
        foreach (var e in Object.FindObjectsByType<HealthManager>(FindObjectsSortMode.None)) if (e.hp >= 80 && !e.isDead && (boss == null || e.hp > boss.hp)) boss = e;
        Slot near = null;
        if (boss != null) foreach (var s in Coop.Slots) if (s.Alive && (near == null || Vector2.Distance(s.Hero.transform.position, boss.transform.position) < Vector2.Distance(near.Hero.transform.position, boss.transform.position))) near = s;
        return near ?? Coop.Current;
    }

    /// Somebody has walked into a place where a fight starts. False: not yet, somebody is missing.
    public static bool EnterArena(Slot s, GameObject arena, bool body, GameObject machine = null) {
        if (Plugin.Arenas.Value != ArenaRule.WaitForEverybody || gm.GameState != GameState.PLAYING) return true;
        if (s.State != Presence.Active) return false;
        if (machine == null) machine = arena;
        if (let.TryGetValue(machine, out var since) && (Time.time < since + 10f || gates >= since)) return true;
        var c = arena.GetComponent<Collider2D>();
        var area = c != null ? c.bounds : new Bounds(s.Hero.transform.position, Vector3.one);
        if (Coop.Slots.Exists(o => o != s && Living(o) && !Arrived(o, area))) {
            if (body) Park(s, new Exit { Key = "fight", Fight = true, Arena = machine, Area = area, Side = GatePosition.door });
            return false;
        }
        Gather(machine, area, s);
        return true;
    }

    // Some look twice, like the chapel whose hatch has to shut first, or the Father of the Flame, who shuts the gates and
    // begins further in: whoever has been let in isn't asked again.
    private static readonly Dictionary<GameObject, float> let = new();
    private static Bounds ring; // where the last fight begins

    /// Everybody is there. Who came up through a hatch may have waited below it, and has to be let in as well.
    private static void Gather(GameObject arena, Bounds area, Slot by) {
        gathered = Time.time; ring = area;
        if (arena != null) let[arena] = Time.time;
        foreach (var o in Coop.Slots) {
            if (o.State != Presence.Waiting) continue;
            bool inside = Within(area, o);
            Appear(o, inside ? o.Hero.transform.position : by.Hero.transform.position);
            if (!inside) { o.Hero.rb2d.linearVelocity = by.Hero.rb2d.linearVelocity; Views.StartAt(o, by); } // or they fall back through it
        }
    }
    /// Left outside, on the other side of a floor or a wall, when a fight begins that everybody had come to.
    private static bool ShutOut(Slot s, Slot by) => s.State == Presence.Active && Time.time - gathered < 12f && Within(ring, by) && !Within(ring, s)
        && Physics2D.Linecast(by.Hero.transform.position, s.Hero.transform.position, 1 << 8).collider != null;

    private static Rect extent;
    private static int roomOf;

    /// Out of the world. Some rooms go on past their size, like the open sea, which is several times as wide: there the
    /// ways out and the water say how far.
    private static bool Beyond(Vector2 p) {
        if (p.x >= -3f && p.y >= -3f && p.x <= gm.sceneWidth + 3f && p.y <= gm.sceneHeight + 3f) return false;
        var scene = gm.gameObject.scene.handle;
        if (gm.tilemap != null) scene = gm.tilemap.gameObject.scene.handle;
        if (scene != roomOf) {
            roomOf = scene;
            extent = Rect.MinMaxRect(0f, 0f, gm.sceneWidth, gm.sceneHeight);
            foreach (var t in TransitionPoint.TransitionPoints) if (t != null && t.GetComponent<Collider2D>() is { } c) Take(c.bounds);
            foreach (var w in Object.FindObjectsByType<SurfaceWaterRegion>(FindObjectsSortMode.None)) Take(w.Bounds);
        }
        return p.x < extent.xMin - 3f || p.y < extent.yMin - 3f || p.x > extent.xMax + 3f || p.y > extent.yMax + 3f;
        static void Take(Bounds b) {
            if (b.size == Vector3.zero) return;
            extent = Rect.MinMaxRect(Mathf.Min(extent.xMin, b.min.x), Mathf.Min(extent.yMin, b.min.y), Mathf.Max(extent.xMax, b.max.x), Mathf.Max(extent.yMax, b.max.y));
        }
    }

    /// The one who was missing may have died or left: let somebody walk in again.
    private static void WatchArena() {
        var w = Coop.Slots.Find(o => o.State == Presence.Waiting && o.Exit.Fight);
        if (w != null && w.Timer > 0.3f && !Coop.Slots.Exists(o => o != w && Living(o) && !Arrived(o, w.Exit.Area))) {
            if (Coop.Slots.Find(o => o != w && o.State == Presence.Active) is { } by) Gather(w.Exit.Arena, w.Exit.Area, by);
            else Appear(w, w.Hero.transform.position);
        }
    }

    /// Gates shut for a fight: nobody stays outside.
    public static void GatesClose(Slot climber = null, List<GameObject> walls = null) {
        if (Time.time - gates < 2f) return;
        gates = Time.time;
        var by = climber ?? Fighter();
        if (climber == null && Time.time - gathered < 12f && !Within(ring, by) && Coop.Slots.Find(s => s.Alive && Within(ring, s)) is { } first) by = first;
        if (!by.Alive) return;
        Wake();
        float level = by.Hero.transform.position.y;
        bool walled = climber == null && Fenced(by, level); // the floors of a tower that shut below them
        foreach (var s in Coop.Slots) {
            if (climber == null && s != by && s.Hero != null && ShutOut(s, by)) { Appear(s, by.Hero.transform.position); Views.StartAt(s, by); continue; }
            if (s == by || s.Hero == null || climber == null && Fenced(s, level) || climber != null && s.Hero.transform.position.y > level - 1.5f || climber == null && !walled && Vector2.Distance(s.Hero.transform.position, by.Hero.transform.position) < 10f && s.State != Presence.Waiting && !Between(walls, s, by)) continue;
            Vector2 to = by.HasSafe && Vector2.Distance(by.Safe, by.Hero.transform.position) < 8f && (!walled || Fenced(by, level)) ? by.Safe : by.Hero.transform.position;
            if (s.State == Presence.Dead) { if (Helpable) { s.Hero.transform.position = new Vector3(to.x, to.y, s.Hero.transform.position.z); s.Safe = to; } }
            else if (Living(s) && Time.time - gathered > 10f) { Appear(s, to); Views.StartAt(s, by); }
        }
    }

    // ---- tougher enemies -----------------------------------------------------------------------

    private class Toll { public float Rest; public bool Strong; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<HealthManager, Toll> tolls = new();

    /// Enemies keep their health, which many bosses look at to change their ways. Hits take less of it instead.
    private static int Soften(HealthManager enemy, int damage) {
        if (!Coop.Joined || Plugin.Enemies.Value == Toughness.Off || damage <= 0 || damage >= 1000) return damage;
        if (!tolls.TryGetValue(enemy, out var t)) tolls.Add(enemy, t = new Toll { Strong = enemy.hp >= 80 });
        float more = Plugin.Enemies.Value switch { Toughness.Light => 0.25f, Toughness.Hard => 1f, _ => 0.5f };
        t.Rest += damage / (1f + more * (t.Strong ? 1f : 0.5f) * (Coop.Slots.Count - 1));
        int now = Mathf.FloorToInt(t.Rest + 0.001f);
        t.Rest -= now;
        return now;
    }

    private static int Less(int health, int damage, HealthManager enemy) => health - Soften(enemy, damage);

    [HarmonyPatch]
    private static class HitPatch {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new System.Reflection.MethodBase[] { AccessTools.Method(typeof(HealthManager), "TakeDamage"),
            AccessTools.Method(typeof(HealthManager), "ApplyExtraDamage", new[] { typeof(int) }), AccessTools.Method(typeof(HealthManager), "ApplyExtraDamage", new[] { typeof(HitInstance) }) };
        // hp = Max(hp - damage, -1000)
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code, System.Reflection.MethodBase original) {
            var all = new List<CodeInstruction>(code); int n = 0;
            for (int i = 0; i + 1 < all.Count; i++) {
                if (all[i].opcode != System.Reflection.Emit.OpCodes.Sub || !all[i + 1].LoadsConstant(-1000)) continue;
                all[i] = new CodeInstruction(System.Reflection.Emit.OpCodes.Call, AccessTools.Method(typeof(Rules), nameof(Less))) { labels = all[i].labels };
                all.Insert(i, new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0)); i++; n++;
            }
            if (n != (original.Name == "TakeDamage" ? 2 : 1)) Plugin.Log.LogError("Tougher enemies: the game has changed (" + original + ", " + n + ")");
            return all;
        }
    }

    // ---- teleporting, from the pause menu ---------------------------------------------------

    private static (Slot Who, Slot To)? jump; // until the game goes on

    /// For somebody who is stuck or left behind. It doesn't bring anybody back to life.
    public static bool CanTeleport(Slot who, Slot to) => who != to && who.Hero != null && Living(who) && (to.Alive || Body(who, to));
    /// Nobody else is up: then to somebody who is down, who may lie where there is no way to.
    private static bool Body(Slot who, Slot to) => to.State == Presence.Dead && to.Hero != null && !Coop.Slots.Exists(o => o != who && o.Alive);

    public static void Teleport(Slot who, Slot to) => jump = (who, to);

    private static void Jump() {
        if (jump is not { } j || !Coop.Playing) return;
        jump = null;
        if (!Coop.Slots.Contains(j.Who) || !Coop.Slots.Contains(j.To) || !CanTeleport(j.Who, j.To)) return;
        var h = j.To.Hero;
        // In the air they may be above spikes: then to where they stood last.
        Vector2 at = j.To.Alive && !h.cState.onGround && j.To.HasSafe ? j.To.Safe : (Vector2) h.transform.position;
        Appear(j.Who, at);
        Views.StartAt(j.Who, j.To);
        Plugin.Log.LogInfo($"Player {j.Who.Id + 1} teleported to player {j.To.Id + 1}");
    }

    // ---- every frame -----------------------------------------------------------------------

    private static bool Settled(Slot lead) {
        var h = lead.Hero;
        // Sprinting takes control away like a scene does. Who runs on into a room isn't to drag the others along for as long as they like.
        return Coop.Playing && !Ill && lead.State == Presence.Active && h != null && h.isHeroInPosition && !h.cState.transitioning && !h.cState.dead && !h.cState.hazardDeath && !h.cState.hazardRespawning
            && h.renderer.enabled && (!h.controlReqlinquished && h.acceptingInput || PlayerData.instance.atBench || h.cState.swimming || (h.cState.isSprinting || h.cState.isBackSprinting) && h.cState.onGround);
    }

    /// Also when a partner has just left, and somebody got up because of that.
    public static void Heal() {
        if (healed.Count == 0 || Coop.Slots[0].Hero == null || !Coop.Playing) return;
        foreach (var s in healed) if (s.Hero != null && Coop.Slots.Contains(s)) Coop.As(s, () => { int was = Routing.Sender; Routing.Sender = s.Index; try { EventRegister.SendEvent(EventRegisterEvents.HeroHealed); } finally { Routing.Sender = was; } });
        foreach (var s in healed) if (s.Hero != null && Coop.Slots.Contains(s) && s.Health == 1) LastMask(s);
        healed.Clear();
    }

    public static void Tick() {
        var lead = Coop.Slots[0];
        if (room != gm.sceneName) { room = gm.sceneName; sickness = null; look = 0f; trails.Clear(); doors = null; moved = false; Star = null; gathered = -99f; let.Clear(); SafetyNet.NewRoom(); foreach (var s in Coop.Slots) s.HasSafe = false; }
        Jump();
        WatchArena();
        // Whoever they were waiting for went down or left the game.
        if (Coop.Playing && !Coop.Slots.Exists(s => s.State is Presence.Active or Presence.Following)) CheckExits();
        Unwell(lead);
        // Holding Up to help doesn't look up as well, nor does it right after that.
        foreach (var s in Coop.Slots) if (s.Helping && s.Hero != null) {
            if (!Up(s)) { s.Helping = false; continue; }
            s.Hero.lookDelayTimer = 0f; s.Hero.cState.lookingUp = s.Hero.cState.lookingUpAnim = false;
        }
        if (Coop.Playing) Routing.Unroar();
        Routing.Unturn();
        bool grab = Time.time >= sample;
        if (grab) { sample = Time.time + 0.2f; if (Random.value < 0.05f) Routing.Clean(); }
        for (int i = 0; i < Coop.Slots.Count; i++) {
            var s = Coop.Slots[i];
            if (s.Hero == null) continue;
            var h = s.Hero;
            switch (s.State) {
                case Presence.Active:
                    if (s.Fallen && Coop.Playing) {
                        // Player 1 was down: the game has walked them in, and now somebody else stands here.
                        var by = Coop.Slots.Find(o => o != s && o.Alive && !o.Fallen && o.HasSafe);
                        s.Rest2 += Time.deltaTime;
                        if (Special || s.Rest2 > 8f || !Coop.Slots.Exists(o => o != s && !o.Fallen && o.State != Presence.Dead)) Wake();
                        else if (by != null && Settled(s)) { PutDown(s, by); break; }
                    }
                    if (Coop.Playing) Routing.Loosen(s);
                    SafetyNet.Tick(s);
                    s.Stuck = Coop.Playing && Routing.Abandoned(s) ? s.Stuck + Time.deltaTime : 0f;
                    if (s.Stuck > 3f) {
                        s.Stuck = 0f;
                        Plugin.Log.LogWarning($"Player {s.Id + 1} was held by something that is gone. Letting go");
                        Coop.As(s, () => { h.renderer.enabled = true; h.AffectedByGravity(true); h.RegainControl(); h.StartAnimationControl(); PlayerData.instance.disablePause = false; });
                    }
                    // Nobody is left behind outside the room, however they got there.
                    var p = (Vector2) h.transform.position;
                    // The same when a scene carries somebody off to another part of the room, like the trap in the Beast's Den.
                    if (Coop.Playing && !s.Carried && !h.renderer.enabled && Vector2.Distance(p, s.Was) > 20f && Routing.Pinned(s)) { s.Carried = true; Plugin.Log.LogInfo($"Player {s.Id + 1} was carried off to {p}"); }
                    s.Was = p;
                    if (s.Carried && Coop.Playing && !h.controlReqlinquished) {
                        s.Carried = false;
                        int n = 1;
                        foreach (var o in Coop.Slots) if (o != s && o.Hero != null && Vector2.Distance(o.Hero.transform.position, p) > 15f) {
                            var to = Beside(p, h.cState.facingRight, n++);
                            if (o.State == Presence.Dead) o.Hero.transform.position = new Vector3(to.x, to.y, 0.004f); else Appear(o, to);
                            Views.StartAt(o, s);
                        }
                    }
                    bool outside = Coop.Playing && !h.cState.transitioning && !h.cState.dead && !h.cState.hazardDeath && gm.sceneWidth > 1f && Beyond(p);
                    s.Outside = outside ? s.Outside + Time.deltaTime : 0f;
                    if (s.Outside > 0.7f) {
                        s.Outside = 0f;
                        var mate = Coop.Slots.Find(o => o != s && o.Alive && o.Outside <= 0f && o.HasSafe);
                        Vector2 to = mate != null ? Beside(mate.Safe, mate.Hero.cState.facingRight, 1) : s.HasSafe ? s.Safe : (Vector2) s.Hazard;
                        Plugin.Log.LogInfo($"Player {s.Id + 1} was outside the room at {p}, back to {to}");
                        Appear(s, to); Views.StartAt(s, mate ?? s);
                        break;
                    }
                    if (quiet.Contains(s) && !h.cState.hazardRespawning && !h.cState.hazardDeath && !h.doingHazardRespawn) quiet.Remove(s);
                    if (grab && s.Outside <= 0f && Coop.Playing && h.cState.onGround && h.acceptingInput && h.CheckTouchingGround() && h.transform.parent == null && !h.cState.hazardDeath && !h.cState.recoiling) {
                        s.Safe = h.transform.position; s.HasSafe = true;
                        var t = Trail(s);
                        if (t.Count == 0 || Vector2.Distance(t[t.Count - 1], s.Safe) > 0.5f) t.Add(s.Safe);
                        if (t.Count > 60) t.RemoveAt(0);
                    }
                    break;
                case Presence.Waiting:
                    s.Timer += Time.deltaTime;
                    Settle(s);
                    var a = s.Index == 0 ? gm.inputHandler.inputActions : s.Actions;
                    if (s.Timer > 0.5f && gm.GameState == GameState.PLAYING && a.Jump.WasPressed) GoBack(s);
                    break;
                case Presence.Dead:
                    Ride(s);
                    if (!DiesAlone(s)) break; // the last one is dying, and everybody starts again
                    Help(s);
                    if (s.State != Presence.Dead || s.Help > 0f || !Coop.Playing || Plugin.Death.Value != DeathRule.Respawn) break;
                    s.Timer -= Time.deltaTime;
                    if (s.Timer <= 0f) Return(s, 0.5f);
                    break;
                case Presence.Following:
                    if (i == 0) break;
                    WalkIn(s, lead);
                    if (lead.State == Presence.Active && !Settled(lead)) { s.Timer = 0f; break; }
                    s.Timer += Time.deltaTime;
                    if (s.Timer < 0.15f || !Coop.Playing) break;
                    var with = lead.State == Presence.Active ? lead : Coop.Slots.Find(o => o.Alive);
                    if (with == null && lead.State == Presence.Dead && !s.Fallen) with = lead; // they went down before anybody else was in
                    if (with == null) break;
                    if (s.Brought && Special) s.Fallen = s.Brought = false;
                    if (s.Fallen && s.Brought) {
                        with = Coop.Slots.Find(o => o.Alive && !o.Fallen && o.HasSafe);
                        if (with != null) { PutDown(s, with); Views.StartAt(s, with); }
                        break;
                    }
                    Coop.As(s, () => { if (with.Hero.cState.facingRight) h.FaceRight(); else h.FaceLeft(); }); // looking back they would walk out again if this is in the doorway
                    Appear(s, Beside(with.Hero.transform.position, with.Hero.cState.facingRight, i));
                    Views.StartAt(s, with);
                    if (s.Fallen) { s.Fallen = false; if (DiesAlone(s)) LieDown(s); }
                    break;
            }
        }
        foreach (var s in Coop.Slots) if (s.Talker != null && (s.Hero == null || !s.Hero.controlReqlinquished)) s.Talker = null;
    }

    /// Stand next to the others instead of inside them, if there is plain floor there.
    private static Vector2 Beside(Vector2 at, bool right, int place) {
        if (!Physics2D.Raycast(at, Vector2.down, 1.8f, 1 << 8)) return at;
        foreach (float gap in new[] { 1.1f, 0.6f })
            foreach (float side in new[] { right ? -1f : 1f, right ? 1f : -1f }) {
                float x = side * gap * place;
                if (Physics2D.Raycast(at, Vector2.right * side, Mathf.Abs(x) + 0.5f, 1 << 8)) continue;
                var to = at + Vector2.right * x;
                if (!Physics2D.Raycast(to, Vector2.down, 1.8f, 1 << 8) || ByExit(to)) continue;
                return to;
            }
        return at;
    }

    /// So close to a way out that a Hornet put here would walk straight into it.
    private static bool ByExit(Vector2 p) {
        foreach (var t in TransitionPoint.TransitionPoints) {
            if (t == null || t.isADoor || t.collider == null || !t.collider.enabled) continue;
            var b = t.collider.bounds;
            if (b.size.x > 0f && b.SqrDistance(new Vector3(p.x, p.y, b.center.z)) < 1f) return true;
        }
        return false;
    }

    // ---- player 1's privileges ---------------------------------------------------------------

    /// Somebody else's Hornet getting up doesn't mean that the room has begun.
    /// Nor does player 1 coming back from spikes, unless the room changed in the meantime: then this is their way in, and without it
    /// the game would go on waiting for them, with everybody else outside and no way out.
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.FinishedEnteringScene))]
    private static class EnteredPatch { private static bool Prefix() => !Coop.Joined || Coop.Cur == 0 && (gm.GameState == GameState.ENTERING_LEVEL || !quiet.Contains(Coop.Slots[0])); }

    /// The game tells only its one Hornet that a room has begun.
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.SceneInit))]
    private static class RoomPatch {
        private static bool busy;
        private static void Postfix(HeroController __instance) {
            if (!Coop.Joined || busy || Coop.Cur != 0 || Coop.Slots[0].Hero != __instance) return;
            busy = true;
            try { foreach (var s in Coop.Slots) if (s.Index > 0 && s.Hero != null) Coop.As(s, s.Hero.SceneInit); } finally { busy = false; }
        }
    }

    [HarmonyPatch]
    private static class SavePatch {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() {
            yield return AccessTools.Method(typeof(GameManager), "SaveGame", new[] { typeof(int), typeof(System.Action<bool>), typeof(bool), typeof(AutoSaveName) });
            yield return AccessTools.Method(typeof(GameManager), nameof(GameManager.CreateSaveGameData)); // restore points
            yield return AccessTools.Method(typeof(GameManager), nameof(GameManager.GetSaveGameData));
            yield return AccessTools.Method(typeof(GameManager), nameof(GameManager.FixUpSaveState));
        }
        private static void Prefix(out int __state) { __state = Coop.Cur; if (Coop.Joined) Coop.Use(0); }
        private static void Finalizer(int __state) { if (Coop.Joined) Coop.Use(__state); }
    }

    /// Tools are shared, so what they change is worked out for everybody.
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.CharmUpdate))]
    private static class CharmPatch {
        private static bool busy;
        private static void Postfix(HeroController __instance) {
            if (!Coop.Joined || busy || !PlayerData.instance.atBench || Coop.Of(__instance) is not { } by) return;
            busy = true;
            try { foreach (var s in Coop.Slots) if (s != by && Living(s)) Coop.As(s, () => s.Hero.CharmUpdate()); } finally { busy = false; }
        }
    }

    /// A down attack notes whose it is when it is made, and takes player 1 for that even when it is not theirs. Their
    /// bouncing off something would then hold player 1 up in the air.
    [HarmonyPatch(typeof(HeroDownAttack), "Awake")]
    private static class DownPatch {
        private static void Postfix(HeroDownAttack __instance, ref HeroController ___hc) {
            if (__instance.GetComponentInParent<HeroController>(true) is { } own) ___hc = own;
        }
    }

    private static bool mapOut;
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.TryOpenQuickMap))]
    private static class MapOutPatch { private static void Postfix(bool __result) { if (__result) mapOut = true; } }
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.CloseQuickMap))]
    private static class MapAwayPatch { private static void Postfix() => mapOut = false; }

    [HarmonyPatch(typeof(InputHandler), "Update")]
    private static class PausePatch {
        // Start on a free controller means joining, so this comes before the game sees the button.
        private static bool Prefix(out (bool Playing, bool Held) __state) {
            Controls.Tick();
            // Nobody pauses over an open inventory or map. What says so is with whoever has opened it, and the game asks player 1.
            bool held = Coop.Joined && PlayerData.instance is { disablePause: false } pd && (pd.isInventoryOpen || mapOut) && Coop.Slots.Exists(s => s.Index != Coop.Cur && s.Vitals.DisablePause);
            if (held) PlayerData.instance.disablePause = true;
            __state = (GameManager.UnsafeInstance is { GameState: GlobalEnums.GameState.PLAYING }, held);
            return !Controls.Swallow;
        }
        private static void Postfix(InputHandler __instance, (bool Playing, bool Held) __state) {
            if (Coop.Joined) foreach (var s in Coop.Slots) if (s.Index > 0 && s.Actions != null) Coop.As(s, __instance.UpdateButtonQueueing);
            Controls.WatchPause(__instance, __state.Playing);
            if (__state.Held) PlayerData.instance.disablePause = false;
        }
    }
}
