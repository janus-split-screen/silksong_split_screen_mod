using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using InControl;
using UnityEngine;

namespace SplitScreen;

/// The game's own scripts, apart from state machines. Which ones are about "the" Hornet was looked up in the game's code.
public static class Scripts {
    private static readonly string[] names = (
        "AbyssWaterTendrils ActivateAllChildren ActivateColliderDelay ActivateOnDoubleJump ActivateRandomChildrenTimer AlertRange AntRegion " +
        "ApplyForceToCurrency AreaTitleController AudioEventAnimationEvents AudioSourcePitchRandomizer BattleScene BellBench BetaEndPrompt " +
        "BindOrbHudFrame BindThreadling BlackThreadState BlackThreadStrand BlueHealth BossDoorCage BossDoorChallengeCompleteUI BossDoorTargetLock " +
        "BossSceneController BossSequenceBindingsDoor BossSequenceController BossSequenceDoor BounceBalloon BouncePod BounceShared BounceShroom " +
        "Breakable BreakableBreaker BreakableHolder BreakableInfectedVine BridgeLever CameraLockArea CameraShakeAnimator CaptureAnimationEvent " +
        "CaravanMusicControl ChainInteraction CharacterBumpCheck CharacterLightDust ClockworkHatchling CollectableItem CollectableItemHeroReaction " +
        "CollectableItemPickup CollectionGramaphone CollectionViewerDesk ColourDistanceSilhouette ControlReminder ConveyorMovementHero ConveyorZone " +
        "CorpseSpineBurst CrankPlat CurrencyCounter CurrencyCounterIcon CurrencyCounterStack CurrencyObjectBase CurveRotationAnimation DamageEnemies " +
        "DamageHero DarknessRegion DashStabNailAttack DeactivateOnParentScaleFlip DeactivateOnTK2DTargetAnimComplete DeepMemoryApproachEffect " +
        "DeliveryHudIcon DeliveryQuestItem DialogueBox DialogueYesNoBox Downspike Dragonfly EnemyDamagerGroup EnemyHitEffectsProfile " +
        "EnviroRegionListener EventResponder FadeAudioOnAwake FadeAudioOnPause FadeUpWhileIntersecting FlashAnimator FlintUseEffects FlockFlyer " +
        "FollowCamera FollowTransform ForceRamp2D FreezeMomentOnEnable FrostEffectFader FrostRegion GenericMessageCanvas GenericPickup GetHero " +
        "GradeMarker GradeOverride GrassCut HarpoonRingChain HarpoonRingSlideLock HarpoonRingSlider HealthFlyer HealthManager " +
        "HealthSpecialHealIndicator HeartPieceOrb HeroAnimationController HeroAnimationControllerProxy HeroAudioController HeroBouncer HeroBox " +
        "HeroChargeEffects HeroControllerConfigWarrior HeroDamageSpawn HeroDownAttack HeroEnterSceneXResponder HeroExtraNailSlash HeroFallParticle " +
        "HeroInPositionDelayedEvent HeroLight HeroNailImbuement HeroNailImbuementEffect HeroPerformanceRegion HeroPlatformCollisionSplit " +
        "HeroPlatformStick HeroShamanRuneEffect HeroSilkAcid HeroSlabCapture HeroTalkAnimation HeroTouchForce HeroTriggerFader HeroVibrationController " +
        "HeroVibrationRegion HeroWaterController HeroWispLantern HitFlinger HitResponse HitResponseAnimator HitRigidbody2D HunterBarTester IconCounter " +
        "IconCounterItem IgnoreHeroCollision InfectedBurstLarge InfectedBurstSmall InstantiateAsChild InstantiateOnAwake InteractableBase " +
        "InventoryCursor InventoryItemCollectable InventoryItemQuestManager InventoryItemToolManager InventoryMapManager InventoryPaneInput " +
        "InventoryPaneList InventoryPaneStandalone InventoryToolCrestList InvulnerablePulse ItemCurrencyCounter ItemReceptacle JitterEnemyInside " +
        "JumpSpatterAtHero JumpSplashControl KnightHatchling Lever LifebloodPustule LiftControl LineOfSightDetector LiquidReserveCounter LookAnimNPC " +
        "LowPassDistance MaggotRegion ManualLift MapMarkerMenu MatchHeroFacing MatchXScaleSignOnEnable MazeCorpseSpawner MemoryMsgBox NPCControlBase " +
        "NailAttackBase NailSlash NailSlashRecoil NailSlashTerrainThunk NailSlashTravel NeedolinMsgBox NestedFadeGroupTextMeshPro NoiseMaker " +
        "ObjectRocker OffscreenCleanup ParticleCollisionDamageHero ParticleDamageHero ParticleSystemCollisionLagFix PersistentFolderReset " +
        "PlayAudioAndRecycle PlayMakerUnity2DProxy PlayRandomAnimatorStateOnEnable PlayRandomAudioClip PlayRandomAudioEvent " +
        "PlayerCollisionEntryVelocity2D PoisonTintSpriteRenderer PoisonTintTk2dSprite PositionRelativeTo PositionToHeroClamped PowerUpGetMsg " +
        "PressurePlateBase QuestItemBoard QuestYesNoBox RadialHudSwitchModeSettings RadialLayoutUI RandomAudioClipTable RandomAudioStart RangeAttacker " +
        "RecoilEnemiesToRadius RegionSetAudio Remasker ResetDynamicHierarchy RestBench RestBenchHelper RestoreSavePointDisplay RunEffects SavedItem " +
        "SceneAppearanceRegion ScreenFlashAnimator ScuttlerControl SendEnemyMessageTrigger SetNailDamage SetZPerHeroSide ShardRegion " +
        "ShopSubItemSelection SilkAcidRegion SilkChunk SilkGrubCocoon SilkRationObject SilkSnare SilkSpool SilkcatcherPlant SimpleShopMenu " +
        "SimpleSpriteFade SkillGetMsg SoftLandEffect SpatterHealth SpawnStagMenu SpellGetOrb SpikeSlashReaction SplineRunner SpriteFadePulse " +
        "SpriteFlashDistanceSilhouette StartAudioPlayerAfterHeroInPosition StatusVignette StopAudioDuringTransition SwimBumpResponse SwimSpeedDamper " +
        "SyncNeedolinLoop TagDamageTaker TalkAnimNPC TempGate ThiefSnatchEffect ThreadSpinner TimeScaledAudio TinkEffect " +
        "Tk2dPlayRandomAnimationOnEnable ToolBoomerang ToolEquipChecker ToolHudIcon ToolItemStatesLiquid ToolRing ToolTutorialMsg TrackTriggerObjects " +
        "TransformLayoutGrid TransitionPoint TrapBridgeFlip Trapdoor TreasureTracker TreasureTrackerPointer TriggerActivateComponent TriggerEnterEvent " +
        "UISelectionList UmbrellaWindObject UnMaggotRegion UnityMessageListener VectorCurveAnimator VentRegion VibrationPlayer WaitForHeroInPosition " +
        "WalkArea WalkSlope Walker WalkerV2 WeaverHeatLamp WeaverLift WeaverSpeedPanel WindRegion WitchBindEffects tk2dAnimationTriggerFlipScale " +
        "tk2dAnimationTriggerResponder").Split(' ');
    /// These ask to be told when somebody arrives or leaves. In a room that means player 1, whom the game moves.
    private static readonly HashSet<string> waits = new((
        "HeroTriggerFader HeroWaterController Remasker LookAnimNPC SpawnStagMenu HeroEnterSceneXResponder BossSceneController RandomAudioStart " +
        "BlackThreadState IgnoreHeroCollision HeroInPositionDelayedEvent TriggerEnterEvent WeaverHeatLamp BellBench AreaTitleController RegionSetAudio " +
        "ClockworkHatchling ManualLift BounceBalloon Trapdoor NPCControlBase CogMultiHitter CollectableItemPickup SurfaceWaterRegion TempGate " +
        "TrackTriggerObjects MazeCorpseSpawner ConveyorZone ActivateOnDoubleJump SceneAppearanceRegion").Split(' '));

