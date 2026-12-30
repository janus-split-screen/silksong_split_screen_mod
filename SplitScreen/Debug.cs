#if DEBUG // never in a release: only CONFIG=Debug tools/build.sh SplitScreen has it, and tools/package.sh makes sure
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GlobalEnums;
using InControl;
using UnityEngine;

namespace SplitScreen;

/// F1: go to any room of the game, or to a place where something has to be tested.
public class DebugMenu : MonoBehaviour {
    private const float W = 1240f, H = 1000f, Side = 350f, Wide = W - Side - 70f;
    private static bool open;
    private string status = "", search = "", area, room;
    private Vector2 tests, fights, zones, found, equipment;
    private int page;
    private GUIStyle box, hint;
    private Dictionary<string, SceneTeleportMap.SceneInfo> rooms;
    private List<string> areas;

    private static readonly Dictionary<MapZone, string> names = new() {
        [MapZone.MOSS_CAVE] = "Moss Grotto", [MapZone.BONETOWN] = "Bone Bottom", [MapZone.PATH_OF_BONE] = "The Marrow", [MapZone.MOSSTOWN] = "Mosshome",
        [MapZone.DOCKS] = "Deep Docks", [MapZone.WILDS] = "Far Fields", [MapZone.HUNTERS_NEST] = "Hunter's March", [MapZone.GREYMOOR] = "Greymoor",
        [MapZone.BELLTOWN] = "Bellhart", [MapZone.SHELLWOOD_THICKET] = "Shellwood", [MapZone.CRAWLSPACE] = "Wormways", [MapZone.DUSTPENS] = "Sinner's Road, Bilewater",
        [MapZone.DUST_MAZE] = "The Mist", [MapZone.SWAMP] = "Bilewater", [MapZone.AQUEDUCT] = "Putrified Ducts", [MapZone.JUDGE_STEPS] = "Blasted Steps",
        [MapZone.CORAL_CAVERNS] = "Sands of Karak", [MapZone.RED_CORAL_GORGE] = "Red Coral Gorge", [MapZone.PEAK] = "Mount Fay", [MapZone.THE_SLAB] = "The Slab",
        [MapZone.CITY_OF_SONG] = "Choral Chambers, Memorium", [MapZone.UNDERSTORE] = "Underworks", [MapZone.HANG] = "High Halls", [MapZone.LIBRARY] = "Whispering Vaults",
        [MapZone.COG_CORE] = "Cogwork Core", [MapZone.WARD] = "Whiteward", [MapZone.CRADLE] = "The Cradle", [MapZone.ARBORIUM] = "Memorium", [MapZone.WEAVER_SHRINE] = "Weavenests",
        [MapZone.WISP] = "Wisp Thicket", [MapZone.CLOVER] = "Verdania", [MapZone.ABYSS] = "The Abyss", [MapZone.MEMORY] = "Memories", [MapZone.SURFACE] = "The Surface", [MapZone.NONE] = "Other rooms" };

    /// Roughly as one gets there in the game, after common route guides. Optional areas are near where they open.
    private static readonly MapZone[] order = {
        // Act 1
        MapZone.MOSS_CAVE, MapZone.BONETOWN, MapZone.PATH_OF_BONE, MapZone.MOSSTOWN, MapZone.BONECHURCH, MapZone.DOCKS, MapZone.WILDS, MapZone.PILGRIMS_REST,
        MapZone.HUNTERS_NEST, MapZone.GREYMOOR, MapZone.HALFWAY_HOUSE, MapZone.BELLTOWN, MapZone.SHELLWOOD_THICKET, MapZone.WEAVER_SHRINE, MapZone.CRAWLSPACE,
        MapZone.JUDGE_STEPS, MapZone.DUSTPENS, MapZone.DUST_MAZE, MapZone.FRONT_GATE,
        // Act 2
        MapZone.CITY_OF_SONG, MapZone.COG_CORE, MapZone.LIBRARY, MapZone.UNDERSTORE, MapZone.THE_SLAB, MapZone.PEAK, MapZone.HANG, MapZone.CRADLE,
        MapZone.WARD, MapZone.ARBORIUM, MapZone.CORAL_CAVERNS, MapZone.WISP, MapZone.SWAMP, MapZone.AQUEDUCT,
        // Sea of Sorrow
        MapZone.PHARLOOM_BAY, MapZone.BAY_FORT, MapZone.KELP_FOREST, MapZone.UNDERSEA,
        // Act 3
        MapZone.ABYSS, MapZone.RED_CORAL_GORGE, MapZone.CLOVER, MapZone.MEMORY, MapZone.SURFACE };

    private static GameManager gm => GameManager.UnsafeInstance;
    private static bool Ready => Coop.Playing && HeroController.UnsafeInstance != null && gm.GameState == GameState.PLAYING;

