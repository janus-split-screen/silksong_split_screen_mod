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
    private const float Width = 1500f, Height = 900f;
    private bool open;
    private string status = "", search = "", area, room;
    private Vector2 left, middle, right;
    private Dictionary<string, SceneTeleportMap.SceneInfo> rooms;
    private List<string> areas;

    private static GameManager gm => GameManager.UnsafeInstance;
    private static bool Ready => Coop.Playing && HeroController.UnsafeInstance != null && gm.GameState == GameState.PLAYING;

    /// Reports from GitHub, and what else needs two players to go wrong.
    private (string Title, string Hint, Action Go)[] Places => new (string, string, Action)[] {
        ("Raft: play the catching game", "Issue 2, softlock. Afterwards the raft should bring everybody ashore.", () => StartCoroutine(Raft(false))),
        ("Raft: softlock test", "Get through the talk before the game. The game then ends early and whoever turns to the ferryman goes down. Revive them (hold Up beside them): the talk should go on.", () => StartCoroutine(Raft(true))),
        ("Raft: the shore", "Where the ferryman waits.", () => Go("Bay_01", "door_gameEnd")),
        ("Seaswimmer: inside", "Pick a destination at the map. Both should stand on deck afterwards.", () => StartCoroutine(Sub())),
        ("Seaswimmer: arrival only", "Without the journey.", () => Go("Bay_Island_Tavern", "door_fastTravelExit")),
        ("Side exit", "Wait at the left exit and cancel with Jump, several times. Go through and back: player 2 should stay visible.", () => Go("Bone_04", "left1")),
        ("Door exits", "The same with doors.", () => Go("Belltown", "left1")),
        ("Camera: platforms", "Split up, jump, look up and down.", () => Go("Tut_02", "right1")),
        ("Vibration: things to break", "Only the controller of whoever hits should vibrate.", () => Go("Bone_01", "left2")),
    };

    private void Update() {
        if (Input.GetKeyDown(KeyCode.F1)) Open(!open);
    }

    private void LateUpdate() { if (open) { Cursor.visible = true; Cursor.lockState = CursorLockMode.None; } }

    /// While it is open nothing typed or clicked reaches the Hornets.
    private void Open(bool on) {
        open = on; InputManager.Enabled = !on;
        if (!on) { Cursor.visible = false; Cursor.lockState = CursorLockMode.Locked; }
        if (rooms != null || !on) return;
        rooms = SceneTeleportMap.GetTeleportMap().Where(p => p.Value.TransitionGates.Count > 0).ToDictionary(p => p.Key, p => p.Value);
        areas = rooms.Values.Select(r => r.MapZone.ToString()).Distinct().OrderBy(z => z).ToList();
    }

    private void OnDestroy() { if (open) InputManager.Enabled = true; }

    private void OnGUI() {
        if (!open) return;
        GUI.matrix = Matrix4x4.Scale(Vector3.one * (Screen.height / 1080f));
        var all = new Rect((1080f * Screen.width / Screen.height - Width) / 2f, 90f, Width, Height);
        GUI.color = new Color(0f, 0f, 0f, 0.9f); GUI.DrawTexture(all, Texture2D.whiteTexture); GUI.color = Color.white;
        GUI.skin.button.fontSize = GUI.skin.label.fontSize = GUI.skin.textField.fontSize = 18; GUI.skin.button.wordWrap = GUI.skin.label.wordWrap = true;
        GUILayout.BeginArea(new Rect(all.x + 15f, all.y + 10f, Width - 30f, Height - 20f));
        GUILayout.Label($"DEBUG (F1 closes)   {(gm == null ? "" : gm.sceneName)}   {(Ready ? status : "Start a game and wait until you can move")}");
        GUI.enabled = Ready;
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("All abilities")) Abilities();
        if (GUILayout.Button("Heal and fill silk")) Heal();
        foreach (var s in Coop.Slots) {
            if (GUILayout.Button($"Down P{s.Id + 1}")) Down(s);
            if (GUILayout.Button($"Hurt P{s.Id + 1}")) Routing.RunFor(s, () => { s.Hero.cState.invulnerable = false; s.Hero.TakeDamage(null, CollisionSide.left, 1, HazardType.ENEMY); });
        }
        if (GUILayout.Button("Reload room")) Go(gm.sceneName, gm.entryGateName);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        left = GUILayout.BeginScrollView(left, GUILayout.Width(560f));
        foreach (var (title, hint, go) in Places) { if (GUILayout.Button(title)) go(); GUILayout.Label(hint); }
        GUILayout.EndScrollView();
        middle = GUILayout.BeginScrollView(middle, GUILayout.Width(300f));
        if (GUILayout.Toggle(area == null, "Everywhere")) area = null;
        foreach (var a in areas) if (GUILayout.Toggle(area == a, a)) area = a;
        GUILayout.EndScrollView();
        GUILayout.BeginVertical();
        search = GUILayout.TextField(search);
        right = GUILayout.BeginScrollView(right);
        foreach (var r in rooms.Where(r => (area == null || r.Value.MapZone.ToString() == area) && r.Key.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(r => r.Key, StringComparer.Ordinal)) {
            if (GUILayout.Button(r.Key)) room = room == r.Key ? null : r.Key;
            if (room != r.Key) continue;
            foreach (var gate in r.Value.TransitionGates) if (GUILayout.Button("     enter by " + gate, GUI.skin.label)) Go(r.Key, gate);
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
        GUI.enabled = true;
    }

    private void Go(string scene, string gate) {
        if (!Ready) return;
        // Nobody stays behind, down or at an exit.
        if (Coop.Slots.Find(s => s.State == Presence.Active) is { } up) foreach (var s in Coop.Slots) if (s.State is Presence.Dead or Presence.Waiting) Rules.Appear(s, up.Hero.transform.position);
        Abilities(); Heal();
        status = scene + " by " + gate; Plugin.Log.LogInfo("Debug: to " + status);
        Open(false);
        gm.BeginSceneTransition(new GameManager.SceneLoadInfo { SceneName = scene, EntryGateName = gate, HeroLeaveDirection = GatePosition.unknown, WaitForSceneTransitionCameraFade = true, Visualization = GameManager.SceneLoadVisualizations.Default });
    }

    private static void Abilities() {
        var d = PlayerData.instance;
        d.hasDash = d.hasBrolly = d.hasWalljump = d.hasDoubleJump = d.hasHarpoonDash = d.hasSuperJump = d.hasNeedolin = d.hasChargeSlash = d.hasNeedleThrow = d.hasSilkSpecial = true;
        d.IsSilkSpoolBroken = false; d.maxHealth = d.maxHealthBase = Mathf.Max(d.maxHealthBase, 8); d.silkMax = Mathf.Max(d.silkMax, 12);
    }

    private static void Heal() {
        foreach (var s in Coop.Slots) if (s.Alive) Routing.RunFor(s, () => { s.Hero.MaxHealth(); s.Hero.AddSilk(PlayerData.instance.CurrentSilkMax, false); });
    }

    private static void Down(Slot s) { if (s.Alive && Rules.DiesAlone(s)) s.Hero.StartCoroutine(Rules.DieAlone(s)); }

    private IEnumerator In(string scene) {
        for (float t = 0f; t < 30f && !(gm.sceneName == scene && Ready); t += Time.unscaledDeltaTime) yield return null;
    }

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
        yield return In("Bay_Submersible");
        // Every destination on its map.
        foreach (var m in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            for (var t = m.GetType(); t != null; t = t.BaseType)
                if (t.Name.StartsWith("FastTravelMapButtonBase") && HarmonyLib.AccessTools.Field(t, "playerDataBool")?.GetValue(m) is string { Length: > 0 } known) PlayerData.instance.SetBool(known, true);
    }
}
#endif
