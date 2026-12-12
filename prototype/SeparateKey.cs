using System;
using System.Collections.Generic;
using HarmonyLib;
using ClassV1.Input;
using ProjectM;
using ProjectM.Network;
using ProjectM.Scripting;
using Stunlock.Core;
using Unity.Collections;
using Unity.Entities;
using VampireCommandFramework;

namespace ClassV1.Probe;

public static class SeparateKey
{
    private static readonly Dictionary<(ulong, ExtraSkill), double> ReadyAt = new();
    private static readonly Dictionary<(ulong, ExtraSkill), double> PendingUntil = new();
    private static readonly HashSet<(ulong, ExtraSkill)> HudSkills = new();
    private readonly record struct FollowUp(Entity Actor, ExtraSkill Skill, Entity Weapon, double Until, bool Active);
    private static readonly List<FollowUp> FollowUps = new();
    private readonly record struct CooldownWatch(ulong Player, ExtraSkill Skill, Entity Actor, Entity Group, double Started);
    private static readonly List<CooldownWatch> Watches = new();
    private static readonly Dictionary<ExtraSkill, float> Durations = new();
    private static string Name(ExtraSkill skill) => skill.Name();

    // Read the cooldown from this world's spell data before accepting the first request.
    internal static bool LoadDuration(World world, ExtraSkill skill)
    {
        if (Durations.ContainsKey(skill)) return true;
        var prefabs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
        if (prefabs == null || !prefabs.GameDataInitialized ||
            !prefabs._PrefabLookupMap.TryGetValue(new PrefabGUID((int)skill), out var group)) return false;
        var em = world.EntityManager;
        float baseCooldown = 0;
        if (em.HasBuffer<AbilityGroupStartAbilitiesBuffer>(group))
        {
            foreach (var start in em.GetBuffer<AbilityGroupStartAbilitiesBuffer>(group))
            {
                if (!prefabs._PrefabLookupMap.TryGetValue(start.PrefabGUID, out var ability) ||
                    !em.HasComponent<AbilityCooldownData>(ability)) continue;
                baseCooldown = em.GetComponentData<AbilityCooldownData>(ability).Cooldown._Value;
                if (baseCooldown > 0) break;
            }
        }
        if (baseCooldown <= 0 && em.HasComponent<AbilityCooldownData>(group))
            baseCooldown = em.GetComponentData<AbilityCooldownData>(group).Cooldown._Value;
        if (!(baseCooldown > 0) || !float.IsFinite(baseCooldown)) return false;
        Durations.Add(skill, baseCooldown);
        ClassProbe.Events.LogInfo($"Verified {Name(skill)} prefab and base cooldown: {baseCooldown:0.###}s.");
        return true;
    }

    [Command("classstrike", description: "Use Elusive Strike if available on your class.")]
    public static void Request(ChatCommandContext ctx) => Request(ctx, ExtraSkill.ElusiveStrike);

    [Command("classcamo", description: "Use Camouflage if available on your class.")]
    public static void RequestCamouflage(ChatCommandContext ctx) => Request(ctx, ExtraSkill.Camouflage);

    [Command("classcastjavelin", description: "Throw Javelin or dash to the active javelin.")]
    public static void RequestJavelin(ChatCommandContext ctx) => Request(ctx, ExtraSkill.Javelin);

    [Command("classcastsweep", description: "Use Sweeping Strike if available on your class.")]
    public static void RequestSweep(ChatCommandContext ctx) => Request(ctx, ExtraSkill.SweepingStrike);

    [Command("classskill", description: "Use one of the extra skills on your current class.")]
    public static void RequestSkill(ChatCommandContext ctx, int group) => Request(ctx, (ExtraSkill)group);

