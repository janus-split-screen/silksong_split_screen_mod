using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SplitScreen;

/// Some places that hurt have one script and one clock between everybody, so only one of those who are
/// in there gets hurt. Each player gets a copy of such a place, which only notices them.
public static class Areas {
    private class Area { public GameObject Original; public string Fsm; public readonly List<GameObject> Copies = new(); }
    private static readonly List<Area> areas = new();
    private static bool copying;

    private static bool Shared(string name, string fsm) =>
        fsm == "Damage Hero" && name.StartsWith("Coal Region") || fsm == "Lift Damage" && name.StartsWith("Lift Damage Range") ||
        fsm == "Control" && name.StartsWith("Abyss Tendril Hero Damager") || fsm == "abyss_water_cursed_control" ||
        fsm == "Spa Region" || fsm == "Enviro Region";

    /// The water is only worth copying once it is cursed. Before that it is ordinary water to swim in.
    private static bool Ready(Area a) => a.Fsm != "abyss_water_cursed_control" || a.Original.transform.Find("Cursed Damage Collider") is { gameObject.activeSelf: true };

    public static void Tick() {
        for (int i = areas.Count - 1; i >= 0; i--) {
            var a = areas[i];
            int want = a.Original != null && Coop.Joined && Ready(a) ? Coop.Slots.Count - 1 : 0;
            while (a.Copies.Count > want) { var last = a.Copies[a.Copies.Count - 1]; a.Copies.RemoveAt(a.Copies.Count - 1); if (last != null) Object.Destroy(last); }
            if (a.Original == null) { areas.RemoveAt(i); continue; }
            if (!a.Original.activeInHierarchy) { foreach (var c in a.Copies) if (c != null) c.SetActive(false); continue; }
            while (a.Copies.Count < want) a.Copies.Add(Copy(a.Original));
            Give(a.Original, a.Fsm, want > 0 ? Coop.Slots[0] : null);
            for (int n = 0; n < a.Copies.Count; n++) {
                var c = a.Copies[n];
                if (c == null) continue;
                if (!c.activeSelf) c.SetActive(true);
                Give(c, a.Fsm, Coop.Slots[n + 1]);
            }
        }
    }

    private static GameObject Copy(GameObject original) {
        copying = true;
        try {
            var copy = Object.Instantiate(original, original.transform.parent);
            if (copy.transform.parent == null && copy.scene != original.scene) SceneManager.MoveGameObjectToScene(copy, original.scene);
            return copy;
        } finally { copying = false; }
    }

    /// From now on this one is about them, and the others pass through it.
    private static void Give(GameObject area, string fsm, Slot to) {
        foreach (var p in area.GetComponents<PlayMakerFSM>()) if (p.FsmName == fsm || fsm == "Spa Region") Routing.Only(p.Fsm, to);
        foreach (var c in area.GetComponentsInChildren<Collider2D>()) {
            if (!c.isActiveAndEnabled) continue;
            foreach (var s in Coop.Slots) {
                if (s.Hero == null) continue;
                bool ignore = to != null && s != to;
                if (s.Hero.col2d != null && s.Hero.col2d.isActiveAndEnabled) Physics2D.IgnoreCollision(c, s.Hero.col2d, ignore);
                if (s.Hero.heroBox != null && s.Hero.heroBox.TryGetComponent(out Collider2D box) && box.isActiveAndEnabled) Physics2D.IgnoreCollision(c, box, ignore);
            }
        }
    }

    [HarmonyPatch(typeof(PlayMakerFSM), "Awake")]
    private static class FoundPatch {
        private static void Postfix(PlayMakerFSM __instance) {
            if (!copying && Shared(__instance.name, __instance.FsmName)) areas.Add(new Area { Original = __instance.gameObject, Fsm = __instance.FsmName });
        }
    }
}
