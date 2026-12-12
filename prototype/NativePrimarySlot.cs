using System.Collections.Generic;
using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using Stunlock.Core;
using Unity.Collections;
using Unity.Entities;
using VampireCommandFramework;

namespace ClassV1.Probe;

[HarmonyPatch(typeof(ReplaceAbilityOnSlotSystem), nameof(ReplaceAbilityOnSlotSystem.OnUpdate))]
public static class NativePrimarySlot
{
    private const int CamouflageBuff = 252363754;
    private static int slot = -1;
#if CLASSV1_DEV
    private static readonly Dictionary<ulong, int> TrialWeaponE = new();
    private static readonly HashSet<ulong> JavelinTesters = new();
    private static bool javelinReady;

    [Command("classambush", adminOnly: true, description: "Enable or disable the Iron Reaper E/RMB ambush trial for your next equip.")]
    public static void SetAmbushTrial(ChatCommandContext ctx, bool enabled = true)
        => SetWeaponE(ctx, enabled, ClassProbe.Camouflage);

    [Command("classjavelin", adminOnly: true, description: "Enable or disable native Javelin on Iron Reaper Q for your next equip.")]
    public static void SetJavelinTrial(ChatCommandContext ctx, bool enabled = true)
    {
        if (!CanChangeTrial(ctx)) return;
        if (enabled && !javelinReady)
        {
            ctx.Reply("The native Javelin throw and recast are not ready in this world.");
            return;
        }
        if (enabled) JavelinTesters.Add(ctx.User.PlatformId);
        else JavelinTesters.Remove(ctx.User.PlatformId);
        ctx.Reply(enabled ? "Equip the Iron Reaper. Q throws Javelin. Press Q again when the icon changes to dash." :
            "Equip the Iron Reaper to restore Tendon Swing on Q.");
    }

    [Command("classsweep", adminOnly: true, description: "Enable or disable native Sweeping Strike on Iron Reaper E for your next equip.")]
    public static void SetSweepTrial(ChatCommandContext ctx, bool enabled = true)
    {
        if (enabled)
        {
            var world = WorldUtility.FindServerWorld();
            var prefabs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
            if (prefabs == null || !prefabs.GameDataInitialized ||
                !prefabs._PrefabLookupMap.TryGetValue(new PrefabGUID(ClassProbe.SweepingStrike), out var group) ||
                !world.EntityManager.Exists(group))
            {
                ctx.Reply("The native Sweeping Strike group is unavailable in this world.");
                return;
            }
        }
        SetWeaponE(ctx, enabled, ClassProbe.SweepingStrike);
    }

    private static bool CanChangeTrial(ChatCommandContext ctx)
    {
        var em = WorldUtility.FindServerWorld().EntityManager;
        if (ClassProbe.HeldItem(em, ctx.Event.SenderCharacterEntity) == ClassProbe.IronReaper)
        {
            ctx.Reply("Switch away from the Iron Reaper first so the next equip can load your selection.");
            return false;
        }
        return true;
    }

    private static void SetWeaponE(ChatCommandContext ctx, bool enabled, int skill)
    {
        if (!CanChangeTrial(ctx)) return;
        ulong player = ctx.User.PlatformId;
        if (enabled) TrialWeaponE[player] = skill;
        else if (TrialWeaponE.GetValueOrDefault(player) == skill) TrialWeaponE.Remove(player);
        ctx.Reply(TrialWeaponE.GetValueOrDefault(player) switch {
            ClassProbe.Camouflage => "Equip the Iron Reaper. In action mode use E for Camouflage, then RMB to ambush.",
            ClassProbe.SweepingStrike => "Equip the Iron Reaper. E is Sweeping Strike.",
            _ => "Equip the Iron Reaper to use Howling Reaper on E again."
        });
    }

