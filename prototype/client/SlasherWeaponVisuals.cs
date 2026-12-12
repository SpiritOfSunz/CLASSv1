using System;
using System.Collections.Generic;
using HarmonyLib;
using ProjectM;
using ProjectM.Hybrid;
using ProjectM.Scripting;
using Stunlock.Core;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace ClassV1.Input;

[HarmonyPatch]
internal static class SlasherWeaponVisuals
{
    private readonly record struct Change(Entity Actor, EquipmentSlot Original, ModifiableInt OriginalCycle, int DisplayCycle, PrefabGUID Donor);
    private readonly record struct Cast(Entity Actor, int Group, double Started, double EndsAt, double WaitUntil);
#if CLASSV1_DEV
    private static readonly HashSet<(int, int)> reportedModels = new();
#endif
    private static readonly Dictionary<int, int?> displayCycles = new();
    private static readonly List<Change> changes = new();
    private static readonly Dictionary<(int, WeaponType), PrefabGUID> counterparts = new();
    private static readonly List<Cast> active = new();

    // Consume the game's one-shot events before its cleanup system removes them.
    [HarmonyPrefix, HarmonyPatch(typeof(AbilityBarUtility), nameof(AbilityBarUtility.DestroyEvents))]
    private static void BeforeClear(EntityManager __0, ref EventQueries __1)
    {
        var world = CombatHotbar.CurrentWorld;
        if (world == null || !__0.Equals(world.EntityManager)) return;
        var starts = __1.RemoveAbilityCastStartedEventQuery;
        if (starts.IsEmptyIgnoreFilter) return;
        ReadStarts(__0, starts);
    }

    private static void ReadStarts(EntityManager em, EntityQuery starts)
    {
        var events = starts.ToComponentDataArray<AbilityCastStartedEvent>(Allocator.Temp);
        try
        {
            foreach (var cast in events)
                if (em.HasComponent<PlayerCharacter>(cast.Character) && em.HasComponent<PrefabGUID>(cast.AbilityGroup))
                    Queue(cast.Character, em.GetComponentData<PrefabGUID>(cast.AbilityGroup).GuidHash, cast.Time,
                        em.HasComponent<AbilityCastTimeData>(cast.Ability) ? em.GetComponentData<AbilityCastTimeData>(cast.Ability).TotalCastTime : 0);
        }
        finally { events.Dispose(); }
    }

    internal static void Started(Entity actor, int group, double time) => Queue(actor, group, time, 0);

    internal static void Queue(Entity actor, int group, double time, double duration)
    {
        if (!double.IsFinite(time) || WeaponClasses.VisualFamily(group) is not { } family) return;
        var world = CombatHotbar.CurrentWorld;
        if (world == null || !world.EntityManager.HasComponent<Equipment>(actor)) return;
        var held = world.EntityManager.GetComponentData<Equipment>(actor).WeaponSlot.SlotId;
        if (!WeaponClasses.UsesVisual(WeaponClasses.ForItem(world, held), family)) return;
        var cast = new Cast(actor, group, time, time + Math.Max(0, duration), Time.realtimeSinceStartupAsDouble + .5);
        for (int i = 0; i < active.Count; i++)
        {
            if (active[i].Actor != actor) continue;
            var old = active[i];
            if (time > old.Started || (group == old.Group && time == old.Started && cast.EndsAt > old.EndsAt)) active[i] = cast;
            return;
        }
        active.Add(cast);
    }

