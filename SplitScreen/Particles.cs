using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SplitScreen;

/// What is spat and sprayed as particles only ever looked for player 1. Everybody can be hit by it.
public static class Particles {
    private static readonly List<ParticleDamageHero> sprays = new();
    private static readonly List<Collider2D> boxes = new();
    private static readonly List<ParticleSystem.Particle> entered = new();
    private static readonly List<Slot> hit = new();

    /// The engine only reports particles that reach a collider it was told about.
    public static void Tick() {
        if (Coop.Slots.Count == 0 || sprays.Count == 0) return;
        boxes.Clear();
        foreach (var s in Coop.Slots) if (s.Hero != null && s.Hero.heroBox != null && s.Hero.heroBox.TryGetComponent(out Collider2D c)) boxes.Add(c);
        for (int i = sprays.Count - 1; i >= 0; i--) {
            if (sprays[i] == null) sprays.RemoveAt(i);
            else Watch(sprays[i].GetComponent<ParticleSystem>());
        }
    }

    private static void Watch(ParticleSystem system) {
        var trigger = system.trigger;
        bool same = trigger.colliderCount == boxes.Count;
        for (int i = 0; same && i < boxes.Count; i++) same = (object) trigger.GetCollider(i) == boxes[i];
        if (same) return;
        while (trigger.colliderCount > 0) trigger.RemoveCollider(0);
        foreach (var c in boxes) trigger.AddCollider(c);
        trigger.colliderQueryMode = ParticleSystemColliderQueryMode.All; // two may stand in the same spot
    }

    [HarmonyPatch(typeof(ParticleDamageHero), "Start")]
    private static class SprayPatch { private static void Postfix(ParticleDamageHero __instance) => sprays.Add(__instance); }

    /// Whoever a particle has reached is the one it hurts.
    [HarmonyPatch(typeof(ParticleDamageHero), "OnParticleTrigger")]
    private static class SprayHitPatch {
        private static bool Prefix(ParticleDamageHero __instance) {
            if (!Coop.Joined) return true;
            var system = __instance.GetComponent<ParticleSystem>();
            int count = system.GetTriggerParticles(ParticleSystemTriggerEventType.Enter, entered, out var data);
            hit.Clear();
            for (int i = 0; i < count; i++)
                for (int j = 0; j < data.GetColliderCount(i); j++)
                    if (data.GetCollider(i, j) is Collider2D c && c != null && Coop.Of(c.transform) is { Alive: true } s && !hit.Contains(s)) hit.Add(s);
            foreach (var s in hit) Routing.RunFor(s, () => { if (!HeroBox.Inactive) s.Hero.heroBox.CheckForDamage(__instance.gameObject); });
            return false;
        }
    }

    /// The other kind bumps into a Hornet, and then asks whether that was "the" Hornet.
    [HarmonyPatch(typeof(ParticleCollisionDamageHero), "OnParticleCollision")]
    private static class BumpPatch {
        private static void Prefix(GameObject __0, out int __state) {
            __state = -1;
            if (!Coop.Joined || __0 == null || Coop.Of(__0.transform) is not { } s) return;
            __state = Coop.Cur;
            Coop.Use(s.Index);
        }
        private static void Finalizer(int __state) { if (__state >= 0) Coop.Use(__state); }
    }
}