    private static void Request(ChatCommandContext ctx, ExtraSkill skill)
    {
        var world = WorldUtility.FindServerWorld();
        var em = world.EntityManager;
        var who = ctx.Event.SenderCharacterEntity;
        var kit = HarvestTrial.ActiveClass(world, who);
        if (kit == null || kit.Kit.CooldownSlot(skill) is not { } slot)
        {
            ctx.Reply("That skill is unavailable on your current class.");
            return;
        }
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        if (!WeaponClasses.NativeAbilities(world, em.GetComponentData<Equipment>(who).WeaponSlot.SlotId).Allows(slot))
        {
            ctx.Reply($"{Name(skill)} unlocks with the equipped weapon's {(slot is ClassSlot.WeaponSkill3 or ClassSlot.WeaponSkill5 ? "first" : "second")} weapon skill.");
            return;
        }
        var group = game.GetAbilityGroup(who, 0);
        if (!em.Exists(group) || !em.HasComponent<PrefabGUID>(group) ||
            (!IsGroup(em, group, WeaponClasses.NativeMainPrimary(world, em.GetComponentData<Equipment>(who).WeaponSlot.SlotId)) &&
             !(kit.MainWeapon == ClassRoster.Slashers && IsGroup(em, group, ClassProbe.Ambush))))
        {
            LogDecline(skill, who, "native bar");
            ctx.Reply($"Return to the on-foot {kit.Main} ability bar.");
            return;
        }
        if (kit == WeaponClasses.GraveWarden && skill is (ExtraSkill.Javelin or ExtraSkill.SweepingStrike) &&
            (IsGroup(em, game.GetAbilityGroup(who, 1), JavelinTrace.Throw) || IsGroup(em, game.GetAbilityGroup(who, 1), JavelinTrace.Recast) ||
             IsGroup(em, game.GetAbilityGroup(who, 4), ClassProbe.SweepingStrike) || IsGroup(em, game.GetAbilityGroup(who, 4), ClassProbe.Camouflage)))
        {
            ctx.Reply("Equip the Iron Reaper with Tendon Swing on Q and Howling Reaper on E.");
            return;
        }
        if (!LoadDuration(world, skill)) { ctx.Reply($"{Name(skill)} cooldown data is unavailable."); return; }
        double now = game.ServerTime;
        ulong player = ctx.User.PlatformId;
        var key = (player, skill);
        if (PendingUntil.TryGetValue(key, out var pending) && pending > now)
        {
            LogDecline(skill, who, "request pending");
            return;
        }
        if (PendingUntil.Remove(key))
            ClassProbe.Events.LogInfo($"Previous request for character {who.Index} had no confirmed cast start.");
        var snapshot = ReadCooldown(em, game, who, player, skill);
        double remaining = snapshot.Remaining(now);
        if (remaining > 0 && !snapshot.CanRecast)
        {
            LogDecline(skill, who, FormattableString.Invariant($"cooldown {remaining:F3}s"));
            if (WantsHud(player, skill)) SendHud(em, ctx.User, snapshot, skill);
            else ctx.Reply($"{Name(skill)} cooldown: {remaining:0.0}s.");
            return;
        }
        // During concealment slot 3 correctly holds the empowered attack. A repeat
        // press belongs to the cooldown check above, not an equipment error.
        if (skill == ExtraSkill.Camouflage)
        {
            var weaponE = game.GetAbilityGroup(who, 4);
            if (IsGroup(em, weaponE, ClassProbe.Camouflage) ||
                !IsGroup(em, game.GetAbilityGroup(who, 3), ClassProbe.SlasherPrimary))
            {
                LogDecline(skill, who, "camouflage loadout");
                ctx.Reply("Camouflage requires the Slasher Secondary to be ready and a separate weapon E.");
                return;
            }
        }
        if (!CanStart(em, who, now, snapshot.CanRecast ? skill : null))
        {
            LogDecline(skill, who, "current action or state");
            ctx.Reply($"{Name(skill)} is blocked during your current action or state.");
            return;
        }

        // A rejected dispatch only reserves a short window. The real timer starts on a native cast event.
        PendingUntil[key] = now + 0.75;
        try
        {
            ClassProbe.Events.LogInfo($"Requested {Name(skill)} utc={DateTime.UtcNow:O} character={who.Index}.");
            int castGroup = snapshot.CanRecast ? skill.RecastGroup() : (int)skill;
            game.ForceCastAbilityGroup(who, new PrefabGUID(castGroup));
        }
        catch { PendingUntil.Remove(key); throw; }
    }

    [System.Diagnostics.Conditional("CLASSV1_DEV")]
    private static void LogDecline(ExtraSkill skill, Entity who, string reason) =>
        ClassProbe.Events.LogInfo($"ExtraKeyDeclined utc={DateTime.UtcNow:O} skill={Name(skill)} actor={who.Index} reason={reason}");

    private static bool IsGroup(EntityManager em, Entity group, int id) =>
        em.Exists(group) && em.HasComponent<PrefabGUID>(group) && em.GetComponentData<PrefabGUID>(group).GuidHash == id;

    internal static bool JavelinDashPending(ulong player, double now) =>
        PendingUntil.TryGetValue((player, ExtraSkill.Javelin), out double until) && until > now;

    private static bool WantsHud(ulong player, ExtraSkill skill) => HudSkills.Contains((player, skill));