    internal static void InspectJavelin(World world, PrefabCollectionSystem prefabs)
    {
        var em = world.EntityManager;
        bool hasRecastBuff = prefabs._PrefabLookupMap.TryGetValue(new PrefabGUID(JavelinTrace.RecastBuff), out var buff);
        javelinReady = prefabs._PrefabLookupMap.TryGetValue(new PrefabGUID(JavelinTrace.Throw), out var first) &&
            em.Exists(first) && prefabs._PrefabLookupMap.TryGetValue(new PrefabGUID(JavelinTrace.Recast), out var second) &&
            em.Exists(second) && hasRecastBuff && em.Exists(buff);
        if (javelinReady)
        {
            javelinReady = false;
            if (em.HasBuffer<ReplaceAbilityOnSlotBuff>(buff))
            {
                foreach (var row in em.GetBuffer<ReplaceAbilityOnSlotBuff>(buff, true))
                    if (row.Slot == 1 && row.ReplaceGroupId.GuidHash == JavelinTrace.Throw && row.NewGroupId.GuidHash == JavelinTrace.Recast)
                        javelinReady = JavelinRecastCondition.Prepare(world, row);
            }
        }
        if (!javelinReady) ClassProbe.Events.LogWarning("Javelin trial unavailable: could not prepare the native recast rule.");
    }

    internal static void InspectCamouflage(World world, PrefabCollectionSystem prefabs)
    {
        var em = world.EntityManager;
        if (!prefabs._PrefabLookupMap.TryGetValue(new PrefabGUID(CamouflageBuff), out var buff) ||
            !em.HasBuffer<ReplaceAbilityOnSlotBuff>(buff))
        {
            ClassProbe.Events.LogWarning("Camouflage prefab has no slot replacement buffer.");
            return;
        }
        foreach (var row in em.GetBuffer<ReplaceAbilityOnSlotBuff>(buff, true))
            ClassProbe.Events.LogInfo($"Camouflage prefab slot={row.Slot} from={row.ReplaceGroupId.GuidHash} to={row.NewGroupId.GuidHash} priority={row.Priority}.");
    }
#endif

    internal static void Resolve()
    {
        slot = -1;
        for (int index = 0; index <= (int)AbilityTypeEnum.Ultimate; index++)
        {
            if (AbilityHelpers.TryGetButtonInputActionFromGroupSlotIndex(index, out var button) &&
                button == ButtonInputAction.Ability4)
            {
                slot = index;
                ClassProbe.Events.LogInfo($"Native Slasher trial mapped Ability4 to slot {slot}.");
                return;
            }
        }
        ClassProbe.Events.LogWarning("No native Ability4 slot on this build.");
    }

    [HarmonyPrefix]
    private static void Prefix(ReplaceAbilityOnSlotSystem __instance)
    {
        if (slot < 0) return;
        var query = __instance.__query_1482480545_0;
        if (query.IsEmptyIgnoreFilter) return;
        var carriers = query.ToEntityArray(Allocator.Temp);
        try
        {
            foreach (var carrier in carriers) Install(__instance.EntityManager, carrier);
        }
        finally { carriers.Dispose(); }
    }

