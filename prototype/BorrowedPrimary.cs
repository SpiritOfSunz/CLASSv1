using System;
using ProjectM;
using ProjectM.Scripting;
using Stunlock.Core;
using Unity.Entities;
using VampireCommandFramework;

namespace ClassV1.Probe;

public static class BorrowedPrimary
{
    private static readonly PrefabGUID Slashers = new(ClassProbe.SlasherPrimary);
    internal static bool CheckPrefabs(World world)
    {
        var prefabs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
        if (prefabs == null || !prefabs.GameDataInitialized) return false;
        var em = world.EntityManager;
        if (!prefabs._PrefabLookupMap.TryGetValue(Slashers, out var slasher) || !em.Exists(slasher) ||
            !prefabs._PrefabLookupMap.TryGetValue(new PrefabGUID(ClassProbe.ReaperPrimary), out var reaper) || !em.Exists(reaper))
            return false;
        ClassProbe.Events.LogInfo("Verified native Slasher and Reaper primary prefabs in the test world.");
        NativePrimarySlot.Resolve();
#if CLASSV1_DEV
        NativePrimarySlot.InspectJavelin(world, prefabs);
        if (ClassProbe.TracePlaytests)
        {
            NativePrimarySlot.InspectCamouflage(world, prefabs);
            WeaponTierAudit.Read(world.EntityManager, prefabs);
            HarvestTrial.CheckTemplate(world.EntityManager, prefabs);
        }
#endif
        return true;
    }

#if CLASSV1_DEV
    [Command("classprimary", adminOnly: true, description: "Try one Slasher basic attack with the Iron Reaper equipped.")]
    public static void Request(ChatCommandContext ctx, bool first = false)
    {
        var world = WorldUtility.FindServerWorld();
        var em = world.EntityManager;
        var who = ctx.Event.SenderCharacterEntity;
        if (!em.Exists(who) || !HarvestTrial.UsingClass(world, who, WeaponClasses.GraveWarden)) return;
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        // The active primary slot also rules out temporary bars such as mounted combat.
        var main = game.GetAbilityGroup(who, 0);
        if (!em.Exists(main) || !em.HasComponent<PrefabGUID>(main) ||
            em.GetComponentData<PrefabGUID>(main).GuidHash != ClassProbe.ReaperPrimary)
        {
            if (first) ClassProbe.Events.LogInfo("RMB ignored: active primary is not the on-foot Reaper swing.");
            return;
        }
        if (!WorldPreflight.PrimariesReady) return;
        double now = game.ServerTime;
        bool canStart = SeparateKey.CanStart(em, who, now);
        ClassProbe.Events.LogInfo(FormattableString.Invariant($"PrimaryRequest time={now:F4} actor={who.Index} first={first} castGate={canStart}"));
        if (!canStart) return;
        var group = game.GetAbilityGroup(who, Slashers);
        float remaining = group == Entity.Null ? float.NaN : game.GetAbilityGroupCooldown(who, Slashers);
        if (remaining > 0)
        {
            ClassProbe.Events.LogInfo(FormattableString.Invariant($"PrimaryCooldownBlocked time={now:F4} actor={who.Index} remaining={remaining:F4}"));
            return;
        }
        // Request the native group, so the observed ability identifies the step the game chose.
        if (first) ClassProbe.Events.LogInfo($"RMB press accepted utc={System.DateTime.UtcNow:O} character={who.Index}.");
        game.ForceCastAbilityGroup(who, Slashers);
        ClassProbe.Events.LogInfo(FormattableString.Invariant($"PrimaryDispatched time={now:F4} actor={who.Index} mappedGroup={group.Index}:{group.Version} remaining={remaining:F4}"));
    }
#endif
}
