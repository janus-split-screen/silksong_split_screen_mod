using System;
using System.Collections;
using System.Collections.Generic;
using GlobalEnums;
using HutongGames.PlayMaker;
using InControl;
using UnityEngine;
using UnityEngine.SceneManagement;
using UScene = UnityEngine.SceneManagement.SceneManager;

namespace SplitScreen;

public enum Presence {
    Active,    // being played
    Dead,      // waiting to respawn
    Waiting,   // at an exit, until everybody has arrived
    Following  // hidden and glued to player 1 (transitions, cutscenes, joining)
}

/// The fields of the shared save data that belong to one Hornet.
public struct Vitals {
    public int Health, HealthBlue, Silk, SilkParts, PrevHealth;
    public bool DamagedBlue, DamagedPurple, Invincible, DisablePause, AtBench;
    public Vector3 Hazard; public HazardRespawnMarker.FacingDirection HazardFacing;

    public static Vitals Read(PlayerData d) => new() {
        Health = d.health, HealthBlue = d.healthBlue, Silk = d.silk, SilkParts = d.silkParts, PrevHealth = d.prevHealth,
        DamagedBlue = d.damagedBlue, DamagedPurple = d.damagedPurple, Invincible = d.isInvincible, DisablePause = d.disablePause, AtBench = d.atBench,
        Hazard = d.hazardRespawnLocation, HazardFacing = d.hazardRespawnFacing };

    public void Write(PlayerData d) {
        d.health = Health; d.healthBlue = HealthBlue; d.silk = Silk; d.silkParts = SilkParts; d.prevHealth = PrevHealth;
        d.damagedBlue = DamagedBlue; d.damagedPurple = DamagedPurple; d.isInvincible = Invincible; d.disablePause = DisablePause; d.atBench = AtBench;
        d.hazardRespawnLocation = Hazard; d.hazardRespawnFacing = HazardFacing;
    }
}

/// What parts of a Hornet keep in static fields, as if there could only be one.
public struct Statics {
    private HeroTalkAnimation talk; private HeroPerformanceRegion song; private CollectableItemHeroReaction reaction; private HeroChargeEffects charge;
    private bool boxOff; private int control;
    // Diving onto flowers and balloons. The last attack is kept one higher, so that a new player has none.
    private int attack, pulls, pullControl, pullAnimation; private BouncePod pod; private BounceBalloon balloon;

    public static Statics Read() => new() { talk = HeroTalkAnimation._instance, song = HeroPerformanceRegion._instance, reaction = CollectableItemHeroReaction._instance,
        charge = ManagerSingleton<HeroChargeEffects>.UnsafeInstance, boxOff = HeroBox.Inactive, control = HeroController.ControlVersion,
        attack = BouncePod._lastAttackCount + 1, pod = BouncePod._currentBouncer, balloon = BounceBalloon.activeBalloon,
        pulls = BounceShared.pullingCount, pullControl = BounceShared.controlVersion, pullAnimation = BounceShared.animationVersion };
    public void Write() {
        HeroTalkAnimation._instance = talk; HeroPerformanceRegion._instance = song; CollectableItemHeroReaction._instance = reaction;
        ManagerSingleton<HeroChargeEffects>.UnsafeInstance = charge; HeroBox.Inactive = boxOff; HeroController.ControlVersion = control;
        BouncePod._lastAttackCount = attack - 1; BouncePod._currentBouncer = pod; BounceBalloon.activeBalloon = balloon;
        BounceShared.pullingCount = pulls; BounceShared.controlVersion = pullControl; BounceShared.animationVersion = pullAnimation;
    }
}

