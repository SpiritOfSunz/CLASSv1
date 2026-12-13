using System;
using System.Linq;
using BepInEx;
using ClassV1.Input;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using ProjectM;
using ProjectM.Scripting;
using Stunlock.Core;
using Unity.Collections;
using Unity.Entities;
using VampireCommandFramework;

namespace ClassV1.Probe;

[BepInPlugin("classv1.weaponprobe", "CLASSv1 weapon probe", "0.17.13")]
[BepInDependency("gg.deca.VampireCommandFramework")]
[BepInProcess("VRisingServer.exe")]
public sealed class ClassProbe : BasePlugin
{
    internal const int IronReaper = -2081286944;
    internal const int IronSlashers = -314614708;
    internal const int IronTwinblade = -1122389049;
    internal const int SweepingStrike = -1238817965;
    internal const int ElusiveStrike = -1545438316;
    internal const int TendonSwing = -345652149;
    internal const int ReaperPrimary = 784360484;
    internal const int SlasherPrimary = 1470213751;
    internal const int HowlingReaper = 1461754263;
    internal const int Camouflage = 1438305657;
    internal const int Ambush = -13231823;
    internal static PlaytestLog Events = null!;
#if CLASSV1_DEV
    internal static bool TracePlaytests { get; private set; }
#endif
    private readonly Harmony patches = new("classv1.weaponprobe");

    public override void Load()
    {
#if CLASSV1_DEV
        Events = Log;
        TracePlaytests = Config.Bind("Diagnostics", "TracePlaytests", false,
            "Record detailed weapon comparisons, resource payouts and consumable buffs. Restart the server after changing this.").Value;
#endif
        patches.PatchAll(typeof(ClassProbe).Assembly);
        CommandRegistry.RegisterAll();
#if CLASSV1_DEV
        Log.LogInfo("Registered CLASSv1 kits: " + string.Join(", ", ClassRoster.All.Select(c => c.Title)));
#endif
    }

    public override bool Unload()
    {
        PrivateHostReady.Close();
        CommandRegistry.UnregisterAssembly(typeof(ClassProbe).Assembly);
        patches.UnpatchSelf();
        return true;
    }

    [Command("beastkit", adminOnly: true, description: "Get Greatsword, Longbow and Spear for the private Beastslayer test.")]
    public static void GiveBeastKit(ChatCommandContext ctx) =>
        GiveWeapons(ctx, new[] { -768054337, -1993708658, 1853029976 },
            "Test kit ready. Equip the Iron Greatsword in Harvest, then toggle Combat for Beastslayer (Greatsword).");

    [Command("classkit", adminOnly: true, description: "Get a private test kit by main weapon, or use .classkit all for the 14 mains.")]
    public static void GiveKit(ChatCommandContext ctx, string weapon = "Reaper")
    {
        if (weapon.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            GiveWeapons(ctx, ClassRoster.All.Select(c => c.MainWeapon.IronItem).ToArray(), "All 14 Iron main weapons are ready.");
            return;
        }
        var kit = ClassRoster.All.FirstOrDefault(c => c.Main.Equals(weapon, StringComparison.OrdinalIgnoreCase));
        if (kit == null) { ctx.Reply("Use .classkit followed by a main weapon name, or .classkit all."); return; }
        GiveWeapons(ctx, new[] { kit.MainWeapon.IronItem, kit.SecondaryWeapon.IronItem, kit.ThirdWeapon.IronItem },
            $"Equip the Iron {kit.Main} in Harvest, then toggle Combat for {kit.Title}.");
    }

    private static void GiveWeapons(ChatCommandContext ctx, int[] weapons, string message)
    {
        var world = WorldUtility.FindServerWorld();
        var em = world.EntityManager;
        if (!InventoryUtilities.TryGetInventoryEntity(em, ctx.Event.SenderCharacterEntity, out var inventory))
        {
            ctx.Reply("Your inventory is not ready. Request the test kit after spawning.");
            return;
        }
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        foreach (int id in weapons)
        {
            var item = new PrefabGUID(id);
            if (game.GetInventoryItemCount(inventory, item) > 0 || HeldItem(em, ctx.Event.SenderCharacterEntity) == id)
                continue;
            if (!game.TryAddInventoryItem(inventory, item, 1).Success)
            {
                ctx.Reply("Make room in your inventory, then request your test kit again.");
                return;
            }
        }
        ctx.Reply(message);
    }

    internal static int HeldItem(EntityManager em, Entity character)
    {
        if (!em.HasComponent<Equipment>(character)) return 0;
        var held = em.GetComponentData<Equipment>(character).WeaponSlot.SlotEntity._Entity;
        return em.Exists(held) && em.HasComponent<PrefabGUID>(held)
            ? em.GetComponentData<PrefabGUID>(held).GuidHash : 0;
    }
}