    private static void Install(EntityManager em, Entity carrier)
    {
        if (!em.HasComponent<PrefabGUID>(carrier) || !em.HasComponent<EntityOwner>(carrier)) return;
        int id = em.GetComponentData<PrefabGUID>(carrier).GuidHash;
        bool special = id is CamouflageBuff or JavelinTrace.RecastBuff;
        if (!special && !em.HasComponent<EquippableBuff>(carrier)) return;
        var who = em.GetComponentData<EntityOwner>(carrier).Owner;
        if (!em.Exists(who) || !em.HasComponent<PlayerCharacter>(who) || !em.HasComponent<Equipment>(who) ||
            !em.HasBuffer<AbilityGroupSlotBuffer>(who)) return;
        var held = em.GetComponentData<Equipment>(who).WeaponSlot.SlotId;
        var definition = WeaponClasses.ForItem(em.World, held);
        if (definition == null || (id == CamouflageBuff && definition.Kit.Secondary != ExtraSkill.SlasherPrimary) ||
            (id == JavelinTrace.RecastBuff && definition != WeaponClasses.GraveWarden)) return;
        if (!special && (!WeaponClasses.TryEquipment(em.World, held, out var equip) || equip.BuffGuid.GuidHash != id)) return;
        if (id == JavelinTrace.RecastBuff)
        {
#if CLASSV1_DEV
            var user = em.GetComponentData<PlayerCharacter>(who).UserEntity;
            if (!em.Exists(user) || !em.HasComponent<User>(user) || !JavelinTesters.Contains(em.GetComponentData<User>(user).PlatformId)) return;
            var rows = em.GetBuffer<ReplaceAbilityOnSlotBuff>(carrier);
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                if (!JavelinRecastCondition.Apply(ref row)) continue;
                rows[i] = row;
                ClassProbe.Events.LogInfo($"Javelin recast condition applied to Iron Reaper actor={who.Index} buff={carrier.Index}:{carrier.Version}.");
            }
#endif
            return;
        }
        var slots = em.GetBuffer<AbilityGroupSlotBuffer>(who);
        if (slot >= slots.Length || slots[slot].BaseAbilityGroupOnSlot.GuidHash != 0) return;
        var replacements = em.GetBuffer<ReplaceAbilityOnSlotBuff>(carrier);
        if (id == CamouflageBuff)
        {
            SetAmbushSlot(replacements, who);
            return;
        }
#if CLASSV1_DEV
        if (definition == WeaponClasses.GraveWarden) ApplyLegacyTrials(em, who, id, replacements);
#endif
        bool suppliesMainPrimary = false;
        foreach (var row in replacements)
        {
            if (row.Slot == slot) return;
            if (row.Slot == 0 && row.NewGroupId.GuidHash == WeaponClasses.NativeMainPrimary(em.World, held)) suppliesMainPrimary = true;
        }
        if (!suppliesMainPrimary) return;
        replacements.Add(new ReplaceAbilityOnSlotBuff {
            Slot = slot, NewGroupId = new PrefabGUID((int)definition.Kit.Secondary), Priority = 1, CopyCooldown = false
        });
        ClassProbe.Events.LogInfo($"Native {definition.Secondary} Secondary installed on slot {slot} for {definition.Title}, actor {who.Index}.");
    }

#if CLASSV1_DEV
    private static void ApplyLegacyTrials(EntityManager em, Entity who, int id, DynamicBuffer<ReplaceAbilityOnSlotBuff> replacements)
    {
        int selectedQ = ClassProbe.TendonSwing, selectedE = ClassProbe.HowlingReaper;
        if (TrialWeaponE.Count != 0 || JavelinTesters.Count != 0)
        {
            var user = em.GetComponentData<PlayerCharacter>(who).UserEntity;
            if (em.Exists(user) && em.HasComponent<User>(user))
            {
                ulong player = em.GetComponentData<User>(user).PlatformId;
                if (JavelinTesters.Contains(player)) selectedQ = JavelinTrace.Throw;
                selectedE = TrialWeaponE.GetValueOrDefault(player, selectedE);
            }
        }
        // The instance can contain the previous trial's selection after a save.
        for (int i = 0; i < replacements.Length; i++)
        {
            var row = replacements[i];
            int previous = row.NewGroupId.GuidHash;
            int selected;
            if (row.Slot == 1 && previous is ClassProbe.TendonSwing or JavelinTrace.Throw) selected = selectedQ;
            else if (row.Slot == 4 && previous is ClassProbe.HowlingReaper or ClassProbe.SweepingStrike or ClassProbe.Camouflage) selected = selectedE;
            else continue;
            if (previous == selected) continue;
            row.NewGroupId = new PrefabGUID(selected);
            replacements[i] = row;
            ClassProbe.Events.LogInfo($"Reaper weapon trial actor={who.Index} carrier={id} slot={row.Slot} group={selected}.");
        }
    }
#endif

    private static void SetAmbushSlot(DynamicBuffer<ReplaceAbilityOnSlotBuff> rows, Entity who)
    {
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            if (row.Slot != 0 || row.NewGroupId.GuidHash != ClassProbe.Ambush) continue;
            // The normal Slasher primary already occupies the borrowed slot at priority one.
            row.Slot = slot;
            row.Priority = System.Math.Max(2, row.Priority);
            rows[i] = row;
            ClassProbe.Events.LogInfo($"Ambush trial actor={who.Index} carrier={CamouflageBuff} slot={row.Slot} group={row.NewGroupId.GuidHash}.");
        }
    }
}

#if CLASSV1_DEV
[HarmonyPatch(typeof(World), nameof(World.Dispose), new System.Type[] { })]
internal static class JavelinWorldCleanup
{
    [HarmonyPostfix]
    private static void Postfix(World __instance) => JavelinRecastCondition.Release(__instance);
}
#endif