    /// Reports from GitHub, and what else needs two players to go wrong.
    private (string Title, string Hint, Action Go)[] Places => new (string, string, Action)[] {
        ("Raft: play the catching game", "Issue 2, softlock. Afterwards the raft should bring everybody ashore.", () => StartCoroutine(Raft(false))),
        ("Raft: softlock test", "Get through the talk before the game. The game then ends early and whoever turns to the ferryman goes down. Revive them (hold Up beside them): the talk should go on.", () => StartCoroutine(Raft(true))),
        ("Raft: the shore", "Where the ferryman waits.", () => Go("Bay_01", "door_gameEnd")),
        ("Seaswimmer: inside", "Pick a destination at the map. Both should stand on deck afterwards. No destinations: use the button below first.", () => Go("Bay_Submersible", "top1")),
        ("Seaswimmer: unlock it and all destinations", "Changes your save.", () => StartCoroutine(Sub())),
        ("Seaswimmer: arrival only", "Without the journey.", () => Go("Bay_Island_Tavern", "door_fastTravelExit")),
        ("Side exit", "Wait at the left exit and cancel with Jump, several times. Go through and back: player 2 should stay visible.", () => Go("Bone_04", "left1")),
        ("Door exits", "The same with doors.", () => Go("Belltown", "left1")),
        ("Camera: platforms", "Split up, jump, look up and down.", () => Go("Tut_02", "right1")),
        ("Vibration: things to break", "Only the controller of whoever hits should vibrate.", () => Go("Bone_01", "left2")),

        // From the search of all scenes. "Hurt", "One mask" and "Down" on the left are what most of them need.
        ("Dustroach: caught while the other one is hurt", "Softlock. Let one catch a player and click Hurt for the other one meanwhile. The caught one should be thrown and visible.", () => Go("Dust_01", "left1")),
        ("Cannon: shot while the other one is hurt", "Softlock. Climb into a cannon, fire, and click Hurt for the other one during the flight.", () => Go("Bay_Fort_06", "right3")),
        ("Trail: kneeling while the other one is hurt", "Softlock. Kneel at the trail and click Hurt for the other one at once. Takes on Gurr's quest: changes your save.", () => Fight("Bone_East_24", "left1", "q:Ant Trapper;+blackThreadWorld")),
        ("Barnacle: eaten with one mask", "Softlock. One mask, get caught, don't struggle. The Barnacle should let go, and whoever is helped up should be visible. Also with the other one standing nearer to it.", () => Go("Aqueduct_01", "right1")),
        ("Blue Angel: the lens kills somebody", "Softlock. One mask, get caught by the lens. The fight should go on for the other one. Changes your save.", () => Fight("Bay_Cave_10", "left1", "defeatedBlueAngel;encounteredBlueAngel")),
        ("Coral Tower: somebody dies above", "Softlock. One goes down in the last arena while the other one is still in the shaft below.", () => Fight("Memory_Coral_Tower", "door_wakeInMemory", "defeatedCoralKing;encounteredCoralKing")),
        ("Fight: leaving while one waits", "Softlock. One waits at the fight, then remove the other one in the pause menu. Whoever waited should be able to move and fight.", () => Fight("Greymoor_04", "left3", "")),
        ("Paying: dead while paying", "Softlock. Pay at the machine and click Down meanwhile. The other one should be able to use it.", () => Fight("Coral_02", "right1", "")),
        ("Bench: resting while the other one is hurt", "Whoever rests stays seated. The other one can pause, open the inventory and use doors.", () => Go("Bone_04", "left1")),
        ("Garmond: talking while the other one is hurt", "Softlock. Talk to Garmond and click Hurt for the other one before the last page. Changes your save.", () => Fight("Dust_05", "right1", "+garmondInDust05;garmondSeenInDust05;visitedCitadel;blackThreadWorld")),
        ("Lift: called with somebody inside", "One rides up and stays inside, the other one steps on the plate below: they shouldn't be carried along.", () => Go("Shellwood_02", "right1")),
        ("Moving platforms: one gets off", "Both on a platform, one jumps off: they shouldn't move with it any more.", () => Go("Under_02", "left1")),
        ("Raised platforms", "Raise one with both on it. It comes down for whoever is lowest.", () => Go("Memory_Silk_Heart_LaceTower", "door_wakeOnGround")),
        ("Small platforms", "Everybody can stand on them and jump through from below.", () => Go("Bone_East_09", "left2")),
        ("Plates: one hops off", "Both on a plate, one hops off: it stays pressed.", () => Go("Bone_16", "right1")),
        ("Weaver lift", "One steps on, the other one joins, the first one leaves: it takes whoever is on the plate.", () => Go("Weave_02", "left2")),
        ("Grinder", "Get caught: it should start again afterwards.", () => Go("Under_23", "right1")),
        ("Cog on a rail", "Die against it with one mask: it should go on moving.", () => Go("Cog_04", "left2")),
        ("Lava challenge", "Teleport or remove somebody who has fallen in: the lava should go on rising.", () => Go("Bone_East_LavaChallenge", "left1")),
        ("Mite Trap: the wrong one is caught", "One stands beside it, the other one steps in: it holds whoever stepped in.", () => Fight("Greymoor_16", "left1", "blackThreadWorld")),
        ("Song: played beside somebody idle", "One stands on the thread, the other one plays further away: it answers whoever plays.", () => Go("Dust_11", "bot1")),
        ("Spa", "Both hurt, both in the water: both are healed.", () => Go("Song_10", "left1")),
        ("Thread spinner", "Its silk goes to whoever strikes it.", () => Fight("Song_03", "bot1", "")),
        ("Blue health", "The blue mask goes to whoever kills the flyer from the cocoon.", () => Fight("Crawl_03", "left1", "+blackThreadWorld")),
        ("Maggots and water", "The waterfall washes everybody in it.", () => Go("Hang_01", "right1")),
        ("Race", "Only the racer's rings count, not those the other one runs through.", () => Go("Sprintmaster_Cave", "left1")),
        ("Music and sounds of places", "Both go in, both come out, one after the other: the music ends when the last one leaves.", () => Go("Greymoor_03", "left1")),
        ("Boss walls: somebody outside", "One starts the fight, the other one stays at the edge: they are fetched before the walls shut. Changes your save.", () => Fight("Clover_19", "left1", "defeatedWhiteCloverstag;encounteredWhiteCloverstag")),
    };