public class Slot {
    public int Index; // position in Coop.Slots
    public int Id;    // which player this is: keeps their number and colour when somebody else leaves
    public InputDevice Pad;
    public bool PadLost, PadPause; // nobody has the chance to pause for them yet
    public bool InHazard; // has fallen into something and isn't back yet
    public HeroActions Actions;
    public HeroController Hero;
    public Presence State;
    public float Timer;
    public float Help; public Slot Helper; public bool Helping, Sunk; public int Sinks; public float SankAt = -99f; // being revived: how far, and by whom
    public Transform Under; public Vector3 UnderAt; public Vector2 Lay; // what a body lies on, and where both were
    public float Back = 1f;                // how much health they get up with
    public Vitals? Before;                 // how they were when they left
    public (int Health, int Silk)? Memory; // how they were before a memory, which starts with full health and gives back the old
    public bool Fallen;                    // was down when they left, or when everybody changed rooms
    public bool Brought; public float Rest, Rest2; // a body from another room, how long until it would get up, and how long laying it down takes
    public float Stuck; public bool Carried; public Vector2 Was;
    public Exit Exit;
    public Vector2 Safe; public bool HasSafe;
    public object Talker; // the scene object that has taken control of this Hornet (bench, dialogue)
    // Saved while somebody else is the current player.
    public Vitals Vitals;
    public Statics Statics;
    public Loadout Gear; // their crest and tools, if everybody has their own
    public GameObject GlobalHero;
    public float[] Queue; // buttons pressed a moment ago
    public SilkSpool Spool; // their silk display
    public int Health => Coop.Cur == Index ? PlayerData.instance.health : Vitals.Health;
    public int HealthBlue => Coop.Cur == Index ? PlayerData.instance.healthBlue : Vitals.HealthBlue;
    public int Silk => Coop.Cur == Index ? PlayerData.instance.silk : Vitals.Silk;

    // Owned by Views.
    public Vector2 Steady; public float Height, Climbing, Looked; // where the views and the line take the player to be: see Views.Steadied
    public Vector2 Focus, Cam, Vel, View, Lag, Site, Aim;
    public float Dim; // their part of the screen goes dark, as after spikes
    public float Look, Ahead; // which way they look, and face
    public Vector2 LagVel, Step, Ease, EaseVel; // Step: how far their view has moved this frame. Ease: what a change of the camera rules still has to make up for
    public Vector4? Rules; public float Ruled; // the limits of their camera, and for how long there have been any
    public float Lost; // for how long they have been in the grip of something that is gone
    public float Deaf; // how much farther away than they are everything sounds, while they aren't playing
    public Vector2 Heard; // the middle of what they last saw while they were
    public int Mask, Group;
    public bool HasAim;
    public float Weight = 1f, Outside, Secret = 1f;
    public Vector3 Hazard => Index == Coop.Cur ? PlayerData.instance.hazardRespawnLocation : Vitals.Hazard;
    public Renderer[] Rim; // the darkness around their Hornet
    public readonly List<CameraLockArea> Locks = new();

    public bool InPlay => State == Presence.Active || State == Presence.Dead;
    public bool Alive => State == Presence.Active && Hero != null;
}

/// Owns the player slots and the "context": which Hornet the rest of the game sees through
/// HeroController.instance, the input actions, the save data and PlayMaker's global variables.
public static class Coop {
    public const int Max = 4;
    public static readonly List<Slot> Slots = new() { new Slot() };
    public static bool Joined => Slots.Count > 1;
    public static int Cur { get; private set; }
    public static Slot Current => Slots[Cur];
    public static Slot Pending; // joining: their Hornet is being loaded
    public static Slot Pauser; // who has opened the pause menu

    /// How players who have left were doing. Forgotten when somebody rests.
    public static readonly Dictionary<int, Vitals> Left = new();

    private static GameManager gm => GameManager.UnsafeInstance;
    private static FsmGameObject globalHero;
    private static GameCameras cams;

    // ---- context -------------------------------------------------------------------------

