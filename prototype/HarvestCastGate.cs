using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using ProjectM.Scripting;
using Unity.Collections;
using Unity.Entities;

namespace ClassV1.Probe;

// The network reader writes the requested group to AbilityBar_Server. The input
// system then copies the player's buttons to EntityInput. Filter both before
// the simulation consumes them, leaving cast state and cooldowns to the game.
[HarmonyPatch(typeof(UpdateEntityInput_Server), nameof(UpdateEntityInput_Server.OnUpdate))]
internal static class HarvestCastGate
{
    private const SyncedButtonInputAction Restricted = SyncedButtonInputAction.WeaponSkill1 |
        SyncedButtonInputAction.WeaponSkill2 | SyncedButtonInputAction.DefensiveSpell | SyncedButtonInputAction.UltimateSpell;

    [HarmonyPostfix]
    private static void AfterNetworkInput(UpdateEntityInput_Server __instance)
    {
        var query = __instance.__query_1019327416_0;
        if (query.IsEmptyIgnoreFilter) return;
        var controllers = query.ToComponentDataArray<Controller>(Allocator.Temp);
        try
        {
            foreach (var controller in controllers) Filter(__instance.World, controller.Controlled._Entity);
        }
        finally { controllers.Dispose(); }
    }

    internal static void Filter(World world, Entity actor)
    {
        var em = world.EntityManager;
        if (!em.HasComponent<PlayerCharacter>(actor) || !em.HasComponent<AbilityBar_Server>(actor) ||
            !em.HasComponent<EntityInput>(actor)) return;
        var input = em.GetComponentData<EntityInput>(actor);
        var bar = em.GetComponentData<AbilityBar_Server>(actor);
        var buttons = input.State.InputsDown | input.State.InputsPressed;
        if ((buttons & (Restricted | SyncedButtonInputAction.Ability4)) == 0 && bar.ClientCastGroup == Entity.Null) return;
        if ((em.HasComponent<Shapeshift>(actor) && em.GetComponentData<Shapeshift>(actor).IsShapeshifted._Value) ||
            (em.HasComponent<Mounter>(actor) && em.GetComponentData<Mounter>(actor).MountEntity != Entity.Null)) return;

        if (HarvestTrial.ActiveClass(world, actor) is { } active)
        {
            if (em.HasComponent<AbilityGroupState>(bar.ClientCastGroup))
            {
                var requested = em.GetComponentData<AbilityGroupState>(bar.ClientCastGroup).GroupId.GuidHash;
                var skill = ExtraSkills.Recasts.TryGetValue(requested, out var opener) ? opener : (ExtraSkill)requested;
                if (active.Kit.CooldownSlot(skill) is { } slot &&
                    !WeaponClasses.NativeAbilities(world, em.GetComponentData<Equipment>(actor).WeaponSlot.SlotId).Allows(slot))
                {
                    bar.ClientCastGroup = Entity.Null;
                    em.SetComponentData(actor, bar);
                }
            }
            return;
        }
        var mask = Restricted;
        var kit = em.HasComponent<Equipment>(actor) ? WeaponClasses.ForItem(world, em.GetComponentData<Equipment>(actor).WeaponSlot.SlotId) : null;
        if (kit != null) mask |= SyncedButtonInputAction.Ability4;
        if ((buttons & mask) != 0)
        {
            input.State.InputsDown &= ~mask;
            input.State.InputsPressed &= ~mask;
            // Release can finish an already-started action.
            em.SetComponentData(actor, input);
        }
        if (!em.HasComponent<AbilityGroupState>(bar.ClientCastGroup)) return;
        var state = em.GetComponentData<AbilityGroupState>(bar.ClientCastGroup);
        // A donor group can stay on the character off-bar after changing modes.
        // The player's regular primary still works, including its native variants.
        bool offBarWeapon = WeaponClasses.VisualFamily(state.GroupId.GuidHash).HasValue &&
            (state.SlotIndex != (int)AbilityTypeEnum.Primary ||
             world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager().GetAbilityGroup(actor, 0) != bar.ClientCastGroup);
        if (state.Character._Entity != actor || offBarWeapon || (AbilityTypeEnum)state.SlotIndex is
                AbilityTypeEnum.Secondary or AbilityTypeEnum.Power or AbilityTypeEnum.Defensive or AbilityTypeEnum.Ultimate)
        {
            bar.ClientCastGroup = Entity.Null;
            em.SetComponentData(actor, bar);
        }
    }
}