    /// Name, room, entrance, and what the save has to say so that they are there: a field to clear, +a field to set, q: a quest
    /// to take on, or c: one to have done. Without a room it is a heading.
    private static readonly (string Name, string Scene, string Gate, string Save)[] bosses = {
        ("Act 1", null, null, null),
        ("Moss Mother", "Tut_03", "top1", "defeatedMossMother;encounteredMossMother;blackThreadWorld"),
        ("Bell Beast", "Bone_05", "left1", "defeatedBellBeast;encounteredBellBeast"),
        ("Skull Tyrant", "Bone_15", "bot1", "skullKingDefeated;skullKingDefeatedBlackThreaded;skullKingKilled;skullKingAwake"),
        ("Skull Tyrant in Bone Bottom", "Bonetown", "right2", "skullKingKilled;skullKingInvaded;+skullKingWillInvade;blackThreadWorld"),
        ("Lace, Deep Docks", "Bone_East_12", "bot1", "defeatedLace1;encounteredLace1;encounteredLace1Grotto;laceLeftDocks;visitedCitadel"),
        ("Fourth Chorus", "Bone_East_08", "right1", "defeatedSongGolem;encounteredSongGolem;+hasBrolly"),
        ("Signis and Gron", "Dock_09", "left1", "defeatedDockForemen;encounteredDockForemen"),
        ("Savage Beastfly", "Ant_19", "left1", "defeatedBoneFlyerGiant"),
        ("Savage Beastfly, Far Fields", "Bone_East_08", "right1", "defeatedBoneFlyerGiantGolemScene;+defeatedSongGolem;q:Beastfly Hunt"),
        ("Moorwing", "Greymoor_08", "top1", "defeatedVampireGnatBoss;encounteredVampireGnatBoss;visitedBellhart;visitedCitadel"),
        ("Widow", "Belltown_Shrine", "right1", "spinnerDefeated;encounteredSpinner;blackThreadWorld"),
        ("Sister Splinter", "Shellwood_18", "left1", "defeatedSplinterQueen;encounteredSplinterQueen"),
        ("Moss Mothers", "Weave_03", "right1", "defeatedMossEvolver"),
        ("Great Conchflies", "Coral_11", "left1", "defeatedCoralDrillers;encounteredCoralDrillers;blackThreadWorld"),
        ("Phantom", "Organ_01", "left1", "defeatedPhantom;encounteredPhantom"),
        ("Last Judge", "Coral_Judge_Arena", "left1", "defeatedLastJudge;encounteredLastJudge;blackThreadWorld;visitedCitadel"),
        ("Act 2", null, null, null),
        ("Cogwork Dancers", "Cog_Dancers", "left1", "defeatedCogworkDancers;encounteredCogworkDancers;blackThreadWorld"),
        ("Trobbio", "Library_13", "left1", "defeatedTrobbio;encounteredTrobbio;blackThreadWorld"),
        ("The Unravelled", "Ward_02", "top1", "wardBossDefeated;wardBossEncountered;+wardBossHatchOpened;+collectedWardBossKey"),
        ("Second Sentinel", "Hang_17b", "left1", "defeatedSongChevalierBoss;encounteredSongChevalierBoss;blackThreadWorld"),
        ("High Halls gauntlet", "Hang_04", "left1", "hang04Battle;blackThreadWorld"),
        ("Lace, the Cradle", "Song_Tower_01", "right1", "defeatedLaceTower;encounteredLaceTower;blackThreadWorld"),
        ("Grand Mother Silk", "Cradle_03", "left2", "encounteredSilk;blackThreadWorld"),
        ("First Sinner", "Slab_10b", "left1", "defeatedFirstWeaver;encounteredFirstWeaver;hasSilkBomb"),
        ("Broodmother", "Slab_16b", "left1", "defeatedBroodMother"),
        ("Disgraced Chef Lugoli", "Dust_Chef", "left1", "defeatedRoachkeeperChef"),
        ("Father of the Flame", "Belltown_08", "right1", "defeatedWispPyreEffigy"),
        ("Groal the Great", "Shadow_18", "left1", "DefeatedSwampShaman"),
        ("Raging Conchfly", "Coral_27", "left1", "defeatedCoralDrillerSolo;encounteredCoralDrillerSolo"),
        ("Voltvyrm", "Coral_29", "left1", "defeatedZapCoreEnemy"),
        ("Crawfather", "Room_CrowCourt_02", "top1", "defeatedCrowCourt;encounteredCrowCourt"),
        ("Act 3", null, null, null),
        ("Bell Eater", "Bellway_Centipede_Arena", "top1", "+blackThreadWorld"),
        ("Nyleth", "Shellwood_11b_Memory", "door_wakeInMemory", "defeatedFlowerQueen;encounteredFlowerQueen;+blackThreadWorld"),
        ("Shrine Guardian Seth", "Shellwood_22", "right1", "defeatedSeth;encounteredSeth;+blackThreadWorld"),
        ("Skarrsinger Karmelita", "Memory_Ant_Queen", "door_wakeInMemory", "defeatedAntQueen;+blackThreadWorld"),
        ("Crust King Khann", "Memory_Coral_Tower", "door_wakeInMemory", "defeatedCoralKing;encounteredCoralKing;+blackThreadWorld"),
        ("Clover Dancers", "Clover_10", "left1", "defeatedCloverDancers;encounteredCloverDancers;+blackThreadWorld"),
        ("Palestag", "Clover_19", "left1", "defeatedWhiteCloverstag;encounteredWhiteCloverstag;+blackThreadWorld"),
        ("Gurr the Outcast", "Bone_East_18b", "left1", "defeatedAntTrapper;encounteredAntTrapper;+blackThreadWorld;q:Ant Trapper"),
        ("Pinstress", "Peak_07", "top1", "+blackThreadWorld;q:Pinstress Battle"),
        ("Shakra", "Greymoor_08", "left2", "+defeatedVampireGnatBoss;blackThreadWorld;c:Shakra Final Quest"),
        ("Tormented Trobbio", "Library_13", "left1", "defeatedTormentedTrobbio;encounteredTormentedTrobbio;+defeatedTrobbio;+blackThreadWorld;q:Tormented Trobbio"),
        ("Watcher at the Edge", "Coral_39", "right1", "defeatedGreyWarrior;+blackThreadWorld"),
        ("Lost Garmond", "Coral_33", "right1", "garmondBlackThreadDefeated;+blackThreadWorld;q:Garmond Black Threaded"),
        ("Plasmified Zango", "Crawl_10", "right1", "BlueAssistantEnemyEncountered;+blackThreadWorld"),
        ("Summoned Saviour", "Bone_Steel_Servant", "right1", "EncounteredSummonedSaviour;+blackThreadWorld;q:Steel Sentinel"),
        ("Lost Lace", "Abyss_Cocoon", "door_entry", "EncounteredLostLace;+blackThreadWorld"),
        ("Sea of Sorrow", null, null, null),
        ("Pirates at the shore", "Bay_01", "left1", "defeatedBayTownAssault;+UnlockedBaySubmersible;+completedMemory_seafarer"),
        ("Pirate boss, Treasure Island", "Bay_Treasure_Island", "door_arrive", "upgradedSeafarerCrest;bayPirateBossFinalEncountered"),
        ("Blue Angel", "Bay_Cave_10", "left1", "defeatedBlueAngel;encounteredBlueAngel"),
        ("Kelp pirates", "Bay_Cave_11", "left1", "defeatedKelpPirateCrew;encounteredKelpPirateCrew"),
        ("Pirate hulk, fort", "Bay_Fort_08", "left1", "bayFort08_battleCompleted"),
        ("Pirate hulk, armada", "Bay_Armada", "bot1", ""),
        ("Huge gull", "Bay_Island_Pillars", "door_fastTravelExit", "defeatedBayGull;q:Giant Gull Hunt"),
        ("Blue whale", "Bay_Island_Basement", "left2", "blueWhale_encountered;BaySubmersibleDidFirstTravel"),
    };