    public static void Use(int i) {
        if (i == Cur || i < 0 || i >= Slots.Count) return;
        if (gm == null || gm.inputHandler == null) return; // going back to the title
        var d = PlayerData.instance; var ih = gm.inputHandler;
        globalHero ??= FsmVariables.GlobalVariables.FindFsmGameObject("Hero");
        var a = Slots[Cur]; var b = Slots[i];
        a.Vitals = Vitals.Read(d); a.Statics = Statics.Read();
        a.Actions = ih.inputActions; // the game replaces player 1's set now and then
        a.GlobalHero = globalHero.Value;
        b.Vitals.Write(d); b.Statics.Write();
        Loadout.Swap(a, b, d);
        a.Queue = ih.buttonQueueTimers; ih.buttonQueueTimers = b.Queue ??= new float[a.Queue.Length];
        ih.inputActions = b.Actions;
        globalHero.Value = b.Hero != null ? b.Hero.gameObject : b.GlobalHero;
        HeroController._instance = b.Hero;
        if (b.Hero != null) gm.hero_ctrl = b.Hero;
        var spool = b.Spool != null ? b.Spool : Slots[0].Spool;
        if (spool != null && cams != null) { cams.silkSpool = spool; SilkSpool.Instance = spool; }
        Cur = i;
    }

    public static void As(Slot s, Action what) {
        int was = Cur;
        Use(s.Index);
        try { what(); } finally { Use(was); }
    }

    /// Runs a coroutine of somebody's Hornet in their context.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IEnumerator, object> ours = new();
    public static bool Wrapped(IEnumerator e) => ours.TryGetValue(e, out _);
    public static IEnumerator Wrap(Slot s, IEnumerator e, bool part = true) { var w = Steps(s, e, part); ours.Add(w, e); return w; }
    private static IEnumerator Steps(Slot s, IEnumerator e, bool part) {
        while (true) {
            if (!Slots.Contains(s)) { if (part) yield break; s = Slots[0]; } // what they have set off in the room goes on without them
            int was = Cur, sender = Routing.Sender;
            bool more;
            Use(s.Index); Routing.Sender = part ? s.Index : -1;
            try { more = e.MoveNext(); } finally { Routing.Sender = sender; Use(was); }
            if (!more) yield break;
            yield return e.Current;
        }
    }

    public static Slot Of(HeroController h) { foreach (var s in Slots) if (s.Hero == h && h != null) return s; return null; }

    /// Whose Hornet this object is part of, or null. Hornets can be parented to moving platforms, so walk up.
    public static Slot Of(Transform t) {
        for (; t != null; t = t.parent) foreach (var s in Slots) if (s.Hero != null && (object) s.Hero.transform == t) return s;
        return null;
    }

    public static Slot ById(int id) { foreach (var s in Slots) if (s.Id == id) return s; return null; }

    /// The nearest player who is playing; "keep" gets a head start so targets don't flicker.
    public static Slot Nearest(Vector2 at, Slot keep = null, float head = 0f) {
        Slot best = null; float d = float.MaxValue;
        foreach (var s in Slots) {
            if (!s.Alive) continue;
            float x = Vector2.Distance(at, s.Hero.transform.position) - (s == keep ? head : 0f);
            if (x < d) { d = x; best = s; }
        }
        return best ?? Slots[0];
    }

    // ---- joining and leaving ---------------------------------------------------------------

    public static bool Playing => gm != null && gm.GameState == GameState.PLAYING && !gm.IsInSceneTransition && HeroController.UnsafeInstance != null && Gameplay;

    /// The game reads the scene's name several times over to answer this, and makes a new string each time.
    private static bool Gameplay {
        get {
            var now = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (now != asked) { asked = now; gameplay = gm.IsGameplayScene(); }
            return gameplay;
        }
    }
    private static UnityEngine.SceneManagement.Scene asked;
    private static bool gameplay;