    private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// With the scripts they are built on, up to the engine. Generic ones share their code with all sorts of others.
    private static IEnumerable<Type> Types() {
        var found = new HashSet<Type>();
        foreach (var n in names)
            for (var t = typeof(HeroController).Assembly.GetType(n); t != null && t != typeof(MonoBehaviour) && typeof(MonoBehaviour).IsAssignableFrom(t); t = t.BaseType)
                if (!t.IsGenericType && t.Assembly == typeof(HeroController).Assembly) found.Add(t);
        return found;
    }

    private static readonly Dictionary<Type, FieldInfo[]> memories = new();
    private static readonly string[] deliberate = { "inside", "subscribed", "captured", "damaging", "setOn" };

    /// Many remember the first Hornet they have seen, or her buttons. They should mean the current one.
    public static void Remind(object script, HeroController hero) {
        if (hero == null) return;
        var type = script.GetType();
        if (!memories.TryGetValue(type, out var fields)) {
            var all = new List<FieldInfo>();
            for (var t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
                foreach (var f in t.GetFields(Own)) {
                    string n = f.Name.ToLowerInvariant();
                    if (deliberate.Any(d => n.StartsWith(d.ToLowerInvariant()))) continue;
                    if (f.FieldType == typeof(HeroController) || f.FieldType == typeof(HeroActions) || (f.FieldType == typeof(Transform) || f.FieldType == typeof(GameObject)) && (n.Contains("hero") || n is "player" or "playertransform")) all.Add(f);
                }
            memories[type] = fields = all.ToArray();
        }
        foreach (var f in fields) {
            var v = f.GetValue(script);
            switch (v) {
                case HeroController h: if (h != hero && h != null) f.SetValue(script, hero); break;
                case HeroActions a: if (a != GameManager.UnsafeInstance.inputHandler.inputActions) f.SetValue(script, GameManager.UnsafeInstance.inputHandler.inputActions); break;
                case Transform t: if (t != null && t != hero.transform && Coop.Slots.Exists(s => s.Hero != null && s.Hero.transform == t)) f.SetValue(script, hero.transform); break;
                case GameObject g: if (g != null && g != hero.gameObject && Coop.Slots.Exists(s => s.Hero != null && s.Hero.gameObject == g)) f.SetValue(script, hero.gameObject); break;
            }
        }
    }

    /// Somebody leaves the game: nobody may go on looking for their Hornet.
    public static void Forget(HeroController gone, HeroController stays) {
        if (gone == null || stays == null) return;
        var known = types ??= new HashSet<Type>(Types());
        foreach (var m in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (m is SetParticleScale dust && dust.parentBody == gone.rb2d) { dust.hasParentBody = false; dust.unparented = true; } // left lying around
            else if (m != null && known.Contains(m.GetType()) && !m.transform.IsChildOf(gone.transform) && Coop.Of(m.transform) == null) Remind(m, stays);
    }
    private static HashSet<Type> types;

    [HarmonyPatch]
    private static class RunPatch {
        private static readonly HashSet<string> messages = new() { "Update", "FixedUpdate", "LateUpdate", "LateFixedUpdate" };
        private static IEnumerable<MethodBase> TargetMethods() {
            foreach (var t in Types()) foreach (var m in t.GetMethods(Own))
                if (messages.Contains(m.Name) && !m.IsAbstract && m.ReturnType == typeof(void) && m.GetParameters().Length == 0) yield return m;
        }
        private static bool Prefix(MonoBehaviour __instance, out Routing.Scope __state) {
            __state = default;
            return Bounce.Dealing && __instance is BouncePod || Routing.EnterScript(__instance, true, out __state);
        }
        private static void Finalizer(Routing.Scope __state) => Routing.Back(__state);
    }

    [HarmonyPatch]
    private static class LifePatch {
        private static readonly HashSet<string> messages = new() { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy" };
        private static IEnumerable<MethodBase> TargetMethods() {
            foreach (var t in Types()) foreach (var m in t.GetMethods(Own))
                if (messages.Contains(m.Name) && !m.IsAbstract && m.ReturnType == typeof(void) && m.GetParameters().Length == 0) yield return m;
        }
        private static void Prefix(MonoBehaviour __instance, MethodBase __originalMethod, out Routing.Scope __state) => Routing.EnterLife(__instance, waits.Contains(__originalMethod.DeclaringType.Name), __originalMethod.Name is "OnDisable" or "OnDestroy", out __state);
        private static void Finalizer(Routing.Scope __state) => Routing.Back(__state);
    }

    /// Announcements that go to everybody who has put their name down, and not only to state machines.
    [HarmonyPatch(typeof(EventRegister), nameof(EventRegister.ReceiveEvent))]
    private static class NoticePatch {
        private static bool Prefix(EventRegister __instance, out Routing.Scope __state) => Routing.Hear(__instance, out __state);
        private static void Finalizer(Routing.Scope __state) => Routing.Back(__state);
    }

    // ---- talking to people, sitting down, opening things ---------------------------------------

    private class Near {
        public InteractManager.InteractableReference Current; public int Frames;
        /// The arrow hangs on this, so everybody has their own.
        private readonly List<InteractManager.InteractableReference> own = new();
        public InteractManager.InteractableReference Own(InteractManager.InteractableReference of, bool first) {
            own.RemoveAll(o => o.Interactable == null);
            if (first) return of;
            var r = own.Find(o => o.Interactable == of.Interactable);
            if (r == null) own.Add(r = new InteractManager.InteractableReference(of.Interactable, of.Transform, of.PromptOffset));
            return r;
        }
    }
    private static readonly Dictionary<Slot, Near> near = new();
    private static readonly List<InteractManager.InteractableReference> everything = new();
    private static bool busy;

    private static bool Reaches(InteractableBase i, Slot s) {
        foreach (var c in i.insideColliders) if (c != null && Coop.Of(c.transform) == s) return true;
        foreach (var c in i.localInsideColliders) if (c != null && Coop.Of(c.transform) == s) return true;
        return false;
    }

    /// The game looks for the thing nearest to "the" Hornet. Everybody gets their own, with its own arrow above it.
    [HarmonyPatch(typeof(InteractManager), "Update")]
    private static class InteractPatch {
        private static bool Prefix(InteractManager __instance) {
            if (busy) return true;
            var m = __instance;
            if (!Coop.Joined) {
                if (near.Count > 0) { foreach (var p in near) if (p.Key == Coop.Slots[0]) m.currentInteractable = p.Value.Current; else Hide(p.Value); near.Clear(); m.player = null; }
                return true;
            }
            if (near.Count == 0) { near[Coop.Slots[0]] = new Near { Current = m.currentInteractable, Frames = m.canInteractFrames }; m.currentInteractable = null; }
            foreach (var k in near.Keys.Where(k => !Coop.Slots.Contains(k)).ToList()) { Hide(near[k]); near.Remove(k); }
            everything.Clear(); everything.AddRange(m.allInteractables);
            busy = true;
            try {
                foreach (var s in Coop.Slots.ToArray()) {
                    if (!Coop.Slots.Contains(s)) continue;
                    if (!near.TryGetValue(s, out var n)) near[s] = n = new Near();
                    Coop.As(s, () => {
                        m.allInteractables.Clear();
                        if (s.Alive && !Rules.CanHelp(s)) foreach (var i in everything) if (i.Interactable != null && (Reaches(i.Interactable, s) || s.Index == 0 && !Coop.Slots.Exists(o => o != s && Reaches(i.Interactable, o)))) m.allInteractables.Add(n.Own(i, s.Index == 0));
                        var had = m.allInteractables.ToArray();
                        m.player = s.Hero != null ? s.Hero.transform : null; m.currentInteractable = n.Current; m.canInteractFrames = n.Frames;
                        Routing.Toucher = s;
                        try { if (s.Hero != null) m.Update(); }
                        finally {
                            Routing.Toucher = null;
                            n.Current = m.currentInteractable; n.Frames = m.canInteractFrames; m.currentInteractable = null;
                            // Things may have come and gone meanwhile.
                            foreach (var i in had) if (!m.allInteractables.Contains(i)) everything.RemoveAll(e => e.Interactable == i.Interactable);
                            foreach (var i in m.allInteractables) if (!everything.Exists(e => e.Interactable == i.Interactable)) everything.Add(i);
                        }
                    });
                }
            } finally {
                busy = false;
                m.allInteractables.Clear(); m.allInteractables.AddRange(everything);
                m.player = null;
            }
            return false;
        }
    }

    /// Some effects remember what they were hung on, to face the way it moves, and fail on every frame once that is
    /// gone. They let go of it, and the log says which one it was.
    [HarmonyPatch(typeof(SetParticleScale), "OnUpdate")]
    private static class LostBodyPatch {
        private static void Prefix(SetParticleScale __instance) {
            if (!__instance.hasParentBody || __instance.parentBody != null) return;
            __instance.hasParentBody = false;
            if (__instance.hasParent && __instance.parent == null) __instance.hasParent = false;
            string path = __instance.name;
            for (var t = __instance.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
            Plugin.Log.LogWarning($"Effect {path} in {GameManager.instance.sceneName} has lost what it was hung on");
        }
    }

    /// Walls that only give way from one side ask whether a Hornet stands there. It has to be the one who strikes,
    /// not somebody who has found another way in.
    [HarmonyPatch(typeof(HutongGames.PlayMaker.Actions.CheckTrackTriggerCountV2), "CheckCount")]
    private static class OneSidePatch {
        private static void Postfix(HutongGames.PlayMaker.Actions.CheckTrackTriggerCountV2 __instance, ref bool __result) {
            if (!__result || !Coop.Joined || __instance.track == null || !__instance.Fsm.Name.StartsWith("breakable_wall")) return;
            var v = __instance.Fsm.Variables;
            var by = v.FindFsmGameObject("Damage Source")?.Value ?? v.FindFsmGameObject("Colliding Object")?.Value;
            var striker = by == null ? Coop.Current : Coop.Of(by.transform) ?? Routing.OwnerOf(by.transform) ?? Coop.Current;
            bool anyone = false;
            foreach (var g in __instance.track.InsideGameObjects) {
                if (g == null || Coop.Of(g.transform) is not { } there) continue;
                if (there == striker) return;
                anyone = true;
            }
            if (anyone) __result = false;
        }
    }

    /// The arrow and its word are drawn over the screen, seen from the game's one camera. Everybody's go where their own view has them.
    [HarmonyPatch(typeof(PromptMarker), "UpdatePosition", new Type[0])]
    private static class PromptPatch {
        private static void Postfix(PromptMarker __instance) {
            if (!Coop.Joined || __instance.followTransform == null || __instance.mainCam == null) return;
            foreach (var s in Coop.Slots) {
                if (!near.TryGetValue(s, out var n) || n.Current == null || n.Current.Prompt != __instance) continue;
                var at = __instance.followTransform.position + __instance.followOffset - Views.From(s);
                var to = __instance.hudCam.ViewportToWorldPoint(__instance.mainCam.WorldToViewportPoint(at));
                // Two at the same thing in the same picture need one.
                if (Coop.Slots.Exists(o => o.Index < s.Index && near.TryGetValue(o, out var m) && m.Current?.Prompt != null && m.Current.Interactable == n.Current.Interactable && (o.View - s.View).sqrMagnitude < 0.04f)) to.y += 1000f;
                __instance.transform.position = to;
                return;
            }
        }
    }

    private static void Hide(Near n) {
        if (n.Current?.Prompt != null) { n.Current.Prompt.Hide(); n.Current.Prompt = null; }
        n.Current = null;
    }

    /// Somebody's arrow goes away when the thing does.
    private static void Drop(Func<InteractManager.InteractableReference, bool> which) {
        var m = ManagerSingleton<InteractManager>.UnsafeInstance;
        if (m == null) return;
        foreach (var n in near.Values) {
            if (n.Current == null || !which(n.Current)) continue;
            if (n.Current == m.currentInteractable) { n.Current = null; continue; }
            var was = m.currentInteractable;
            m.currentInteractable = n.Current; n.Current = null;
            try { m.ClearCurrentInteractible(); } finally { m.currentInteractable = was; }
        }
    }
    [HarmonyPatch(typeof(InteractManager), nameof(InteractManager.RemoveInteractible))]
    private static class GonePatch {
        private static void Prefix(InteractableBase interactible) { if (Coop.Joined) Drop(r => r.Interactable == interactible); everything.RemoveAll(r => r.Interactable == interactible); }
    }
    [HarmonyPatch(typeof(InteractManager), "ResetState")]
    private static class ResetPatch { private static void Prefix() { Drop(_ => true); everything.Clear(); Engaged = null; parked = null; } }
    public static void Forget() => Drop(_ => true);

    /// Who is talking to somebody, resting or going through a door at the moment.
    public static Slot Engaged { get; private set; }
    [HarmonyPatch(typeof(InteractManager), nameof(InteractManager.BlockingInteractable), MethodType.Setter)]
    private static class EngagedPatch {
        // Getting one's control back ends it, but not for somebody else.
        private static bool Prefix(InteractableBase value) {
            if (!Coop.Joined) return true;
            if (parked is { } p && p.Who == Coop.Current) { parked = value == null ? null : (p.Who, value); return false; }
            if (Engaged == null || !Coop.Slots.Contains(Engaged) || Engaged.Index == Coop.Cur || Blocking == null) return true;
            if (value == null) return false;
            // Something begins for somebody else, by itself or because the first one only rests: the first one's waits below it.
            if (Blocking != value) { parked = (Engaged, Blocking); Engaged = null; }
            return true;
        }
        private static void Postfix(InteractableBase value, bool __runOriginal) {
            if (!__runOriginal) return;
            if (value != null) { if (Coop.Joined && (Engaged == null || !Coop.Slots.Contains(Engaged))) Engaged = Coop.Current; return; }
            Engaged = null;
            if (parked is not { } p) return;
            parked = null;
            if (!Coop.Slots.Contains(p.Who) || p.Who.Hero == null || !p.Who.Hero.controlReqlinquished || p.What == null) return;
            Engaged = p.Who; ManagerSingleton<InteractManager>.UnsafeInstance.blockingInteractable = p.What;
        }
    }
    private static (Slot Who, InteractableBase What)? parked;
    /// What the game has written down, whoever asks.
    public static InteractableBase Blocking { get { var m = ManagerSingleton<InteractManager>.UnsafeInstance; return m != null ? m.blockingInteractable : null; } }
    public static bool AtBench(Slot s) => s.Index == Coop.Cur ? PlayerData.instance.atBench : s.Vitals.AtBench;

    /// While somebody rests the others can go on talking, shopping and looking at their things, and anybody can pause.
    [HarmonyPatch(typeof(InteractManager), nameof(InteractManager.BlockingInteractable), MethodType.Getter)]
    private static class BlockingPatch {
        private static void Postfix(ref InteractableBase __result) {
            if (!Coop.Joined) return;
            if (parked is { } p && p.Who == Coop.Current) __result = p.What;
            else if (__result != null && Engaged is { } e && e.Index != Coop.Cur && Coop.Slots.Contains(e) && AtBench(e)) __result = null;
        }
    }

    /// There is one box for everything that is said. What wants to begin while somebody else is reading waits until they have finished, or they would never be let go.
    [HarmonyPatch]
    private static class SpeechPatch {
        private static IEnumerable<MethodBase> TargetMethods() => new[] { "DoAction", "DoActionNoComponent" }.Select(n => (MethodBase) AccessTools.DeclaredMethod(typeof(HutongGames.PlayMaker.Actions.RunDialogueBase), n));
        private static bool Prefix(HutongGames.PlayMaker.Actions.RunDialogueBase __instance, object __0, MethodBase __originalMethod) {
            if (!Coop.Joined || speaking || !Reading || Engaged is not { } e || !Coop.Slots.Contains(e) || e.Index == Coop.Cur) return true;
            var by = DialogueBox._instance.instigator as PlayMakerNPC;
            if (by == null || by == __0 as PlayMakerNPC || by.CustomEventTarget == __instance.Fsm.FsmComponent || by.dialogueFsm == __instance.Fsm.FsmComponent) return true; // another line of the same scene
            speeches.Add(new Speech { Step = __instance, State = __instance.Fsm.ActiveState, Who = Coop.Current, Say = () => __originalMethod.Invoke(__instance, new[] { __0 }) });
            return false;
        }
    }
    private class Speech { public HutongGames.PlayMaker.Actions.RunDialogueBase Step; public FsmState State; public Slot Who; public Action Say; }
    private static readonly List<Speech> speeches = new();
    private static bool speaking; private static float silence;
    private static bool Reading => DialogueBox._instance is { } b && b != null && b.isDialogueRunning && (b.isPrintingText || b.waitingToAdvance || silence < 1f);
    public static void Speak() {
        Thaw();
        silence = DialogueBox._instance is { } b && b != null && b.isDialogueRunning && !b.isPrintingText && !b.waitingToAdvance ? silence + Time.deltaTime : 0f;
        if (speeches.Count == 0 || Reading) return;
        var next = speeches[0]; speeches.RemoveAt(0);
        if (next.Step.Fsm?.FsmComponent is not { } f || f == null || !f.isActiveAndEnabled || next.Step.Fsm.ActiveState != next.State) return;
        speaking = true;
        try { Routing.Run(f, Coop.Slots.Contains(next.Who) ? next.Who : Coop.Slots[0], next.Say); } finally { speaking = false; }
    }
    public static bool With(Transform t, out Slot s) {
        s = Engaged;
        if (s == null || !Coop.Slots.Contains(s) || t == null || Blocking is not { } i || i == null) return false;
        return t.IsChildOf(i.transform) || i.transform.IsChildOf(t);
    }
    /// A line of Hornet's own stops the animation of whoever is "the" Hornet just then, and the end of the talk
    /// can be about somebody else. Whoever is left out would stay frozen in one pose, moving about like that.
    [HarmonyPatch(typeof(HeroTalkAnimation), nameof(HeroTalkAnimation.ExitConversation))]
    private static class TalkEndPatch {
        private static void Postfix() {
            if (Coop.Joined) foreach (var s in Coop.Slots) if (s.Index != Coop.Cur) Untalk(s);
        }
    }
    private static void Untalk(Slot s) {
        if (s.Hero != null && s.Hero.GetComponent<HeroTalkAnimation>() is { hasControl: true } t) Coop.As(s, t.OnEndAnimEnd);
    }
    private static readonly Dictionary<Slot, float> loose = new();
    /// The same for a talk that never ends for them: nobody walks about while what they say moves them.
    private static void Thaw() {
        if (DialogueBox._instance is { } b && b != null && (b.isDialogueRunning || b.isBoxOpen)) { loose.Clear(); return; }
        foreach (var s in Coop.Slots) {
            if (s.Hero == null || s.State != Presence.Active || s.Hero.controlReqlinquished || s.Hero.HasAnimationControl) { loose.Remove(s); continue; }
            loose.TryGetValue(s, out float held);
            if ((loose[s] = held + Time.deltaTime) > 1f) { loose.Remove(s); Untalk(s); }
        }
    }

    /// Being hit ends a conversation, but only one's own.
    [HarmonyPatch(typeof(InteractManager), "OnHeroInterrupted")]
    private static class InterruptPatch { private static bool Prefix() => !Coop.Joined || Engaged == null || (Routing.Sender >= 0 ? Routing.Sender : Coop.Cur) == Engaged.Index; }

    // ---- effects that hang on somebody ---------------------------------------------------------

    /// Effects like the ring of the Warding Bell look for "the" Hornet once, and are used again and again after that.
    /// They belong to whoever has set them off this time.
    [HarmonyPatch(typeof(FollowTransform))]
    private static class FollowPatch {
        private static readonly ConditionalWeakTable<FollowTransform, Slot> by = new();
        [HarmonyPrefix, HarmonyPatch("OnEnable"), HarmonyPriority(Priority.First)]
        private static void Begin(FollowTransform __instance) {
            if (!Coop.Joined || !__instance.useHero || Coop.Current is not { Hero: not null } s) return;
            by.Remove(__instance); by.Add(__instance, s);
            if (__instance.target != null && Coop.Of(__instance.target) != null) __instance.target = s.Hero.transform;
        }
        [HarmonyPostfix, HarmonyPatch("UpdateInitialValues")]
        private static void Look(FollowTransform __instance) {
            if (!Coop.Joined || !__instance.useHero || !by.TryGetValue(__instance, out var s) || s.Hero == null || !Coop.Slots.Contains(s) || __instance.target == s.Hero.transform) return;
            if (__instance.target != null) __instance.Offset += __instance.keepOffset ? __instance.target.position - s.Hero.transform.position : Vector3.zero;
            __instance.target = s.Hero.transform;
        }
    }

    // ---- water -------------------------------------------------------------------------------

    /// Water knows one swimmer. When the first gets out, it forgets that there are others.
    [HarmonyPatch(typeof(SurfaceWaterRegion), "OnTriggerExit2D")]
    private static class WaterPatch {
        private static void Prefix(SurfaceWaterRegion __instance, Collider2D collision) { if (Coop.Joined && collision.GetComponent<HeroWaterController>() is { IsInWater: true }) __instance.isHeroInside = true; }
        private static void Postfix(SurfaceWaterRegion __instance, Collider2D collision) {
            if (!Coop.Joined) return;
            foreach (var s in Coop.Slots) if (s.Alive && s.Hero.gameObject != collision.gameObject && s.Hero.GetComponent<HeroWaterController>() is { IsInWater: true } && __instance.Bounds.Contains(new Vector3(s.Hero.transform.position.x, Mathf.Min(s.Hero.transform.position.y, __instance.Bounds.max.y - 0.01f), __instance.Bounds.center.z))) {
                __instance.isHeroInside = true; __instance.heroColliderInside = s.Hero.col2d;
                SurfaceWaterRegion._insideRegions.Add(__instance);
            }
        }
    }
}