[HarmonyPatch(typeof(AbilityCastStarted_SetupAbilityTargetSystem_Shared), nameof(AbilityCastStarted_SetupAbilityTargetSystem_Shared.OnUpdate))]
internal static class CastObserver
{
    [HarmonyPrefix]
    private static void Prefix(AbilityCastStarted_SetupAbilityTargetSystem_Shared __instance)
    {
        var em = __instance.EntityManager;
        var query = __instance.EntityQueries[0];
        if (query.IsEmptyIgnoreFilter) return;
        var events = query.ToComponentDataArray<AbilityCastStartedEvent>(Allocator.Temp);
        try
        {
            foreach (var cast in events)
            {
                if (!em.HasComponent<PlayerCharacter>(cast.Character) || !em.HasComponent<PrefabGUID>(cast.AbilityGroup)) continue;
                int group = em.GetComponentData<PrefabGUID>(cast.AbilityGroup).GuidHash;
                ClassPlateCommand.CastStarted(__instance.World, cast.Character, group, cast.Time,
                    em.HasComponent<AbilityCastTimeData>(cast.Ability) ? em.GetComponentData<AbilityCastTimeData>(cast.Ability).TotalCastTime : 0);
                var current = HarvestTrial.ActiveClass(__instance.World, cast.Character);
                BorrowedWeaponEffects.CastStarted(__instance.World, cast, current, group);
                if (current?.Kit.CooldownSlot((ExtraSkill)group) != null)
                    SeparateKey.RecordStart(__instance.World, cast.Character, (ExtraSkill)group, cast.AbilityGroup);
                else if (ExtraSkills.Recasts.TryGetValue(group, out var original) && current?.Kit.CooldownSlot(original) != null)
                    SeparateKey.RecordFollowUp(__instance.World, cast.Character, original);
                NativeConsumableFeedback.Started(__instance.World, cast, group);
#if CLASSV1_DEV
                if (!ClassProbe.TracePlaytests) continue;
                SlasherComparison.EndPrevious(cast.Character);
                bool primary = group == ClassProbe.SlasherPrimary || group == ClassProbe.ReaperPrimary;
                int held = ClassProbe.HeldItem(em, cast.Character);
                var equippedClass = WeaponClasses.ForItem(__instance.World, new PrefabGUID(held));
                bool warden = equippedClass == WeaponClasses.GraveWarden;
                if (equippedClass == WeaponClasses.Beastslayer)
                {
                    int focus = 0;
                    if (em.HasBuffer<BuffBuffer>(cast.Character))
                        foreach (var buff in em.GetBuffer<BuffBuffer>(cast.Character, true))
                            if (buff.PrefabGuid.GuidHash == 785836517 && em.HasComponent<Buff>(buff.Entity))
                            { focus = em.GetComponentData<Buff>(buff.Entity).Stacks; break; }
                    ClassProbe.Events.LogInfo($"Beastslayer comparison actor={cast.Character.Index} held={held} group={group} focusAtStart={focus} time={cast.Time:F3}");
                }
                bool sweep = group == ClassProbe.SweepingStrike && (held == ClassProbe.IronTwinblade || warden);
                bool javelin = (group is JavelinTrace.Throw or JavelinTrace.Recast) &&
                    (held == ClassProbe.IronTwinblade || warden);
                if (sweep || javelin || warden || held == ClassProbe.IronSlashers)
                {
                    RecordCombatCast(__instance.World, em, cast, group, held);
                    SlasherComparison.WatchOpeningSkill(__instance.World, group, held);
                    if (sweep) SlasherComparison.WatchSweepingStrike(__instance.World, cast, held);
                    if (javelin) SlasherComparison.WatchJavelin(__instance.World, cast, group, held);
                }
                if (!primary && group != ClassProbe.ElusiveStrike && group != ClassProbe.TendonSwing && group != ClassProbe.Camouflage) continue;
                if (primary)
                {
                    if (held != ClassProbe.IronSlashers && !warden) continue;
                    int step = em.Exists(cast.Ability) && em.HasComponent<PrefabGUID>(cast.Ability)
                        ? em.GetComponentData<PrefabGUID>(cast.Ability).GuidHash : 0;
                    ClassProbe.Events.LogInfo($"PrimaryStarted utc={System.DateTime.UtcNow:O} character={cast.Character.Index} held={held} group={group} ability={step}");
                    if (group == ClassProbe.SlasherPrimary)
                        SlasherComparison.OnSwing(__instance.World, cast, held, step);
                    continue;
                }
                ClassProbe.Events.LogInfo($"CastStarted utc={System.DateTime.UtcNow:O} character={cast.Character.Index} held={held} group={group}");
#endif
            }
        }
        finally { events.Dispose(); }
    }

#if CLASSV1_DEV
    private static void RecordCombatCast(World world, EntityManager em, AbilityCastStartedEvent cast, int group, int held)
    {
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        string matchingButtons = "";
        for (int i = 0; i <= (int)AbilityTypeEnum.Ultimate; i++)
        {
            var slotted = game.GetAbilityGroup(cast.Character, i);
            if (!em.Exists(slotted) || !em.HasComponent<PrefabGUID>(slotted) ||
                em.GetComponentData<PrefabGUID>(slotted).GuidHash != group) continue;
            AbilityHelpers.TryGetButtonInputActionFromGroupSlotIndex(i, out var button);
            if (matchingButtons.Length > 0) matchingButtons += ",";
            matchingButtons += $"{i}/{button}";
        }
        if (matchingButtons.Length == 0) matchingButtons = "off-bar";
        int ability = em.Exists(cast.Ability) && em.HasComponent<PrefabGUID>(cast.Ability)
            ? em.GetComponentData<PrefabGUID>(cast.Ability).GuidHash : 0;
        ClassProbe.Events.LogInfo($"CombatCast utc={System.DateTime.UtcNow:O} actor={cast.Character.Index} group={group} slots={matchingButtons} ability={ability} held={held}");
    }
#endif
}