    private void Update() {
        Input.eatKeyPressOnTextFieldFocus = false; // or F1 would do nothing while a room is searched
        if (Input.GetKeyDown(KeyCode.F1)) Open(!open);
    }

    /// The game locks the cursor in the middle of the screen every frame while playing. Undoing that afterwards is
    /// too late: the pointer keeps jumping back there. So the game itself is told to leave it free.
    [HarmonyLib.HarmonyPatch(typeof(InputHandler), "SetCursorEnabled")]
    private static class CursorPatch {
        private static void Prefix(ref bool isEnabled) => isEnabled |= open;
    }

    /// While it is open nothing typed or clicked reaches the Hornets.
    private void Open(bool on) {
        open = on; InputManager.Enabled = !on;
        if (rooms != null || !on) return;
        rooms = SceneTeleportMap.GetTeleportMap().Where(p => p.Value.TransitionGates.Count > 0).ToDictionary(p => p.Key, p => p.Value);
        areas = rooms.Values.Select(r => r.MapZone.ToString()).Distinct().OrderBy(z => Enum.TryParse(z, out MapZone m) && Array.IndexOf(order, m) is >= 0 and var k ? k : order.Length).ThenBy(z => z, StringComparer.Ordinal).ToList();
    }

    private void OnDestroy() { if (open) InputManager.Enabled = true; }