    public static bool Join(InputDevice pad) {
        var hero = HeroController.UnsafeInstance;
        if (Pending != null || Slots.Count >= Max || hero == null) return false;
        if (!Joined) {
            // Player 1 may be sitting on a bench. Otherwise wait until nothing is going on.
            if (hero.controlReqlinquished && !PlayerData.instance.atBench || hero.cState.dead || hero.cState.hazardDeath || hero.cState.transitioning) return false;
            Slots[0].Talker = hero.controlReqlinquished ? Routing.BenchOf(hero) : null;
        }
        if (!Joined) { cams = GameCameras.instance; Slots[0].Spool = cams.silkSpool; }
        if (!Joined) { Slots[0].Hero = HeroController.UnsafeInstance; Slots[0].State = Presence.Active; Slots[0].Safe = Slots[0].Hero.transform.position; Slots[0].HasSafe = true; Views.Reset(); }
        int id = 1;
        while (ById(id) != null) id++;
        Pending = new Slot { Id = id, Pad = pad, State = Presence.Following };
        EarlyDriver.Instance.StartCoroutine(Load(Pending));
        return true;
    }

    private static IEnumerator Load(Slot s) {
        var prefab = gm.LoadHeroPrefab(); // the game keeps it loaded
        while (prefab.IsValid() && !prefab.IsDone) yield return null;
        if (Pending != s) yield break;
        if (!Playing || Slots[0].Hero == null) { Pending = null; yield break; } // the room is being left
        GameObject made = null;
        if (prefab.IsValid() && prefab.Result != null) {
            try { made = UnityEngine.Object.Instantiate(prefab.Result, Slots[0].Hero.transform.position, Quaternion.identity); } catch (Exception e) { Plugin.Log.LogError(e); }
        }
        Use(0); Routing.Sender = -1;
        Pending = null;
        if (made == null || s.Hero == null) { Plugin.Log.LogError("Could not load a Hornet"); yield break; }
        made.name = Slots[0].Hero.gameObject.name; // state machines look it up by name
        Views.StartAt(s, Slots[0]);
        // Their state machines take a few frames to set themselves up.
        s.Hero.renderer.forceRenderingOff = true;
        for (int i = 0; i < 10; i++) { yield return null; if (s.Hero == null || !Slots.Contains(s)) yield break; }
        s.Hero.renderer.forceRenderingOff = false;
        As(s, () => Routing.SetUp(s.Hero));
        // Starting up, a Hornet heals itself.
        if (s.Before is { } was) As(s, () => { var d = PlayerData.instance; d.health = was.Health; d.healthBlue = was.HealthBlue; d.damagedBlue = was.DamagedBlue; d.damagedPurple = was.DamagedPurple; d.silk = was.Silk; d.silkParts = was.SilkParts; });
        As(s, s.Hero.SceneInit);
        // The HUD says only once that its spool is there, and silk hearts refill nothing before that.
        s.Hero.hasSilkSpoolAppeared |= Slots[0].Hero.hasSilkSpoolAppeared;
        Rules.Hide(s);
        Plugin.Log.LogInfo($"Player {s.Id + 1} joined on {s.Pad?.Name ?? "no controller"}");
        // One controller that is there twice would move two players.
        Plugin.Log.LogInfo("Controllers: " + string.Join(", ", Controls.InOrder().ConvertAll(d => $"{d.Name} ({d.DeviceStyle}, {d.GetType().Name})")));
    }

    /// Called from HeroController.Awake of a Hornet that is being loaded: from here on it is the current one.
    public static void Arrive(HeroController hero) {
        var s = Pending;
        s.Hero = hero;
        s.Index = Slots.Count;
        s.Vitals = Cur == 0 ? Vitals.Read(PlayerData.instance) : Slots[0].Vitals;
        s.Vitals.Health = PlayerData.instance.CurrentMaxHealth;
        s.Vitals.Silk = s.Vitals.SilkParts = s.Vitals.HealthBlue = 0; s.Vitals.DamagedBlue = s.Vitals.DamagedPurple = false;
        if (Left.TryGetValue(s.Id, out var v)) { // back again: as they were
            s.Vitals.Health = Mathf.Min(v.Health, s.Vitals.Health); s.Vitals.HealthBlue = v.HealthBlue; s.Vitals.DamagedBlue = v.DamagedBlue;
            s.Vitals.DamagedPurple = v.DamagedPurple; s.Vitals.Silk = Mathf.Min(v.Silk, PlayerData.instance.CurrentSilkMax); s.Vitals.SilkParts = v.SilkParts;
            s.Before = s.Vitals;
            if (v.Health <= 0) { s.Fallen = true; s.Back = 0f; }
        }
        s.Vitals.PrevHealth = s.Vitals.Health;
        s.Vitals.AtBench = s.Vitals.Invincible = s.Vitals.DisablePause = false;
        s.Actions = Controls.Build(s.Pad); Buttons.Apply(s, s.Actions);
        Loadout.Arrive(s);
        Slots.Add(s);
        Routing.Adopt(hero); Places.Arrived();
        Use(s.Index);
        HeroController._instance = null; // or it would think it's a duplicate
    }

