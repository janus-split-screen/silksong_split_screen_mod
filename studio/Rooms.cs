using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GlobalEnums;
using SplitScreen;
using UnityEngine;

namespace SplitScreenStudio;

public class Room { public string Name, Area; public List<string> Gates; }

/// A place to come back to: the room, and where everybody stood.
public class Spot {
    public string Room, Gate; public readonly List<(Vector2 At, bool Right)> Stood = new();
    public override string ToString() => string.Join("\t", new[] { Room, Gate }.Concat(Stood.Select(s => FormattableString.Invariant($"{s.At.x:0.###} {s.At.y:0.###} {(s.Right ? 1 : 0)}"))));
    public static Spot Read(string line) {
        var w = line.Split('\t'); if (w.Length < 3) return null;
        var s = new Spot { Room = w[0], Gate = w[1] }; var c = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var p in w.Skip(2)) { var n = p.Split(' '); s.Stood.Add((new Vector2(float.Parse(n[0], c), float.Parse(n[1], c)), n[2] == "1")); }
        return s;
    }
}

/// A boss, and what has to be forgotten for them to be there again. At: where to stand, and whether to look right, for
/// arenas that are locked from outside until the story has opened them. Met: what has to have happened, or they stay away.
public class Fight { public string Name, Room, Gate; public string[] Forget, Met; public (float X, float Y, bool Right)? At; }

public static class Rooms {
    public static readonly List<Room> All = new(); public static readonly List<string> Areas = new();
    public static readonly List<Spot> Spots = new(); public static Spot Marked;
    public static bool Fresh = true; public static bool Busy { get; private set; }
    private static string file => Path.Combine(Recorder.Folder, "spots.txt");

    private static readonly Dictionary<MapZone, string> names = new() {
        [MapZone.MOSS_CAVE] = "Moss Grotto", [MapZone.BONETOWN] = "Bone Bottom", [MapZone.PATH_OF_BONE] = "The Marrow", [MapZone.MOSSTOWN] = "Mosshome",
        [MapZone.DOCKS] = "Deep Docks", [MapZone.WILDS] = "Far Fields", [MapZone.HUNTERS_NEST] = "Hunter's March", [MapZone.GREYMOOR] = "Greymoor",
        [MapZone.BELLTOWN] = "Bellhart", [MapZone.SHELLWOOD_THICKET] = "Shellwood", [MapZone.CRAWLSPACE] = "Wormways", [MapZone.DUSTPENS] = "Sinner's Road, Bilewater",
        [MapZone.DUST_MAZE] = "The Mist", [MapZone.SWAMP] = "Bilewater", [MapZone.AQUEDUCT] = "Putrified Ducts", [MapZone.JUDGE_STEPS] = "Blasted Steps",
        [MapZone.CORAL_CAVERNS] = "Sands of Karak", [MapZone.RED_CORAL_GORGE] = "Red Coral Gorge", [MapZone.PEAK] = "Mount Fay", [MapZone.THE_SLAB] = "The Slab",
        [MapZone.CITY_OF_SONG] = "Choral Chambers, Memorium", [MapZone.UNDERSTORE] = "Underworks", [MapZone.HANG] = "High Halls", [MapZone.LIBRARY] = "Whispering Vaults",
        [MapZone.COG_CORE] = "Cogwork Core", [MapZone.WARD] = "Whiteward", [MapZone.CRADLE] = "The Cradle", [MapZone.ARBORIUM] = "Memorium", [MapZone.WEAVER_SHRINE] = "Weavenests",
        [MapZone.WISP] = "Wisp Thicket", [MapZone.CLOVER] = "Verdania", [MapZone.ABYSS] = "The Abyss", [MapZone.MEMORY] = "Memories", [MapZone.SURFACE] = "The Surface", [MapZone.NONE] = "Other rooms" };