    private void OnGUI() {
        if (!open) return;
        Paint.Make();
        box ??= new GUIStyle { border = new RectOffset(9, 9, 9, 9) }; box.normal.background = Paint.Panel;
        hint ??= new GUIStyle(Paint.Small) { alignment = TextAnchor.MiddleLeft };
        float u = Screen.height / 1080f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(u, u, 1f)); GUI.depth = -1000;
        var all = new Rect((Screen.width / u - W) / 2f, 40f, W, H);
        GUI.Box(all, "", box);
        GUILayout.BeginArea(new Rect(all.x + 24f, all.y + 20f, Side - 24f, H - 40f)); Sidebar(); GUILayout.EndArea();
        GUI.color = new Color(1f, 1f, 1f, 0.15f); GUI.DrawTexture(new Rect(all.x + Side + 18f, all.y + 24f, 1f, H - 48f), Texture2D.whiteTexture); GUI.color = Color.white;
        GUILayout.BeginArea(new Rect(all.x + Side + 40f, all.y + 20f, Wide, H - 40f)); Content(); GUILayout.EndArea();
        if ((Event.current.isMouse || Event.current.isScrollWheel) && all.Contains(Event.current.mousePosition)) Event.current.Use();
    }

    private static bool Button(string text, GUIStyle style, float width) => GUILayout.Button(text, style, GUILayout.Width(width), GUILayout.Height(34f));

    private void Sidebar() {
        GUILayout.Label("Debug", Paint.Title, GUILayout.Height(44f));
        GUILayout.Label("F1 closes the menu.", Paint.Small, GUILayout.Height(30f));
        GUI.enabled = Ready;
        GUILayout.Label("Everybody", Paint.Head, GUILayout.Height(40f));
        if (Button("Heal and fill silk", Paint.Button, Side - 30f)) Heal();
        if (Button("Reload room", Paint.Button, Side - 30f)) Go(gm.sceneName, gm.entryGateName);
        foreach (var s in Coop.Slots) {
            GUILayout.Label(Launch.Name(s.Id), Paint.Head, GUILayout.Height(40f));
            GUILayout.BeginHorizontal();
            if (Button("Down", Paint.Button, (Side - 40f) / 3f)) Down(s);
            if (Button("One mask", Paint.Button, (Side - 40f) / 3f)) Health(s, 1);
            if (Button("Hurt", Paint.Button, (Side - 40f) / 3f)) Routing.RunFor(s, () => { s.Hero.cState.invulnerable = false; s.Hero.TakeDamage(null, CollisionSide.left, 1, HazardType.ENEMY); });
            GUILayout.EndHorizontal();
        }
        GUI.enabled = true;
        GUILayout.Label("Now", Paint.Head, GUILayout.Height(40f));
        GUILayout.Label("Room: " + (gm == null ? "-" : gm.sceneName), Paint.Text, GUILayout.Height(26f));
        GUILayout.Label(Ready ? status : "Start a game and wait until you can move.", Paint.Small, GUILayout.Height(60f));
    }

    private void Content() {
        GUILayout.BeginHorizontal(GUILayout.Height(44f));
        var pages = new[] { "Rooms", "Bosses", "Test places", "Abilities", "Equipment" };
        for (int i = 0; i < pages.Length; i++) if (GUILayout.Button(pages[i], i == page ? Paint.Lit : Paint.Button, GUILayout.Width(Wide / pages.Length - 4f), GUILayout.Height(40f))) { page = i; GUI.FocusControl(null); }
        GUILayout.EndHorizontal();
        GUILayout.Space(10f);
        GUI.enabled = Ready;
        if (page == 0) RoomPage(); else if (page == 1) BossPage(); else if (page == 2) TestPage(); else if (page == 3) AbilityPage(); else if (Coop.ById(wearer) is { } w) Coop.As(w, EquipmentPage); else wearer = 0;
        GUI.enabled = true;
    }

    private void RoomPage() {
        GUI.SetNextControlName("search");
        search = GUILayout.TextField(search, 40, Paint.Field, GUILayout.Width(Wide), GUILayout.Height(38f));
        if (search == "" && GUI.GetNameOfFocusedControl() != "search") GUI.Label(GUILayoutUtility.GetLastRect(), "   Search all rooms", hint);
        GUILayout.Label("Click on an entrance to go there.", Paint.Small, GUILayout.Height(26f));
        GUILayout.BeginHorizontal();
        zones = GUILayout.BeginScrollView(zones, GUILayout.Width(270f));
        if (Button("Everywhere", area == null ? Paint.Lit : Paint.Button, 245f)) { area = null; found = Vector2.zero; }
        foreach (var a in areas) { GUILayout.Space(4f); if (Button(AreaName(a), area == a ? Paint.Lit : Paint.Button, 245f)) { area = a; search = ""; found = Vector2.zero; GUI.FocusControl(null); } }
        GUILayout.EndScrollView();
        GUILayout.Space(10f);
        found = GUILayout.BeginScrollView(found);
        var want = search.Trim().Replace(' ', '_');
        var list = rooms.Where(r => (want != "" || area == null || r.Value.MapZone.ToString() == area) && r.Key.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(r => r.Key, StringComparer.Ordinal).ToList();
        if (list.Count == 0) GUILayout.Label("No room is called that.", Paint.Small);
        foreach (var r in list.Take(60)) {
            GUILayout.Label(r.Key.Replace('_', ' '), Paint.Text, GUILayout.Height(30f));
            var gates = r.Value.TransitionGates;
            for (int i = 0; i < gates.Count; i += 4) {
                GUILayout.BeginHorizontal(GUILayout.Height(38f));
                foreach (var gate in gates.Skip(i).Take(4)) { if (Button(Gate(gate), Paint.Button, 125f)) Go(r.Key, gate); GUILayout.Space(4f); }
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(8f);
        }
        if (list.Count > 60) GUILayout.Label($"{list.Count - 60} more: type more letters.", Paint.Small);
        GUILayout.EndScrollView();
        GUILayout.EndHorizontal();
    }

    private void TestPage() {
        tests = GUILayout.BeginScrollView(tests);
        foreach (var (title, text, go) in Places) {
            if (Button(title, Paint.Button, Wide - 30f)) go();
            GUILayout.Label(text, Paint.Small, GUILayout.Width(Wide - 30f));
            GUILayout.Space(10f);
        }
        GUILayout.EndScrollView();
    }

    private void BossPage() {
        GUILayout.Label("The save is changed so that they are there again: use one you don't need.", Paint.Small, GUILayout.Height(26f));
        if (!Ready) return;
        bool late = PlayerData.instance.blackThreadWorld;
        if (Button(late ? "The world of act 3: on" : "The world of act 3: off", late ? Paint.Lit : Paint.Button, 260f)) PlayerData.instance.blackThreadWorld = !late;
        fights = GUILayout.BeginScrollView(fights);
        for (int i = 0; i < bosses.Length;) {
            GUILayout.Label(bosses[i++].Name, Paint.Head, GUILayout.Height(40f));
            var group = bosses.Skip(i).TakeWhile(b => b.Scene != null).ToList(); i += group.Count;
            Grid(group, 3, b => b.Name, _ => Paint.Button, b => Fight(b.Scene, b.Gate, b.Save));
        }
        GUILayout.EndScrollView();
    }

    private void AbilityPage() {
        GUILayout.Label("Click to give or take away. This is saved with your game, like finding them.", Paint.Small, GUILayout.Height(30f));
        if (!Ready) return; // there is no save to look at yet
        for (int i = 0; i < abilities.Length; i += 4) {
            GUILayout.BeginHorizontal(GUILayout.Height(38f));
            foreach (var (name, field) in abilities.Skip(i).Take(4)) {
                bool has = PlayerData.instance.GetBool(field);
                if (Button(name, has ? Paint.Lit : Paint.Button, Wide / 4f - 5f)) PlayerData.instance.SetBool(field, !has);
                GUILayout.Space(4f);
            }
            GUILayout.EndHorizontal();
        }
        GUILayout.Space(10f);
        GUILayout.BeginHorizontal();
        if (Button("All of them", Paint.Button, 150f)) All(true);
        GUILayout.Space(4f);
        if (Button("None", Paint.Button, 150f)) All(false);
        GUILayout.EndHorizontal();
    }

    // ---- equipment ------------------------------------------------------------------------------------------------

    private static void Health(Slot s, int n) {
        if (!s.Alive) return;
        int now = s.Health; n = Mathf.Clamp(n, 1, PlayerData.instance.CurrentMaxHealth);
        Coop.As(s, () => { if (n > now) s.Hero.AddHealth(n - now); else if (n < now) s.Hero.TakeHealth(now - n); });
    }
    private static void Silk(Slot s, int by) { if (s.Alive) Coop.As(s, () => { if (by > 0) s.Hero.AddSilk(by, false); else s.Hero.TakeSilk(-by); }); }
    private static void Masks(int n) {
        PlayerData.instance.maxHealth = PlayerData.instance.maxHealthBase = n = Mathf.Clamp(n, 1, 10);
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
    private static void Spool(int n) {
        PlayerData.instance.silkMax = Mathf.Clamp(n, 9, 18);
        if (PlayerData.instance.IsSilkSpoolBroken) { PlayerData.instance.IsSilkSpoolBroken = false; EventRegister.SendEvent(EventRegisterEvents.SpoolUnbroken); }
        foreach (var s in Coop.Slots) {
            var spool = Panel.Of(s)?.spool ?? (s.Index == 0 ? GameCameras.instance.silkSpool : null);
            if (spool != null) Routing.RunFor(s, () => { spool.DrawSpool(); spool.RefreshSilk(); });
        }
        Heal();
    }

    // ---- things ------------------------------------------------------------------------------------------------------

    private IEnumerable<ToolItem> Tools(ToolItemType type) => ToolItemManager.GetAllTools().Where(t => t != null && t.Type == type);
    private void Toggle(ToolItem t) {
        if (t.IsEquipped) { ToolItemManager.UnequipTool(t); ToolItemManager.SendEquippedChangedEvent(true); return; }
        Own(t);
        var crest = ToolItemManager.GetCrestByName(PlayerData.instance.CurrentCrestID);
        if (crest == null || !crest.Slots.Any(s => s.Type == t.Type)) { status = ("This crest has no place for " + t.DisplayName); return; }
        ToolItemManager.AutoEquip(t);
        ToolItemManager.SendEquippedChangedEvent(true);
    }
    private void Own(ToolItem t) { if (!t.IsUnlockedNotHidden) t.Unlock(null, ToolItem.PopupFlags.None); }
    private void Wear(ToolCrest c) { c.Unlock(); ToolItemManager.SetEquippedCrest(c.name); ToolItemManager.SendEquippedChangedEvent(true); }
    private void OwnAll() {
        foreach (var t in ToolItemManager.GetAllTools().ToList()) if (t != null) Own(t);
        foreach (var c in ToolItemManager.GetAllCrests()) if (!c.IsHidden) c.Unlock();
        status = ("You have all tools and crests");
    }
    private void TakeOffAll() {
        var c = ToolItemManager.GetCrestByName(PlayerData.instance.CurrentCrestID); if (c == null) return;
        ToolItemManager.SetEquippedTools(c.name, c.Slots.Select(_ => "").ToList());
        ToolItemManager.SendEquippedChangedEvent(true);
    }

    private void Count(string name, int now, string shown, Action<int> set, int step = 1) {
        GUILayout.BeginHorizontal(GUILayout.Height(38f));
        GUILayout.Label(name, Paint.Text, GUILayout.Width(190f), GUILayout.Height(34f));
        if (Button("-", Paint.Button, 44f)) set(now - step);
        GUILayout.Label(shown, Paint.Middle, GUILayout.Width(90f), GUILayout.Height(34f));
        if (Button("+", Paint.Button, 44f)) set(now + step);
        GUILayout.EndHorizontal();
    }

    private void Grid<T>(IEnumerable<T> all, int columns, Func<T, string> name, Func<T, GUIStyle> style, Action<T> what) {
        var list = all.ToList();
        for (int i = 0; i < list.Count; i += columns) {
            GUILayout.BeginHorizontal(GUILayout.Height(38f));
            foreach (var t in list.Skip(i).Take(columns)) { if (Button(name(t), style(t), (Wide - 20f) / columns - 5f)) what(t); GUILayout.Space(4f); }
            GUILayout.EndHorizontal();
        }
    }

    private int wearer; // whose equipment the page shows
    private void EquipmentPage() {
        if (!Ready) return;
        var d = PlayerData.instance;
        GUILayout.Label("This is saved with your game. Grey: not found yet, you get it with the click.", Paint.Small, GUILayout.Height(30f));
        if (Loadout.On) Grid(Coop.Slots, 4, s => "Player " + (s.Id + 1), s => s.Id == wearer ? Paint.Lit : Paint.Button, s => wearer = s.Id);
        equipment = GUILayout.BeginScrollView(equipment);
        Count("Masks", d.maxHealth, d.maxHealth.ToString(), Masks);
        Count("Silk spool", d.CurrentSilkMaxBasic, d.CurrentSilkMaxBasic.ToString(), Spool);
        Count("Needle", d.nailUpgrades, (d.nailUpgrades + 1) + " of 5", n => d.nailUpgrades = Mathf.Clamp(n, 0, 4));
        Count("Rosaries", d.geo, d.geo.ToString(), n => { var h = HeroController.instance; if (n > d.geo) h.AddGeo(n - d.geo); else h.TakeGeo(d.geo - Math.Max(0, n)); }, 100);
        GUILayout.Label("Crest", Paint.Head, GUILayout.Height(40f));
        Grid(ToolItemManager.GetAllCrests().Where(c => !c.IsHidden), 5, c => c.name.Contains("_v") ? c.DisplayName + " " + c.name.Substring(c.name.Length - 1) : c.DisplayName.ToString(), c => c.name == d.CurrentCrestID ? Paint.Lit : Paint.Button, Wear);
        GUILayout.BeginHorizontal(GUILayout.Height(44f));
        if (Button("Get all tools and crests", Paint.Button, 240f)) OwnAll();
        GUILayout.Space(4f);
        if (Button("Take all tools off", Paint.Button, 200f)) TakeOffAll();
        GUILayout.EndHorizontal();
        foreach (var (type, title) in new[] { (ToolItemType.Skill, "Silk skills"), (ToolItemType.Red, "Red tools"), (ToolItemType.Blue, "Blue tools"), (ToolItemType.Yellow, "Yellow tools") }) {
            GUILayout.Label(title, Paint.Head, GUILayout.Height(40f));
            Grid(Tools(type), 3, t => t.DisplayName.ToString() + (t.name.StartsWith("WebShot ") ? " (" + t.name.Substring(8) + ")" : ""), t => t.IsEquipped ? Paint.Lit : t.IsUnlockedNotHidden ? Paint.Button : Paint.Faint, Toggle);
        }
        GUILayout.EndScrollView();
    }

    private static string AreaName(string zone) => Enum.TryParse(zone, out MapZone z) && names.TryGetValue(z, out var n) ? n : Nice(zone);

    private static string Nice(string zone) => zone == "NONE" ? "Other rooms" : string.Join(" ", zone.ToLowerInvariant().Split('_').Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1)));

    private static string Gate(string g) {
        foreach (var (a, b) in new[] { ("left", "Left "), ("right", "Right "), ("top", "Top "), ("bot", "Bottom ") }) if (g.StartsWith(a) && g.Length <= a.Length + 2) return b + g.Substring(a.Length);
        return g.Replace("door_", "").Replace("door", "Door ");
    }

    private void Go(string scene, string gate) {
        if (!Ready) return;
        // Nobody stays behind, down or at an exit.
        if (Coop.Slots.Find(s => s.State == Presence.Active) is { } up) foreach (var s in Coop.Slots) if (s.State is Presence.Dead or Presence.Waiting) Rules.Appear(s, up.Hero.transform.position);
        // Whoever leaves swimming arrives swimming, also on dry land.
        foreach (var s in Coop.Slots) if (s.Alive) Coop.As(s, () => s.Hero.GetComponent<HeroWaterController>().ExitWaterRegionIfInside());
        status = scene + " by " + gate; Plugin.Log.LogInfo("Debug: to " + status);
        Open(false);
        gm.BeginSceneTransition(new GameManager.SceneLoadInfo { SceneName = scene, EntryGateName = gate, HeroLeaveDirection = GatePosition.unknown, WaitForSceneTransitionCameraFade = true, Visualization = GameManager.SceneLoadVisualizations.Default });
    }

    /// There as if for the first time: the save says what it has to, and the room has forgotten what was done in it.
    private void Fight(string scene, string gate, string save) {
        if (!Ready) return;
        var d = PlayerData.instance;
        foreach (var x in save.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) {
            if (x.StartsWith("q:")) QuestManager.GetQuest(x.Substring(2))?.BeginQuest(null, false);
            else if (x.StartsWith("c:")) QuestManager.GetQuest(x.Substring(2))?.SilentlyComplete();
            else d.SetBool(x.TrimStart('+'), x[0] == '+');
        }
        Go(scene, gate); StartCoroutine(Forget(scene));
    }

    /// The room we leave still writes down its state, and that can be the same one: so until the new one is loaded.
    private static IEnumerator Forget(string scene) {
        bool there = false;
        void Loaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode _) => there |= s.name == scene;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += Loaded;
        for (float t = 0f; !there && t < 30f; t += Time.unscaledDeltaTime) {
            foreach (var name in SceneData.instance.persistentBools.scenes.Keys.Where(k => k == scene || k.StartsWith(scene + "_boss")).ToList()) SceneData.instance.persistentBools.scenes.Remove(name);
            yield return null;
        }
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Loaded;
    }

    private static readonly (string Name, string Field)[] abilities = {
        ("Swift Step", "hasDash"), ("Drifter's Cloak", "hasBrolly"), ("Cling Grip", "hasWalljump"), ("Clawline", "hasHarpoonDash"), ("Faydown Cloak", "hasDoubleJump"),
        ("Silk Soar", "hasSuperJump"), ("Needle Strike", "hasChargeSlash"), ("Needolin", "hasNeedolin"), ("Beastling Call", "UnlockedFastTravelTeleport"), ("Elegy of the Deep", "hasNeedolinMemoryPowerup") };

    private static void All(bool on) { foreach (var a in abilities) PlayerData.instance.SetBool(a.Field, on); }

    private static void Heal() {
        foreach (var s in Coop.Slots) if (s.Alive) Routing.RunFor(s, () => { s.Hero.MaxHealth(); s.Hero.AddSilk(PlayerData.instance.CurrentSilkMax, false); });
    }

    private static void Down(Slot s) { if (s.Alive && Rules.DiesAlone(s)) s.Hero.StartCoroutine(Rules.DieAlone(s)); }

    /// With `trap` the game is over after a few seconds, and whoever turns round for the talk after it goes down meanwhile.
    private IEnumerator Raft(bool trap) {
        Go("Bay_Open_Sea", "door_startGame");
        if (!trap) yield break;
        PlayMakerFSM game = null;
        for (float t = 0f; t < 120f; t += Time.unscaledDeltaTime) {
            if (game == null) game = PlayMakerFSM.FsmList.Find(f => f != null && f.name == "Catching Game Control" && f.FsmName == "Game Control");
            else if (game.ActiveStateName == "Game In Progress") { var left = game.FsmVariables.FindFsmFloat("Game Timer"); if (left.Value > 4f) left.Value = 4f; }
            else if (game.ActiveStateName == "Take Control Dlg" && Coop.Slots.Find(s => s.Talker != null && s.Hero.animCtrl.animator.IsPlaying("TurnWalk")) is { } s) {
                Down(s); Plugin.Log.LogInfo($"Debug: player {s.Id + 1} went down while turning"); yield break;
            }
            yield return null;
        }
    }

    private IEnumerator Sub() {
        PlayerData.instance.UnlockedBaySubmersible = true;
        Go("Bay_Submersible", "top1");
        for (float t = 0f; t < 30f && !(gm.sceneName == "Bay_Submersible" && Ready); t += Time.unscaledDeltaTime) yield return null;
        // Every destination on its map.
        foreach (var m in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            for (var t = m.GetType(); t != null; t = t.BaseType)
                if (t.Name.StartsWith("FastTravelMapButtonBase") && HarmonyLib.AccessTools.Field(t, "playerDataBool")?.GetValue(m) is string { Length: > 0 } known) PlayerData.instance.SetBool(known, true);
    }
}
/// The colours and shapes of the menu.
internal static class Paint {
    public static readonly Color Ink = new(0.93f, 0.9f, 0.86f), Dim = new(0.93f, 0.9f, 0.86f, 0.55f), Red = new(0.78f, 0.2f, 0.22f), Bright = new(1f, 0.55f, 0.52f);
    public static Texture2D Dot, Panel;
    public static GUIStyle Title, Head, Text, Small, Button, Lit, Faint, Cap, Row, Field, Middle;
    private static bool made;