    public static void Leave(Slot s) {
        if (s.Index == 0 || !Slots.Contains(s)) return;
        Use(0);
        Left[s.Id] = s.Vitals;
        s.State = Presence.Following;
        Rules.Surface(s);
        Routing.Forget(s);
        Scripts.Forget(s.Hero, Slots[0].Hero);
        Loadout.Leave(s);
        Slots.Remove(s);
        for (int i = 0; i < Slots.Count; i++) Slots[i].Index = i;
        if (s.Hero != null) { Routing.Excuse(s); Routing.Release(s.Hero, Slots[0].Hero); }
        if (s.Hero != null) UnityEngine.Object.Destroy(s.Hero.gameObject);
        s.Actions?.Destroy();
        Plugin.Log.LogInfo($"Player {s.Id + 1} left");
        if (!Joined) {
            // A lone player can't wait for anybody.
            if (Slots[0].State == Presence.Waiting) EarlyDriver.Instance.StartCoroutine(GoOn());
            else if (Slots[0].State != Presence.Active) Rules.Appear(Slots[0], Slots[0].Hero != null ? Slots[0].Hero.transform.position : Slots[0].Safe);
            Controls.Release(); Views.Reset();
        } else if (!Slots.Exists(t => t.State == Presence.Active || t.State == Presence.Waiting)) {
            var t = Slots.Find(x => x.State == Presence.Dead);
            if (t != null) Rules.Appear(t, t.Hero.transform.position);
        }
    }

    /// Whoever is left at an exit can go through it by themselves, but not behind the pause menu in which the other one was removed.
    private static IEnumerator GoOn() {
        while (gm != null && gm.GameState != GameState.PLAYING && gm.GameState != GameState.MAIN_MENU) yield return null;
        if (Joined || Slots[0].State != Presence.Waiting) yield break;
        // Where they wait is next to the exit. Nothing here moves a lone player back into the room.
        if (Slots[0].Hero != null) Rules.Appear(Slots[0], Slots[0].Hero.transform.position);
        Slots[0].State = Presence.Active;
    }

    public static void LeaveAll() {
        while (Joined) Leave(Slots[Slots.Count - 1]);
        Slots[0].Hero = null; Slots[0].Spool = null; Slots[0].State = Presence.Active; Slots[0].Talker = null;
    }

    /// On the way to the title screen the game destroys its own Hornet and everything a Hornet needs. The others go
    /// first: they would run on without it until the title screen is there.
    [HarmonyLib.HarmonyPatch(typeof(QuitToMenu), "Start")]
    private static class QuitPatch { private static void Prefix() => LeaveAll(); }
    // ---- every frame -----------------------------------------------------------------------

    public static void Tick() {
        if (gm == null) return;
        Views.GiveBack();
        if (gm.GameState == GameState.MAIN_MENU) Left.Clear();
        if (Cur != 0) Use(0); // only after an exception
        Routing.Sender = -1;
        Loadout.Tick();
        Scripts.Speak(); Rules.Heal();
        if (!Joined) return;
        if (gm.GameState == GameState.MAIN_MENU || Slots[0].Hero == null && HeroController.UnsafeInstance == null) { LeaveAll(); return; }
        if (Slots[0].Hero == null) Slots[0].Hero = HeroController.UnsafeInstance;
        Rules.Tick(); Regions.Tick(); Places.Tick();
    }

}