    public static readonly Fight[] Fights = {
        new() { Name = "Moss Mother", Room = "Tut_03", Gate = "right1", Forget = new[] { "encounteredMossMother", "defeatedMossMother" } },
        new() { Name = "Bell Beast", Room = "Bone_05", Gate = "left1", Forget = new[] { "encounteredBellBeast", "defeatedBellBeast" } },
        new() { Name = "Skull Tyrant", Room = "Bone_15", Gate = "left1", Forget = new[] { "skullKingDefeated" } },
        new() { Name = "Lace, Deep Docks", Room = "Bone_East_12", Gate = "right1", At = (87f, 7.6f, true), Forget = new[] { "encounteredLace1", "encounteredLace1Grotto", "defeatedLace1" } },
        new() { Name = "Fourth Chorus", Room = "Bone_East_08", Gate = "left1", Forget = new[] { "encounteredSongGolem", "defeatedSongGolem" } },
        new() { Name = "Savage Beastfly", Room = "Ant_19", Gate = "left1", Forget = new[] { "defeatedBoneFlyerGiant" } },
        new() { Name = "Gurr the Outcast", Room = "Bone_East_18b", Gate = "left1", At = (173f, 6.4f, false), Met = new[] { "encounteredAntTrapper" }, Forget = new[] { "defeatedAntTrapper" } },
        new() { Name = "Moorwing", Room = "Greymoor_08", Gate = "left1", Forget = new[] { "encounteredVampireGnatBoss", "defeatedVampireGnatBoss", "visitedBellhart" } },
        new() { Name = "Crawfather", Room = "Room_CrowCourt_02", Gate = "top1", Forget = new[] { "encounteredCrowCourt", "defeatedCrowCourt" } },
        new() { Name = "Widow", Room = "Belltown_Shrine", Gate = "right1", At = (65f, 8.6f, false), Forget = new[] { "encounteredSpinner", "spinnerDefeated" } },
        new() { Name = "Sister Splinter", Room = "Shellwood_18", Gate = "left1", Forget = new[] { "encounteredSplinterQueen", "defeatedSplinterQueen" } },
        new() { Name = "Seth", Room = "Shellwood_22", Gate = "right1", Forget = new[] { "encounteredSeth", "defeatedSeth" } },
        new() { Name = "Raging Conchfly", Room = "Coral_27", Gate = "left1", Forget = new[] { "encounteredCoralDrillerSolo", "defeatedCoralDrillerSolo" } },
        new() { Name = "Great Conchflies", Room = "Coral_11", Gate = "left1", Forget = new[] { "encounteredCoralDrillers", "defeatedCoralDrillers" } },
        new() { Name = "Last Judge", Room = "Coral_Judge_Arena", Gate = "left1", Forget = new[] { "encounteredLastJudge", "defeatedLastJudge" } },
        new() { Name = "Phantom", Room = "Organ_01", Gate = "left1", Forget = new[] { "encounteredPhantom", "defeatedPhantom" } },
        new() { Name = "Cogwork Dancers", Room = "Cog_Dancers", Gate = "left1", Forget = new[] { "encounteredCogworkDancers", "defeatedCogworkDancers" } },
        new() { Name = "Trobbio", Room = "Library_13", Gate = "left1", At = (30f, 14.6f, true), Forget = new[] { "encounteredTrobbio", "defeatedTrobbio" } },
        new() { Name = "Second Sentinel", Room = "Hang_17b", Gate = "left1", Forget = new[] { "encounteredSongChevalierBoss", "defeatedSongChevalierBoss" } },
        new() { Name = "First Sinner", Room = "Slab_10b", Gate = "left1", Forget = new[] { "encounteredFirstWeaver", "defeatedFirstWeaver" } },
        new() { Name = "Broodmother", Room = "Slab_16b", Gate = "left1", Forget = new[] { "defeatedBroodMother" } },
        new() { Name = "Lugoli", Room = "Dust_Chef", Gate = "left1", At = (5f, 26.6f, true), Forget = new[] { "defeatedRoachkeeperChef" } },
        new() { Name = "Groal", Room = "Shadow_18", Gate = "left1", Forget = new[] { "DefeatedSwampShaman" } },
        new() { Name = "Forebrothers", Room = "Dock_09", Gate = "left1", At = (54f, 7.6f, false), Forget = new[] { "encounteredDockForemen", "defeatedDockForemen" } },
        new() { Name = "Lace, the Cradle", Room = "Song_Tower_01", Gate = "right1", Forget = new[] { "encounteredLaceTower", "defeatedLaceTower" } },
        new() { Name = "Grand Mother Silk", Room = "Cradle_03", Gate = "left2", Forget = new[] { "encounteredSilk" } },
        new() { Name = "Watcher at the Edge", Room = "Coral_39", Gate = "right1", Forget = new[] { "defeatedGreyWarrior" } },
        new() { Name = "Clover Dancers", Room = "Clover_10", Gate = "left1", Forget = new[] { "encounteredCloverDancers", "defeatedCloverDancers" } },
        new() { Name = "Palestag", Room = "Clover_19", Gate = "left1", Forget = new[] { "encounteredWhiteCloverstag", "defeatedWhiteCloverstag" } },
        new() { Name = "Skarrsinger Karmelita", Room = "Memory_Ant_Queen", Gate = "door_wakeInMemory", At = (138f, 19.6f, true), Forget = new[] { "defeatedAntQueen" } },
        new() { Name = "Crust King Khann", Room = "Memory_Coral_Tower", Gate = "door_wakeInMemory", Forget = new[] { "encounteredCoralKing", "defeatedCoralKing" } },
        new() { Name = "Nyleth", Room = "Shellwood_11b_Memory", Gate = "door_wakeInMemory", Forget = new[] { "encounteredFlowerQueen", "defeatedFlowerQueen" } },
        new() { Name = "Lost Lace", Room = "Abyss_Cocoon", Gate = "door_entry", Forget = new[] { "EncounteredLostLace" } },
        new() { Name = "Voltvyrm", Room = "Coral_29", Gate = "left1", Forget = new[] { "defeatedZapCoreEnemy" } },
    };