    internal static bool CanStart(EntityManager em, Entity who, double now, ExtraSkill? followUp = null)
    {
        if (!em.HasComponent<Health>(who) || em.GetComponentData<Health>(who).IsDead ||
            !em.HasComponent<AbilityBar_Shared>(who)) return false;
        var bar = em.GetComponentData<AbilityBar_Shared>(who);
        // A native follow-up may interrupt its own opener. Other casts and outside CC still win.
        bool ownOpener = followUp is { } opener && (bar.CastGroupPrefabGuid.GuidHash == (int)opener ||
            (opener == ExtraSkill.ThousandSpears && !bar.IsCasting() && WeaponClasses.SpearRecastAvailable(em, who)));
        if ((!ownOpener && (bar.IsCasting() || bar.IsPostCasting(now))) ||
            (em.HasComponent<Shapeshift>(who) && em.GetComponentData<Shapeshift>(who).IsShapeshifted._Value)) return false;
        if (em.HasBuffer<BuffBuffer>(who))
        {
            foreach (var buff in em.GetBuffer<BuffBuffer>(who))
            {
                if ((followUp is { } skill && buff.PrefabGuid.GuidHash == skill.RecastBuff()) ||
                    !em.Exists(buff.Entity) || !em.HasComponent<BuffModificationFlagData>(buff.Entity)) continue;
                long flags = em.GetComponentData<BuffModificationFlagData>(buff.Entity).ModificationTypes;
                if ((flags & (long)BuffModificationTypes.AbilityCastImpair) != 0) return false;
            }
        }
        return true;
    }

    internal static void RecordStart(World world, Entity who, ExtraSkill skill, Entity nativeGroup = default)
    {
        if (!LoadDuration(world, skill)) return;
        var em = world.EntityManager;
        var user = em.GetComponentData<PlayerCharacter>(who).UserEntity;
        if (!em.Exists(user) || !em.HasComponent<User>(user)) return;
        var recipient = em.GetComponentData<User>(user);
        ulong player = recipient.PlatformId;
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        PendingUntil.Remove((player, skill));
        if (skill.RecastGroup() != 0)
        {
            FollowUps.RemoveAll(w => w.Actor == who && w.Skill == skill);
            var weapon = em.GetComponentData<Equipment>(who).WeaponSlot.SlotEntity._Entity;
            FollowUps.Add(new(who, skill, weapon, game.ServerTime + Durations[skill], false));
        }
        ReadyAt[(player, skill)] = game.ServerTime + Durations[skill];
        if (nativeGroup != Entity.Null)
        {
            Watches.RemoveAll(w => w.Player == player && w.Skill == skill);
            Watches.Add(new(player, skill, who, nativeGroup, game.ServerTime));
        }
        if (WantsHud(player, skill)) SendHud(em, recipient, ReadCooldown(em, game, who, player, skill), skill);
    }

    // The native group can publish its cooldown on cast completion, after the cast-start event.
    internal static void SampleNativeCooldowns(World world)
    {
        if (Watches.Count == 0 && FollowUps.Count == 0) return;
        var em = world.EntityManager;
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        for (int i = FollowUps.Count - 1; i >= 0; i--)
        {
            var watch = FollowUps[i];
            bool valid = game.ServerTime < watch.Until && HarvestTrial.ActiveClass(world, watch.Actor)?.Kit.CooldownSlot(watch.Skill) != null &&
                em.GetComponentData<Equipment>(watch.Actor).WeaponSlot.SlotEntity._Entity == watch.Weapon;
            bool active = valid && WeaponClasses.HasLiveBuff(em, watch.Actor, watch.Skill.RecastBuff());
            if (!valid || (!active && watch.Active)) FollowUps.RemoveAt(i);
            else if (active != watch.Active) FollowUps[i] = watch with { Active = active };
            if (active != watch.Active && TryRecipient(em, watch.Actor, out var user) && WantsHud(user.PlatformId, watch.Skill))
                SendHud(em, user, ReadCooldown(em, game, watch.Actor, user.PlatformId, watch.Skill), watch.Skill);
        }
        for (int i = Watches.Count - 1; i >= 0; i--)
        {
            var watch = Watches[i];
            if (!em.Exists(watch.Group) || !em.Exists(watch.Actor) || game.ServerTime - watch.Started > Durations[watch.Skill])
            {
                Watches.RemoveAt(i);
                continue;
            }
            if (!em.HasComponent<AbilityCooldownState>(watch.Group)) continue;
            double end = em.GetComponentData<AbilityCooldownState>(watch.Group).CooldownEndTime;
            if (!double.IsFinite(end) || end <= game.ServerTime) continue;
            ReadyAt[(watch.Player, watch.Skill)] = end;
            Watches.RemoveAt(i);
            if (WantsHud(watch.Player, watch.Skill) && TryRecipient(em, watch.Actor, out var user))
                SendHud(em, user, ReadCooldown(em, game, watch.Actor, watch.Player, watch.Skill), watch.Skill);
        }
    }