public enum Cloak { Red, Orange, Gold, Lime, Green, Teal, Blue, Purple, Pink, Grey }

/// Player colours. The game's shader for Hornet can turn hues. Their cloak is the only thing with one, so nothing else
/// changes. Everybody needs their own copy of the material for that; the pictures are shared.
public static class Look {
    private static readonly float[] hues = { 0f, 0.08f, 0.15f, 0.25f, 0.42f, 0.5f, 0.66f, 0.75f, 0.84f, 0f };
    private static readonly Color[] bright = { new(1f, 0.5f, 0.5f), new(1f, 0.68f, 0.4f), new(1f, 0.85f, 0.4f), new(0.82f, 0.95f, 0.4f), new(0.5f, 1f, 0.6f), new(0.4f, 0.95f, 0.85f), new(0.55f, 0.72f, 1f), new(0.76f, 0.6f, 1f), new(1f, 0.6f, 0.95f), new(0.82f, 0.82f, 0.82f) };
    private static readonly int hue = Shader.PropertyToID("_HueShift"), grey = Shader.PropertyToID("_Desaturation"), thread = Shader.PropertyToID("_BlackThreadAmount");

    public static float Hue(Cloak c) => hues[(int) c];
    public static readonly int[] Saturations = { 25, 50, 75, 100, 125, 150 }; // in percent of the game's own

    /// For their texts and their display.
    public static Color Of(int id) => bright[(int) Plugin.Cloaks[id].Value];

    private class Dress { public Cloak Cloak; public int Saturation; public Material From, To; public readonly Dictionary<Material, Material> Made = new(); }
    private static readonly Dictionary<Renderer, Dress> all = new();
    private static readonly List<Renderer> leaving = new(); // kept, not to make a new one every frame

    /// Right before drawing.
    public static void Tint() {
        foreach (var s in Coop.Slots) if (s.Hero != null && s.Hero.TryGetComponent<MeshRenderer>(out var r)) Paint(r, Plugin.Cloaks[s.Id].Value, Plugin.CloakSaturation.Value);
        for (int i = doubles.Count - 1; i >= 0; i--) {
            var d = doubles[i];
            if (d.Renderer == null) { doubles.RemoveAt(i); seen.RemoveWhere(x => x == null); continue; }
            if (!d.Renderer.enabled || !d.Renderer.gameObject.activeInHierarchy) { d.Slot = null; continue; }
            var marks = d.Shared == null ? null : Marks(d.Shared.Collection);
            if (d.Shared != null && (marks == null || !Shows(d.Shared.CurrentSprite?.name, marks))) { Paint(d.Renderer, Cloak.Red, 100); d.Slot = null; continue; }
            if (d.Slot == null || !Coop.Slots.Contains(d.Slot)) {
                var t = d.Renderer.transform;
                var own = Coop.Of(t);
                if (own != null && t.name != "Tool Hornet") { doubles.RemoveAt(i); continue; } // themselves, or their blows
                // What a trap or a beast draws with Hornet in it has caught somebody, whom the game has taken out of sight.
                d.Slot = own ?? (d.Shared != null ? Unseen(t.position) : null) ?? Routing.OwnerOf(t) ?? Routing.Talking ?? Coop.Nearest(t.position);
            }
            Paint(d.Renderer, Plugin.Cloaks[d.Slot.Id].Value, Plugin.CloakSaturation.Value);
        }
    }

    /// Now and then the game hides Hornet and shows another object that looks like them, as when they fall into spikes.
    /// Shared: pictures of somebody else, with Hornet only in some of them.
    private class Double { public Renderer Renderer; public Slot Slot; public tk2dSprite Shared; }
    private static readonly List<Double> doubles = new();
    private static readonly HashSet<tk2dSprite> seen = new();