    public static void Load() {
        if (All.Count > 0 || SceneTeleportMap.GetTeleportMap() is not { } map) return;
        // Exits first, then doors; the others belong to scenes of the story.
        int Order(string g) => g.StartsWith("left") || g.StartsWith("right") ? 0 : g.StartsWith("bot") || g.StartsWith("top") ? 1 : g.StartsWith("door") && !g.Contains("_") ? 2 : 3;
        foreach (var r in map) if (r.Value.TransitionGates.Count > 0)
            All.Add(new Room { Name = r.Key, Area = names.TryGetValue(r.Value.MapZone, out var n) ? n : Nice(r.Value.MapZone.ToString()), Gates = r.Value.TransitionGates.OrderBy(Order).ThenBy(g => g, StringComparer.Ordinal).ToList() });
        All.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        Areas.AddRange(All.Select(r => r.Area).Distinct().OrderBy(a => a == "Other rooms").ThenBy(a => a.StartsWith("The ") ? a.Substring(4) : a, StringComparer.Ordinal));
        try { if (File.Exists(file)) Spots.AddRange(File.ReadAllLines(file).Select(Spot.Read).Where(s => s != null)); } catch (Exception e) { Debug.LogException(e); }
        Marked = Spots.LastOrDefault();
    }
    private static string Nice(string s) => string.Join(" ", s.ToLowerInvariant().Split('_').Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1)));

    // ---- spots -------------------------------------------------------------------------------------------------------

    public static void Mark() {
        if (!Coop.Playing) { Studio.Say("Marking works while you play"); return; }
        var gm = GameManager.instance;
        var s = new Spot { Room = gm.sceneName, Gate = All.Find(r => r.Name == gm.sceneName) is { } room && !room.Gates.Contains(gm.entryGateName) ? room.Gates[0] : gm.entryGateName };
        foreach (var p in Coop.Slots) s.Stood.Add((p.Hero.transform.position, p.Hero.cState.facingRight));
        Spots.Add(s); Use(s); Save();
        Studio.Say("Marked: " + s.Room);
    }
    public static void Use(Spot s) => Marked = s;
    public static void Forget(Spot s) { Spots.Remove(s); if (Marked == s) Marked = Spots.LastOrDefault(); Save(); }
    private static void Save() { Directory.CreateDirectory(Recorder.Folder); File.WriteAllLines(file, Spots.Select(s => s.ToString())); }

    public static void Again() {
        if (Marked == null) Studio.Say("Mark a spot first"); else Go(Marked.Room, Marked.Gate, Marked);
    }

    // ---- going there ----------------------------------------------------------------------------------------------------

    public static void Go(Fight f) {
        if (!Free()) return;
        foreach (var n in f.Forget) PlayerData.instance.SetBool(n, false);
        if (f.Met != null) foreach (var n in f.Met) PlayerData.instance.SetBool(n, true);
        Spot inside = null;
        if (f.At is { } p) { inside = new Spot { Room = f.Room, Gate = f.Gate }; for (int i = 0; i < Coop.Max; i++) inside.Stood.Add((new Vector2(p.X + (p.Right ? -0.7f : 0.7f) * i, p.Y), p.Right)); }
        Go(f.Room, f.Gate, inside, true);
    }

    private static bool Free() {
        if (Coop.Playing && !Busy && Coop.Pending == null) return true;
        Studio.Say(Busy ? "Already on the way" : "That works while you play, not in menus or scenes"); return false;
    }

    public static void Go(string room, string gate, Spot to = null, bool fresh = false) {
        if (!Free()) return;
        Studio.Me.StartCoroutine(Going(room, gate, to, fresh || Fresh));
    }

    private static IEnumerator Going(string room, string gate, Spot to, bool fresh) {
        Busy = true;
        Window.Open = false; Cheats.Speed = 1f;
        var gm = GameManager.instance;
        // Whoever leaves a room swimming expects to swim in the next one, and can't move if there is no water.
        foreach (var s in Coop.Slots) if (s.Hero != null) Coop.As(s, () => { if (s.Hero.GetComponent<HeroWaterController>() is { IsInWater: true } water) water.ExitWaterRegionIfInside(); });
        gm.BeginSceneTransition(new GameManager.SceneLoadInfo { SceneName = room, EntryGateName = gate, HeroLeaveDirection = GatePosition.unknown, EntryDelay = 0, WaitForSceneTransitionCameraFade = true, Visualization = GameManager.SceneLoadVisualizations.Default });
        // By now the game has noted down how the room behind us is. If it's the same one, that has to be forgotten too.
        if (fresh) Renew(room);
        float t = Time.realtimeSinceStartup;
        yield return new WaitForSecondsRealtime(0.5f);
        while (!There && Time.realtimeSinceStartup < t + 40f) yield return null;
        if (There) {
            for (int i = 0; i < Coop.Slots.Count; i++) if (Coop.Slots[i].State == Presence.Dead) Cheats.Up(Coop.Slots[i]);
            if (to != null) { Place(to); yield return new WaitForSecondsRealtime(0.2f); if (There) Place(to); }
        } else if (gm.sceneName != room) Studio.Say(room + " is taking long"); // otherwise a scene has started there
        Busy = false;
    }
    private static bool There => Coop.Playing && HeroController.instance.acceptingInput && Coop.Slots.TrueForAll(s => s.Hero != null && s.State != Presence.Following);

    private static void Place(Spot to) {
        for (int i = 0; i < Coop.Slots.Count; i++) {
            var h = Coop.Slots[i].Hero; var p = to.Stood[Mathf.Min(i, to.Stood.Count - 1)];
            h.transform.position = new Vector3(p.At.x, p.At.y, h.transform.position.z); h.rb2d.linearVelocity = Vector2.zero;
            if (p.Right) h.FaceRight(); else h.FaceLeft();
        }
    }

    /// Enemies are back, walls whole, levers unused, fights unfought.
    private static void Renew(string room) {
        SceneData.instance.PersistentBools.scenes.Remove(room);
        SceneData.instance.PersistentInts.scenes.Remove(room);
    }
}