    internal static bool TryRecipient(EntityManager em, Entity actor, out User user)
    {
        user = default;
        if (!em.Exists(actor) || !em.HasComponent<PlayerCharacter>(actor)) return false;
        var entity = em.GetComponentData<PlayerCharacter>(actor).UserEntity;
        if (!em.Exists(entity) || !em.HasComponent<User>(entity)) return false;
        user = em.GetComponentData<User>(entity);
        return true;
    }

    internal static void RecordFollowUp(World world, Entity actor, ExtraSkill skill)
    {
        var em = world.EntityManager;
        if (!TryRecipient(em, actor, out var user)) return;
        FollowUps.RemoveAll(w => w.Actor == actor && w.Skill == skill);
        PendingUntil.Remove((user.PlatformId, skill));
        if (WantsHud(user.PlatformId, skill))
            SendHud(em, user, ReadCooldown(em, world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager(), actor, user.PlatformId, skill), skill);
    }

    private static CooldownSnapshot ReadCooldown(EntityManager em, ServerGameManager game, Entity who, ulong player, ExtraSkill skill)
    {
        double now = game.ServerTime;
        var id = new PrefabGUID((int)skill);
        double end = Math.Max(now, ReadyAt.GetValueOrDefault((player, skill)));
        if (game.GetAbilityGroup(who, id) != Entity.Null)
            end = Math.Max(end, now + game.GetAbilityGroupCooldown(who, id));
        bool canRecast = false;
        if (skill.RecastGroup() != 0)
            foreach (var watch in FollowUps)
                if (watch.Actor == who && watch.Skill == skill && watch.Until > now &&
                    em.HasComponent<Equipment>(who) && watch.Weapon == em.GetComponentData<Equipment>(who).WeaponSlot.SlotEntity._Entity &&
                    WeaponClasses.HasLiveBuff(em, who, skill.RecastBuff()))
                { canRecast = true; break; }
        return new CooldownSnapshot(now, end, Durations[skill], canRecast);
    }

    [Command("classhud", description: "Synchronize the local extra skill cooldown tiles.")]
    public static void SyncHud(ChatCommandContext ctx, bool both = false, bool twinblade = false)
    {
        var world = WorldUtility.FindServerWorld();
        var em = world.EntityManager;
        var who = ctx.Event.SenderCharacterEntity;
        var kit = HarvestTrial.ActiveClass(world, who)?.Kit;
        if (kit == null) return;
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        ulong player = ctx.User.PlatformId;
        foreach (var skill in ExtraSkills.CooldownSkills)
        {
            var slot = kit.CooldownSlot(skill);
            bool requested = slot == ClassSlot.WeaponSkill3 || (both && slot == ClassSlot.WeaponSkill4) ||
                (twinblade && slot is ClassSlot.WeaponSkill5 or ClassSlot.WeaponSkill6);
            if (!requested) { HudSkills.Remove((player, skill)); continue; }
            if (!LoadDuration(world, skill)) continue;
            HudSkills.Add((player, skill));
            SendHud(em, ctx.User, ReadCooldown(em, game, who, player, skill), skill);
        }
    }

    private static void SendHud(EntityManager em, User recipient, CooldownSnapshot snapshot, ExtraSkill skill)
    {
        FixedString512Bytes message = snapshot.Encode(skill);
        ServerChatUtils.SendSystemMessageToClient(em, recipient, ref message);
    }
}

[HarmonyPatch(typeof(ServerBootstrapSystem), nameof(ServerBootstrapSystem.OnUpdate))]
internal static class WorldPreflight
{
    private static bool ready;
    internal static bool PrimariesReady { get; private set; }
    [HarmonyPostfix]
    private static void Postfix(ServerBootstrapSystem __instance)
    {
        if (!ready)
        {
            ready = true;
            foreach (var skill in ExtraSkills.CooldownSkills)
                ready &= SeparateKey.LoadDuration(__instance.World, skill);
        }
        SeparateKey.SampleNativeCooldowns(__instance.World);
        if (!PrimariesReady) PrimariesReady = BorrowedPrimary.CheckPrefabs(__instance.World);
#if CLASSV1_DEV
        if (ClassProbe.TracePlaytests) SlasherComparison.SampleRecovery(__instance.World);
#endif
    }
}