    /// Traps, beasts and scenes that have Hornet drawn into their own art, and what those pictures are called.
    private static readonly Dictionary<string, string[]> shared = new() {
        ["Bay Gull Large Cln"] = new[] { "poop_projectile" },
        ["Belltown House Cln"] = new[] { "desk_sit", "hornet_sit" },
        ["Bone Beast Child Call Cln"] = new[] { "hornet", "beastling_call_fail" },
        ["Coral Clams Cln"] = new[] { "clam_goomba_chomp" },
        ["Coral Tendril Cln"] = new[] { "hornet" },
        ["Crest Get Seafarer Cln"] = new[] { "hornet" },
        ["Dice Game Cln"] = new[] { "hold_idle", "kneel_", "pick_up", "roll", "throw" },
        ["Dustroach Cln"] = new[] { "attack_grab" },
        ["Farmer Scissors Cln"] = new[] { "SF_drill_grab", "SF_snap_grab_side" },
        ["First Weaver Cln"] = new[] { "First_Weaver_Bind_death" },
        ["Lilypad Plat Cln"] = new[] { "lily_pad_trap_catch" },
        ["Lost Lace Cln"] = new[] { "hornet", "ll_superjump", "last_dive_cocoon_fall" },
        ["Mite Trap Cln"] = new[] { "hornet" },
        ["Phantom Cln"] = new[] { "hornet", "crest_get_return", "parry_recovery_skid" },
        ["Pirate Prop Cannon Cln"] = new[] { "Pirate_Cannon_Main_Enter" },
        ["Silk Boss Cln"] = new[] { "hornet", "death_air", "death_ground" },
        ["Silk Boss DeathEmbrace Cln"] = new[] { "Silk_death_embrace" },
        ["Slab Cloak Scene Cln"] = new[] { "Fly_Dancer_Extra", "Fly_dancer_Cutscene" },
        ["Slab Fly Large Cage Cln"] = new[] { "cage_stomp_air_capture" },
        ["Slab Fly Vomit Cln"] = new[] { "slab_gooped" },
        ["Spinner Cln"] = new[] { "Spinner_Death_Bind" },
        ["Sprintmaster Companion Cln"] = new[] { "CB_hornet_hold" },
        ["Swamp Barnacle Cln"] = new[] { "barnacle_grab" },
        ["Swamp Shaman Cln"] = new[] { "hornet" },
        ["Tavern Dice Game Cln"] = new[] { "game_sit" },
        ["Weaver WebShot Scene Cln"] = new[] { "desk_sit_weaver" },
        ["Wood Witch Cln"] = new[] { "WW_grab" },
        ["Wraith Cln"] = new[] { "attack_grab" },
    };
    private static readonly string[] hornet = { "hornet" };

    private static string[] Marks(tk2dSpriteCollectionData c) => c == null ? null : shared.TryGetValue(c.name, out var m) ? m : c.name.StartsWith("Hornet") || c.name == "Knight" ? hornet : null;

    private static bool Shows(string picture, string[] marks) => picture != null && !picture.Contains("flash") && Array.Exists(marks, m => picture.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0);

    private static Slot Unseen(Vector2 at) {
        Slot nearest = null;
        foreach (var s in Coop.Slots)
            if (s.State == Presence.Active && s.Hero != null && !s.Hero.renderer.enabled && (nearest == null || Vector2.Distance(s.Hero.transform.position, at) < Vector2.Distance(nearest.Hero.transform.position, at))) nearest = s;
        return nearest;
    }

    private static void Found(tk2dSprite sprite) {
        var c = sprite.Collection;
        if (c == null) return;
        string n = c.name; // "Hornet Boss Cln" is somebody else
        bool part = shared.ContainsKey(n);
        if (!part && !(n == "Crest Get Cln" && sprite.name.Contains("Hornet")) && (!(n == "Knight" || n.StartsWith("Hornet")) || n.Contains("CrestWeapon") || n.Contains("Boss"))) return;
        if (sprite.GetComponent<HeroController>() == null && sprite.TryGetComponent<Renderer>(out var r) && seen.Add(sprite)) doubles.Add(new Double { Renderer = r, Shared = part ? sprite : null });
    }

    [HarmonyLib.HarmonyPatch(typeof(tk2dSprite), "Awake")]
    private static class DoublePatch { private static void Postfix(tk2dSprite __instance) => Found(__instance); }