    /// Rounded corners of 8, stretched in between.
    private static Texture2D Box(Color fill, Color edge, int r = 8) {
        int n = 2 * r + 4; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) {
            float dx = Mathf.Max(r - x - 0.5f, x + 0.5f - (n - r), 0f), dy = Mathf.Max(r - y - 0.5f, y + 0.5f - (n - r), 0f), d = Mathf.Sqrt(dx * dx + dy * dy);
            var c = Color.Lerp(fill, edge, Mathf.Clamp01(Mathf.Max(d, r - Mathf.Min(Mathf.Min(x, n - 1 - x), Mathf.Min(y, n - 1 - y))) - (r - 1.5f)));
            c.a *= Mathf.Clamp01(r - d + 0.5f); t.SetPixel(x, y, c);
        }
        t.Apply(); return t;
    }

    public static void Make() {
        if (made && Dot != null) return;
        made = true;
        Font Find(string n) => Resources.FindObjectsOfTypeAll<Font>().FirstOrDefault(f => f.name == n);
        var serif = Find("TrajanPro-Bold"); var plain = Find("ARIAL");
        Panel = Box(new Color(0.055f, 0.045f, 0.06f, 0.94f), new Color(0.45f, 0.38f, 0.36f, 0.9f));
        Dot = Box(new Color(1f, 1f, 1f, 1f), new Color(1f, 1f, 1f, 1f), 16);
        var no = new Color(0, 0, 0, 0); var line = new Color(1f, 1f, 1f, 0.16f);
        Texture2D rest = Box(new Color(1f, 1f, 1f, 0.07f), line), over = Box(new Color(1f, 1f, 1f, 0.16f), new Color(1f, 1f, 1f, 0.4f)), lit = Box(new Color(0.55f, 0.13f, 0.15f, 1f), new Color(0.95f, 0.5f, 0.48f, 0.9f)), litOver = Box(new Color(0.66f, 0.18f, 0.2f, 1f), new Color(1f, 0.7f, 0.68f, 1f)), none = Box(no, no), cap = Box(new Color(0.17f, 0.15f, 0.17f, 1f), new Color(1f, 1f, 1f, 0.35f));
        GUIStyle Style(Font f, int size, Color c, TextAnchor at, Texture2D back = null, Texture2D hover = null) {
            var s = new GUIStyle { font = f, fontSize = size, alignment = at, border = new RectOffset(9, 9, 9, 9), clipping = TextClipping.Clip };
            s.normal.textColor = s.hover.textColor = s.active.textColor = s.focused.textColor = c;
            s.normal.background = back; s.hover.background = s.active.background = s.focused.background = hover != null ? hover : back;
            return s;
        }
        Title = Style(serif, 30, Ink, TextAnchor.MiddleLeft); Head = Style(serif, 18, Bright, TextAnchor.LowerLeft);
        Text = Style(plain, 17, Ink, TextAnchor.MiddleLeft); Small = Style(plain, 15, Dim, TextAnchor.UpperLeft); Small.wordWrap = true; Middle = Style(plain, 17, Ink, TextAnchor.MiddleCenter);
        Button = Style(plain, 16, Ink, TextAnchor.MiddleCenter, rest, over); Button.padding = new RectOffset(8, 8, 0, 0);
        Faint = new GUIStyle(Button); Faint.normal.textColor = Dim;
        Lit = Style(plain, 16, Color.white, TextAnchor.MiddleCenter, lit, litOver); Lit.padding = Button.padding;
        Cap = Style(plain, 15, Ink, TextAnchor.MiddleCenter, cap); Row = Style(plain, 17, Ink, TextAnchor.MiddleLeft, none, over);
        Field = Style(plain, 18, Ink, TextAnchor.MiddleLeft, rest, over); Field.padding = new RectOffset(12, 12, 0, 0);
    }
}
#endif
