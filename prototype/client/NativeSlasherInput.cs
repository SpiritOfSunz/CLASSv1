using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using ProjectM.UI;
using Stunlock.Core;
using Unity.Entities;
using UnityEngine;

namespace ClassV1.Input;

// Present the configured primary binding as Ability4 only while the game reads input.
// Both the local ability mapper and the synchronized input mapper see the same edges.
[HarmonyPatch]
internal static class NativeSlasherInput
{
    private const ButtonInputAction Action = ButtonInputAction.Ability4;
    internal const int CamouflageAmbush = SlasherAppearance.Ambush;
    private static KeyCode sampledKey;
    private static readonly PrimaryHold Hold = new();
    private static int sampledFrame = -1;
    private static IntPtr sampledWorld;
    private static Entity owner;
    private static PrimaryButton sample;
    private static bool ownsSlot;

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(GameplayInputSystem), nameof(GameplayInputSystem.HandleInput));
        yield return AccessTools.Method(typeof(AbilityInputSystem), nameof(AbilityInputSystem.HandleInput));
    }

    private static PrimaryButton Read(World world, InputState inputs)
    {
        if (sampledWorld != world.Pointer)
        {
            Hold.Reset();
            owner = Entity.Null;
            sampledFrame = -1;
            sampledWorld = world.Pointer;
        }
        if (sampledFrame == Time.frameCount) return sample;
        sample = PrimaryButton.Idle;
        ownsSlot = false;
        var key = ProbeInput.Key(ClassSlot.Secondary);
        bool bindingChangedDuringHold = Hold.Active && key != sampledKey;
        bool down = key != KeyCode.None && UnityEngine.Input.GetKeyDown(key);
        sampledKey = key;
        // Mappers can receive different input lists in the same frame. An empty
        // pass must not prevent another mapper from filtering a physical Ability4.
        if (!down && !Hold.Active && !NativeSlotInputs.HasAction(inputs)) return sample;
        sampledFrame = Time.frameCount;
        if (!ProbeInput.IsTestWorld(world) ||
            !ConsoleShared.TryGetLocalCharacterInCurrentWorld(out var who, world)) { Hold.Reset(); return sample; }
        if (owner != who) { Hold.Reset(); owner = who; }

        var em = world.EntityManager;
        var mapper = world.GetExistingSystemManaged<AbilityInputSystem>();
        if (mapper == null || !em.Exists(who) || !em.HasComponent<Equipment>(who) ||
            WeaponClasses.ForItem(world, em.GetComponentData<Equipment>(who).WeaponSlot.SlotId) is not { } definition ||
            !em.HasBuffer<AbilityGroupSlotBuffer>(who)) { Hold.Reset(); return sample; }

        var slots = em.GetBuffer<AbilityGroupSlotBuffer>(who, true);
        var components = mapper._ComponentManager;
        if (!AbilityInputSystem.TryGetAbilityGroupEntity(ref components, ref slots, Action, out var group) ||
            !em.Exists(group) || PrimaryGroup(em, group, definition.Kit.Secondary) == 0)
        {
            Hold.Reset();
            if (down) ProbeInput.Events.LogInfo($"Secondary binding {key} ignored because its native slot is unavailable.");
            return sample;
        }
        ownsSlot = true;
        if (!down && !Hold.Active) return sample;
        var chat = world.GetExistingSystemManaged<ClientChatSystem>();
        bool allowed = ClassModeHud.InCombat(world) && ClassModeHud.LockedWeapon == em.GetComponentData<Equipment>(who).WeaponSlot.SlotId.GuidHash && !bindingChangedDuringHold && key != KeyCode.None && Application.isFocused &&
            !mapper._InputActionSystem._InputDisabled && !StrikeBindingMenu.IsOpen && CombatCamera.AllowsPrimary &&
            ChatInputGate.BlockReason(chat) == null && !ActionWheelSystem.IsWheelActive;
        if (allowed && down) allowed = WeaponInput.OpenViewName<HUDMenu>() == null && WeaponInput.OpenViewName<EscapeMenuView>() == null;
        sample = Hold.Sample(down, key != KeyCode.None && UnityEngine.Input.GetKey(key), allowed);
        if (sample is PrimaryButton.Down or PrimaryButton.Up)
            ProbeInput.Events.LogInfo($"Native {definition.Secondary} primary {key} {sample} utc={DateTime.UtcNow:O} actor={who.Index}.");
        return sample;
    }

    private static int PrimaryGroup(EntityManager em, Entity group, ExtraSkill secondary)
    {
        int id = em.HasComponent<PrefabGUID>(group) ? em.GetComponentData<PrefabGUID>(group).GuidHash : 0;
        if (Matches(id, secondary)) return id;
        id = em.HasComponent<AbilityGroupState>(group) ? em.GetComponentData<AbilityGroupState>(group).GroupId.GuidHash : 0;
        return Matches(id, secondary) ? id : 0;
    }

    private static bool Matches(int group, ExtraSkill secondary) =>
        group == (int)secondary || (secondary == ExtraSkill.SlasherPrimary && group == CamouflageAmbush);

    internal static int HudGroup(World world, Entity who, ExtraSkill secondary)
    {
        var em = world.EntityManager;
        var mapper = world.GetExistingSystemManaged<AbilityInputSystem>();
        if (mapper == null || !em.HasBuffer<AbilityGroupSlotBuffer>(who)) return 0;
        var slots = em.GetBuffer<AbilityGroupSlotBuffer>(who, true);
        var components = mapper._ComponentManager;
        return AbilityInputSystem.TryGetAbilityGroupEntity(ref components, ref slots, Action, out var group) &&
            em.Exists(group) ? PrimaryGroup(em, group, secondary) : 0;
    }

    private struct MapperEdits
    {
        public NativeSlotInputs Secondary;
        public HarvestInputFilter Harvest;
    }

    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static void Prefix(ComponentSystemBase __instance, InputState inputState, MethodBase __originalMethod, out MapperEdits __state)
    {
        __state = default;
        var signal = Read(__instance.World, inputState);
#if CLASSV1_DEV
        var keys = CombatInputAudit.ChangedKeys(__instance.World);
        var before = keys == null ? null : CombatInputAudit.Actions(inputState);
#endif
        if (ownsSlot && !__state.Secondary.Apply(inputState, signal) && signal == PrimaryButton.Down)
            ProbeInput.Events.LogInfo("Secondary press had no spare input capacity.");
        if (ClassModeHud.InHarvest(__instance.World)) __state.Harvest.Apply(inputState);
#if CLASSV1_DEV
        if (keys != null)
            ProbeInput.Events.LogInfo($"CombatInput utc={DateTime.UtcNow:O} mapper={__originalMethod.DeclaringType?.Name} keys=[{keys}] before=[{before}] routed=[{CombatInputAudit.Actions(inputState)}]");
#endif
    }

    [HarmonyFinalizer]
    private static void Restore(InputState inputState, MapperEdits __state)
    {
        __state.Harvest.Restore(inputState);
        __state.Secondary.Restore(inputState);
    }
}