    // Only casts which actually started can reach the renderer. Native state
    // decides when the attack is interrupted, replaced or finishes recovery.
    [HarmonyPrefix, HarmonyPatch(typeof(HybridEquipmentSystem), nameof(HybridEquipmentSystem.OnUpdate))]
    private static void BeginPass(HybridEquipmentSystem __instance)
    {
        if (active.Count == 0) return;
        var world = CombatHotbar.CurrentWorld;
        if (world == null || world.Pointer != __instance.World.Pointer) return;
#if CLASSV1_DEV
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        var em = world.EntityManager;
        double now = Time.realtimeSinceStartupAsDouble;
        double gameTime = double.NaN;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var cast = active[i];
            var actor = cast.Actor;
            bool local = actor == CombatHotbar.Owner;
            if (!em.HasComponent<AbilityBar_Shared>(actor) || !em.HasComponent<Equipment>(actor) ||
                (local && !CombatHotbar.InCombat))
            { active.RemoveAt(i); continue; }
            var bar = em.GetComponentData<AbilityBar_Shared>(actor);
            if (local && em.HasComponent<AbilityBar_Client>(actor))
            {
                var prediction = em.GetComponentData<AbilityBar_Client>(actor);
                if (prediction.IsSimulating && prediction.SimulatedData.CastGroupPrefabGuid.GuidHash == cast.Group &&
                    prediction.SimulatedData.CastStartTime >= bar.CastStartTime)
                    bar = prediction.SimulatedData;
            }
            // These attacks continue on a native effect after the opening cast.
            bool channel = HasVisualEffect(em, actor, cast.Group);
            bool same = bar.CastGroupPrefabGuid.GuidHash == cast.Group && bar.CastStartTime >= cast.Started - .001;
            if (!channel && !same)
            {
                if (double.IsNaN(gameTime) && world.GetExistingSystemManaged<ClientScriptMapper>() is { } mapper)
                    gameTime = mapper._ClientGameManager.ServerTime.Time;
                // A confirmed, short server cast can start and finish between two snapshots.
                // Use its actual ability duration until the corresponding snapshot arrives.
                if (bar.CastStartTime > cast.Started + .001 || !(gameTime < cast.EndsAt))
                {
                    if (now >= cast.WaitUntil || bar.CastStartTime > cast.Started + .001) active.RemoveAt(i);
                    continue;
                }
            }
            if (!channel && same && (bar.ThisFrameState == AbilityCastingState.Interrupted || !bar.IsCasting()))
            {
                if (double.IsNaN(gameTime) && world.GetExistingSystemManaged<ClientScriptMapper>() is { } clock)
                    gameTime = clock._ClientGameManager.ServerTime.Time;
                if (bar.ThisFrameState == AbilityCastingState.Interrupted || double.IsNaN(gameTime) || !bar.IsPostCasting(gameTime))
                {
                    if (now >= cast.WaitUntil || bar.CastStartTime >= cast.Started) active.RemoveAt(i);
                    continue;
                }
            }
            var equipment = em.GetComponentData<Equipment>(actor);
            var held = equipment.WeaponSlot.SlotId;
            var donor = VisualItem(world, held, WeaponClasses.VisualFamily(cast.Group)!.Value);
            if (donor.GuidHash == 0 || (local && ClassModeHud.LockedWeapon != held.GuidHash))
            { active.RemoveAt(i); continue; }
            Present(em, actor, equipment, donor);
        }
#if CLASSV1_DEV
        GameplayFrameTiming.VisualElapsed(start, true, changes.Count);
#endif
    }

    private static bool HasVisualEffect(EntityManager em, Entity actor, int group) => group switch
    {
        (int)ExtraSkill.ThousandSpears => WeaponClasses.SpearRecastAvailable(em, actor),
        (int)ExtraSkill.FanTheHammer => WeaponClasses.HasLiveBuff(em, actor, -1028216735),
        (int)ExtraSkill.WhipPrimary or (int)ExtraSkill.AerialWhipTwirl or (int)ExtraSkill.EntanglingWhip =>
            WeaponClasses.HasLiveBuff(em, actor, 935949254) || WeaponClasses.HasLiveBuff(em, actor, -956620578),
        _ => false
    };

    private static PrefabGUID VisualItem(World world, PrefabGUID held, WeaponType donorFamily)
    {
        if (held.GuidHash == 0) return default;
        var key = (held.GuidHash, donorFamily);
        if (counterparts.TryGetValue(key, out var cached)) return cached;
        var prefabs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
        if (prefabs == null || !prefabs._PrefabLookupMap.TryGetName(held, out var name)) return default;
        var definition = WeaponClasses.ForItem(world, held);
        var weapon = WeaponClasses.Donor(definition, donorFamily);
        if (definition == null || weapon == null) return default;
        string prefix = "Item_Weapon_" + definition.MainWeapon.ItemStem + "_";
        string tier = name.StartsWith(prefix, StringComparison.Ordinal) ? name.Substring(prefix.Length) : "";
        if (tier == "T06_Iron_UndeadGeneral") tier = "T06_Iron_Reinforced";
        string donorPrefix = "Item_Weapon_" + weapon.ItemStem + "_";
        if (!prefabs.SpawnableNameToPrefabGuidDictionary.TryGetValue(donorPrefix + tier, out var donor))
        {
            // A named unique does not always have an equivalent donor variant.
            if (!tier.StartsWith("Unique_T08", StringComparison.Ordinal) ||
                !prefabs.SpawnableNameToPrefabGuidDictionary.TryGetValue(donorPrefix + "T08_Sanguine", out donor))
                donor = new PrefabGUID(weapon.IronItem);
        }
        if (!WeaponClasses.TryEquipment(world, donor, out var source) || source.WeaponType != donorFamily) return default;
        counterparts[key] = donor;
        return donor;
    }

    private static void Present(EntityManager em, Entity actor, Equipment equipment, PrefabGUID blades)
    {
        var slot = equipment.WeaponSlot;
        if (slot.HideEquipment || slot.SlotId.GuidHash == 0) return;
        var originalCycle = equipment.WeaponRunCycle;
        if (!displayCycles.TryGetValue(blades.GuidHash, out var nativeCycle))
        {
            if (WeaponClasses.TryEquipment(em.World, blades, out var item))
            {
                var prefabs = em.World.GetExistingSystemManaged<PrefabCollectionSystem>();
                if (prefabs._PrefabLookupMap.TryGetValue(item.BuffGuid, out var carrier) &&
                    em.HasComponent<ProjectM.Gameplay.Scripting.Script_SetWeaponRunCycle_DataClient>(carrier))
                    nativeCycle = (int)em.GetComponentData<ProjectM.Gameplay.Scripting.Script_SetWeaponRunCycle_DataClient>(carrier).WeaponType;
                displayCycles[blades.GuidHash] = nativeCycle;
            }
        }
        int displayCycle = nativeCycle ?? originalCycle.Value;
        changes.Add(new(actor, slot, originalCycle, displayCycle, blades));
        equipment.WeaponRunCycle._Value = displayCycle;
        slot.SlotId = blades;
        slot.TransmogIndex = 0;
        slot.TransmogKey = default;
        equipment.WeaponSlot = slot;
        em.SetComponentData(actor, equipment);
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(HybridEquipmentSystem), nameof(HybridEquipmentSystem.OnUpdate))]
    private static void EndPass(HybridEquipmentSystem __instance)
    {
        if (changes.Count == 0) return;
#if CLASSV1_DEV
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        Restore(__instance.EntityManager);
#if CLASSV1_DEV
        GameplayFrameTiming.VisualElapsed(start, false, 0);
#endif
    }

    private static void Restore(EntityManager em)
    {
        try
        {
            foreach (var change in changes)
            {
                if (!em.Exists(change.Actor) || !em.HasComponent<Equipment>(change.Actor)) continue;
                var equipment = em.GetComponentData<Equipment>(change.Actor);
                var slot = equipment.WeaponSlot;
                if (slot.SlotId != change.Donor || slot.SlotEntity._Entity != change.Original.SlotEntity._Entity) continue;
                if (equipment.WeaponRunCycle.Value == change.DisplayCycle) equipment.WeaponRunCycle = change.OriginalCycle;
                slot.SlotId = change.Original.SlotId;
                slot.TransmogIndex = change.Original.TransmogIndex;
                slot.TransmogKey = change.Original.TransmogKey;
                equipment.WeaponSlot = slot;
                em.SetComponentData(change.Actor, equipment);
#if CLASSV1_DEV
                if (!reportedModels.Contains((change.Original.SlotId.GuidHash, change.Donor.GuidHash)) &&
                    em.HasComponent<HybridModelUser>(change.Actor))
                {
                    var model = em.GetComponentData<HybridModelUser>(change.Actor).HybridEntity;
                    if (em.HasComponent<HybridCurrentEquipment>(model) &&
                        em.GetComponentData<HybridCurrentEquipment>(model).WeaponSlot.Current.PrefabGUID == change.Donor &&
                        reportedModels.Add((change.Original.SlotId.GuidHash, change.Donor.GuidHash)))
                        ProbeInput.Events.LogInfo($"Native weapon model attached: held={change.Original.SlotId.GuidHash} displayed={change.Donor.GuidHash}.");
                }
#endif
            }
        }
        finally { changes.Clear(); }
    }

    internal static void Clear()
    {
        active.Clear();
        counterparts.Clear();
        displayCycles.Clear();
#if CLASSV1_DEV
        reportedModels.Clear();
#endif
    }
}