    /// An animation may go over to such art only when it catches somebody.
    [HarmonyLib.HarmonyPatch(typeof(tk2dBaseSprite), nameof(tk2dBaseSprite.SetSprite), typeof(tk2dSpriteCollectionData), typeof(int))]
    private static class SwitchPatch {
        private static void Prefix(tk2dBaseSprite __instance, tk2dSpriteCollectionData __0, out bool __state) => __state = __instance.Collection != __0;
        private static void Postfix(tk2dBaseSprite __instance, bool __state) {
            if (__state && __instance is tk2dSprite s && s.Collection != null && shared.ContainsKey(s.Collection.name)) Found(s);
        }
    }

    /// A few are single pictures that belong to a room.
    public static void Entered(Scene room, LoadSceneMode mode) {
        foreach (var root in room.GetRootGameObjects())
            foreach (var r in root.GetComponentsInChildren<SpriteRenderer>(true))
                if (r.sprite != null && r.name.EndsWith(" Hornet") && Shows(r.sprite.name, hornet)) doubles.Add(new Double { Renderer = r });
    }

    /// The animation puts another of the game's materials there now and then.
    private static void Paint(Renderer r, Cloak cloak, int saturation) {
        all.TryGetValue(r, out var d);
        if (d != null && (d.Cloak != cloak || d.Saturation != saturation)) { Undress(r, d); all.Remove(r); d = null; }
        if (cloak == Cloak.Red && saturation == 100) return; // the game's own
        var now = r.sharedMaterial;
        if (now == null || d != null && now == d.To ) return;
        if (!now.HasProperty(hue) && Dye == null) return;
        if (d == null) all[r] = d = new Dress { Cloak = cloak, Saturation = saturation };
        if (!d.Made.TryGetValue(now, out var own) || own == null) d.Made[now] = own = new Material(now);
        else { own.shader = now.shader; own.CopyPropertiesFromMaterial(now); }
        if (!own.HasProperty(hue)) own.shader = Dye;
        if (cloak == Cloak.Grey) { own.EnableKeyword("CAN_DESATURATE"); own.SetFloat(grey, 1f); }
        else {
            own.EnableKeyword("CAN_HUESHIFT"); own.SetFloat(hue, hues[(int) cloak]);
            // Taking colour away, or less than none of it: the cloak is the only thing that has any.
            if (saturation != 100) { own.EnableKeyword("CAN_DESATURATE"); own.SetFloat(grey, 1f - saturation / 100f); }
        }
        // With silk burning off them after a void attack, the game turns the cloak black, and its shader turns no hues
        // meanwhile. Until the cloak is nearly black their colour stays, or it would show red on the way there and back.
        if (own.IsKeywordEnabled("BLACKTHREAD") && own.HasProperty(thread) && own.GetFloat(thread) < 0.8f) own.DisableKeyword("BLACKTHREAD");
        d.From = now; d.To = own;
        r.sharedMaterial = own;
    }

    /// Hornet's own shader, for pictures of them that are drawn with a simpler one.
    private static Shader Dye { get { if (dye == null && Coop.Slots[0].Hero != null) { var m = Coop.Slots[0].Hero.GetComponent<MeshRenderer>().sharedMaterial; if (m != null && m.HasProperty(hue)) dye = m.shader; } return dye; } }
    private static Shader dye;

    private static void Undress(Renderer r, Dress d) {
        if (r != null && r.sharedMaterial == d.To && d.From != null) r.sharedMaterial = d.From;
        foreach (var m in d.Made.Values) if (m != null) UnityEngine.Object.Destroy(m);
    }

    /// Nobody plays together any more, or some have left.
    public static void Restore(bool everybody) {
        if (all.Count == 0) return;
        leaving.Clear();
        foreach (var r in all.Keys) if (everybody || r == null) leaving.Add(r);
        foreach (var r in leaving) { Undress(r, all[r]); all.Remove(r); }
    }
}
