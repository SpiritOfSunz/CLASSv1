using HarmonyLib;
using ProjectM;
using ProjectM.UI;
using Unity.Entities;
using UnityEngine;

namespace ClassV1.Input;

internal static class CombatBarKeys
{
    private static int lastBlockedFrame = -1;

    internal static bool Owns(World? world, InputState inputs) =>
        world != null && world.IsCreated && CombatHotbar.CurrentWorld?.Pointer == world.Pointer &&
        ClassModeHud.InCombat(world) && !ActionWheelSystem.IsWheelActive &&
        !(inputs.InputsPressed.IsCreated && inputs.IsInputPressed(ButtonInputAction.BlockActionBar));

    internal static void Dispatch(World world, InputState inputs, InputActionSystem? controls)
    {
        int edges = CombatBarInputs.Presses(inputs);
        if (edges == 0) return;
        // The action-bar mapper and the gameplay mapper can belong to different
        // input contexts. Each supplies its own controls when available.
        string? blocked = !Application.isFocused ? "game unfocused" :
            controls?._InputDisabled == true ? "input disabled" :
            StrikeBindingMenu.IsOpen ? "bindings menu" :
            ChatInputGate.BlockReason(world.GetExistingSystemManaged<ClientChatSystem>()) ??
            WeaponInput.OpenViewName<HUDMenu>() ?? WeaponInput.OpenViewName<EscapeMenuView>();
        if (blocked != null)
        {
            if (lastBlockedFrame != Time.frameCount)
                ProbeInput.Events.LogInfo($"Combat item binding ignored: {blocked} (slots mask {edges}).");
            lastBlockedFrame = Time.frameCount;
            return;
        }
        // Activate deduplicates a press seen by both native mappers in the same frame.
        for (int i = 0; i < CombatHotbar.Count; i++)
            if ((edges & (1 << i)) != 0) CombatHotbar.Activate(i, "binding", world);
    }
}

[HarmonyPatch(typeof(ActionBarParentMapper), nameof(ActionBarParentMapper.HandleInput))]
internal static class CombatItemBarInput
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix(ActionBarParentMapper __instance, InputState __0, out CombatBarInputs __state)
    {
        __state = default;
        if (!CombatBarKeys.Owns(__instance.World, __0)) return;
        CombatBarKeys.Dispatch(__instance.World, __0, __instance._InputActionSystem);
        __state.Apply(__0);
    }

    [HarmonyFinalizer, HarmonyPriority(Priority.Last)]
    private static void Restore(InputState __0, CombatBarInputs __state) => __state.Restore(__0);
}

[HarmonyPatch(typeof(GameplayInputSystem), nameof(GameplayInputSystem.HandleInput))]
internal static class CombatGameplayBarInput
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix(GameplayInputSystem __instance, InputState __0, out CombatBarInputs __state)
    {
        __state = default;
        if (!CombatBarKeys.Owns(__instance.World, __0)) return;
        CombatBarKeys.Dispatch(__instance.World, __0, __instance._InputActionSystem);
        __state.Apply(__0);
    }

    [HarmonyFinalizer, HarmonyPriority(Priority.Last)]
    private static void Restore(InputState __0, CombatBarInputs __state) => __state.Restore(__0);
}
