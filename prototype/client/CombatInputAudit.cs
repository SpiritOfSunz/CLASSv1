using System.Collections.Generic;
using ProjectM;
using ProjectM.Network;
using ProjectM.UI;
using Unity.Entities;
using UnityEngine;

namespace ClassV1.Input;

// Diagnostic for the private Iron Reaper playtest. Sample only combat controls
// during gameplay; both mappers can then log their view of the same transition.
internal static class CombatInputAudit
{
    internal static bool Enabled;
    private static readonly KeyCode[] Keys = { KeyCode.Mouse0, KeyCode.Mouse1, KeyCode.Space,
        KeyCode.LeftShift, KeyCode.RightShift, KeyCode.Q, KeyCode.E, KeyCode.F, KeyCode.R, KeyCode.C, KeyCode.T };
    private static readonly ButtonInputAction[] Buttons = { ButtonInputAction.Primary, ButtonInputAction.Ability4,
        ButtonInputAction.WeaponSkill1, ButtonInputAction.WeaponSkill2, ButtonInputAction.TravelSkill,
        ButtonInputAction.OffensiveSpell, ButtonInputAction.DefensiveSpell, ButtonInputAction.UltimateSpell };
    private static int frame = -1;
    private static System.IntPtr sampledWorld;
    private static bool tracking;
    private static string? edges;

    internal static string? ChangedKeys(World world)
    {
        if (!Enabled) return null;
        if (frame == Time.frameCount && sampledWorld == world.Pointer) return edges;
        frame = Time.frameCount;
        sampledWorld = world.Pointer;
        edges = null;
        if (!Application.isFocused || (!tracking && !UnityEngine.Input.anyKeyDown)) return null;
        int down = 0, up = 0;
        tracking = false;
        for (int i = 0; i < Keys.Length; i++)
        {
            if (UnityEngine.Input.GetKeyDown(Keys[i])) down |= 1 << i;
            if (UnityEngine.Input.GetKeyUp(Keys[i])) up |= 1 << i;
            tracking |= UnityEngine.Input.GetKey(Keys[i]);
        }
        if ((down | up) == 0 || !ProbeInput.IsTestWorld(world) || StrikeBindingMenu.IsOpen ||
            !ConsoleShared.TryGetLocalCharacterInCurrentWorld(out var who, world)) return null;
        var em = world.EntityManager;
        var chat = world.GetExistingSystemManaged<ClientChatSystem>();
        if (!em.Exists(who) || !em.HasComponent<Equipment>(who) ||
            em.GetComponentData<Equipment>(who).WeaponSlot.SlotId.GuidHash != ProbeInput.IronReaper ||
            ChatInputGate.BlockReason(chat) != null || ActionWheelSystem.IsWheelActive ||
            WeaponInput.OpenViewName<HUDMenu>() != null || WeaponInput.OpenViewName<EscapeMenuView>() != null) return null;
        var names = new List<string>();
        for (int i = 0; i < Keys.Length; i++)
        {
            if ((down & (1 << i)) != 0) names.Add(Keys[i] + "+");
            if ((up & (1 << i)) != 0) names.Add(Keys[i] + "-");
        }
        return edges = string.Join(",", names);
    }

    internal static string Actions(InputState state)
    {
        var names = new List<string>();
        foreach (var action in Buttons)
        {
            bool down = state.InputsDown.IsCreated && state.IsInputDown(action);
            bool held = state.InputsPressed.IsCreated && state.IsInputPressed(action);
            bool up = state.InputsUp.IsCreated && state.IsInputUp(action);
            if (down || held || up) names.Add($"{action}:{(down ? "D" : "")}{(held ? "H" : "")}{(up ? "U" : "")}");
        }
        return string.Join(",", names);
    }
}
