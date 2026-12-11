using ClassV1.Input;
using ProjectM;
using ProjectM.Shared;
using Stunlock.Core;
using Unity.Entities;
using VampireCommandFramework;

namespace ClassV1.Probe;

public static class JavelinRecall
{
    private const int PlantedJavelin = -1623070578;
    // This event on the planted weapon spawns the homing projectile and cleans up the weapon.
    private const int ReturnEventId = -1464432719;

    [Command("classjavelinrecall", description: "Start the native return of your planted Javelin.")]
    public static void Request(ChatCommandContext ctx)
    {
        var world = WorldUtility.FindServerWorld();
        var actor = ctx.Event.SenderCharacterEntity;
        if (HarvestTrial.ActiveClass(world, actor)?.JavelinSkillNumber == null ||
            !WeaponClasses.NativeAbilities(world, world.EntityManager.GetComponentData<Equipment>(actor).WeaponSlot.SlotId).HasFirst) return;
        var game = world.GetExistingSystemManaged<ProjectM.Scripting.ServerScriptMapper>().GetServerGameManager();
        if (SeparateKey.JavelinDashPending(ctx.User.PlatformId, game.ServerTime)) return;
        if (TryRecall(world.EntityManager, actor))
            ClassProbe.Events.LogInfo($"Manual Javelin recall accepted for character {actor.Index}.");
    }

    internal static bool TryRecall(EntityManager em, Entity actor)
    {
        if (!em.Exists(actor) || !em.HasBuffer<BuffBuffer>(actor) ||
            !em.HasComponent<Health>(actor) || em.GetComponentData<Health>(actor).IsDead) return false;
        if (em.HasComponent<AbilityBar_Shared>(actor) &&
            em.GetComponentData<AbilityBar_Shared>(actor).CastGroupPrefabGuid.GuidHash == JavelinTrace.Recast &&
            em.GetComponentData<AbilityBar_Shared>(actor).IsCasting()) return false;

        foreach (var entry in em.GetBuffer<BuffBuffer>(actor, true))
        {
            var buff = entry.Entity;
            if (entry.PrefabGuid.GuidHash != JavelinTrace.RecastBuff || !em.Exists(buff) ||
                em.HasComponent<DestroyTag>(buff) || !em.HasComponent<SpellTarget>(buff)) continue;
            var weapon = em.GetComponentData<SpellTarget>(buff).Target._Entity;
            if (!em.Exists(weapon) || em.HasComponent<DestroyTag>(weapon) ||
                !em.HasComponent<PrefabGUID>(weapon) || em.GetComponentData<PrefabGUID>(weapon).GuidHash != PlantedJavelin ||
                !em.HasComponent<EntityOwner>(weapon) || em.GetComponentData<EntityOwner>(weapon).Owner != actor ||
                !em.HasBuffer<CreateGameplayEventsOnTimePassed>(weapon)) continue;

            var timers = em.GetBuffer<CreateGameplayEventsOnTimePassed>(weapon);
            for (int i = 0; i < timers.Length; i++)
            {
                var timer = timers[i];
                if (timer.EventId.EventId != ReturnEventId || timer.EventId.GameplayEventType != GameplayEventType.Local ||
                    timer.Target != GameplayEventTarget.Owner || timer.Time >= timer.Duration) continue;
                timer.Time = timer.Duration;
                timers[i] = timer;
                // End the caster's dash window just as it ends before a timed return.
                DestroyUtility.Destroy(em, buff, DestroyDebugReason.Duration);
                return true;
            }
        }
        return false;
    }
}
