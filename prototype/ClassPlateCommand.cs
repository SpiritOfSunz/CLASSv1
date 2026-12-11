using System;
using System.Collections.Generic;
using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using ProjectM.Scripting;
using Unity.Collections;
using Unity.Entities;
using VampireCommandFramework;

namespace ClassV1.Probe;

[HarmonyPatch]
public static class ClassPlateCommand
{
    private static readonly Dictionary<PlateId, HashSet<Entity>> viewers = new();
    private static readonly List<Entity> expired = new();
    private static readonly List<PlateId> empty = new();
    private static IntPtr worldId;

    private static void InWorld(World world)
    {
        if (worldId == world.Pointer) return;
        viewers.Clear();
        worldId = world.Pointer;
    }

    private static bool Visible(EntityManager em, Entity actor, User user) =>
        user.IsConnected && em.HasComponent<PlayerCharacter>(actor) &&
        (!em.HasComponent<SyncToUserBitMask>(actor) || em.GetComponentData<SyncToUserBitMask>(actor).Value.HasUserBit(user.Index));

    [Command("classplates", description: "Subscribe to or leave the visible player's class label.")]
    public static void Read(ChatCommandContext ctx, string visible)
    {
        if (visible.Length > 240 || !ctx.User.IsConnected) return;
        var requested = visible.Split(',');
        if (requested.Length > PlateId.BatchSize) return;
        var world = WorldUtility.FindServerWorld();
        InWorld(world);
        var em = world.EntityManager;
        var lookup = world.GetExistingSystemManaged<ServerScriptMapper>()
            .GetSingleton<NetworkIdSystem.Singleton>()._NetworkIdLookupMap;
        var observer = ctx.Event.SenderUserEntity;
        var reply = new List<string>(requested.Length);
        foreach (var token in requested)
        {
            bool leave = token.StartsWith("-", StringComparison.Ordinal);
            if (!PlateId.TryRead(leave ? token.Substring(1) : token, out var id)) continue;
            if (leave)
            {
                if (viewers.TryGetValue(id,out var watchers) && watchers.Remove(observer) && watchers.Count == 0) viewers.Remove(id);
                continue;
            }
            if (!lookup.TryGetValue(NetworkId.CreateNormal(id.Index, id.Generation), out var actor) ||
                actor == ctx.Event.SenderCharacterEntity || !Visible(em, actor, ctx.User)) continue;
            if (!viewers.TryGetValue(id, out var set)) viewers.Add(id, set = new());
            set.Add(observer);
            int weapon = 0;
            if (HarvestTrial.WeaponLocked(actor) && em.HasComponent<Equipment>(actor))
            {
                var held = em.GetComponentData<Equipment>(actor).WeaponSlot.SlotId;
                if (WeaponClasses.ForItem(world, held) is { } kit && HarvestTrial.UsingClass(world, actor, kit)) weapon = held.GuidHash;
            }
            reply.Add($"{id}={weapon}");
        }
        if (reply.Count > 0) Send(em, ctx.User, PlateId.Prefix + string.Join(" ", reply));
    }

    internal static void ModeChanged(World world, Entity actor, int weapon)
    {
        InWorld(world);
        if (viewers.Count == 0 || !Identify(world.EntityManager, actor, out var id) || !viewers.ContainsKey(id)) return;
        Publish(world.EntityManager, actor, id, PlateId.Prefix + id + "=" + weapon);
    }

    // The native client can predict a cast. Its server confirmation also wakes
    // the visual if the cast was only simulated on the server.
    internal static void CastStarted(World world, Entity actor, int group, double started, float duration)
    {
        if (WeaponClasses.VisualFamily(group) is not { } family || !WeaponClasses.UsesVisual(HarvestTrial.ActiveClass(world, actor), family)) return;
        InWorld(world);
        var em = world.EntityManager;
        if (!Identify(em, actor, out var id)) return;
        string message = FormattableString.Invariant($"{PlateId.CastPrefix}{id} {group} {started:R} {duration:R}");
        if (SeparateKey.TryRecipient(em, actor, out var owner) && owner.IsConnected) Send(em,owner,message);
        Publish(em,actor,id,message);
    }

    private static bool Identify(EntityManager em, Entity actor, out PlateId id)
    {
        id = default;
        if (!em.HasComponent<NetworkId>(actor)) return false;
        var net = em.GetComponentData<NetworkId>(actor);
        if (net.Type != NetworkIdType.Normal) return false;
        id = new(net.Normal_Index,net.Normal_Generation);
        return true;
    }

    private static void Publish(EntityManager em, Entity actor, PlateId id, string text)
    {
        if (!viewers.TryGetValue(id, out var set)) return;
        expired.Clear();
        foreach (var observer in set)
        {
            if (!em.HasComponent<User>(observer)) { expired.Add(observer); continue; }
            var user = em.GetComponentData<User>(observer);
            if (Visible(em, actor, user)) Send(em, user, text);
            else expired.Add(observer);
        }
        foreach (var observer in expired) set.Remove(observer);
        if (set.Count == 0) viewers.Remove(id);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ServerBootstrapSystem), nameof(ServerBootstrapSystem.OnUserConnected))]
    private static void Welcome(ServerBootstrapSystem __instance, Stunlock.Network.NetConnectionId __0)
    {
        if (!__instance._NetEndPointToApprovedUserIndex.TryGetValue(__0, out int index)) return;
        var entity = __instance._ApprovedUsersLookup[index].UserEntity;
        var em = __instance.EntityManager;
        if (em.HasComponent<User>(entity))
            Send(em, em.GetComponentData<User>(entity), ClassModeState.HostAnnouncement);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ServerBootstrapSystem), nameof(ServerBootstrapSystem.OnUserDisconnected))]
    private static void Disconnected(ServerBootstrapSystem __instance)
    {
        if (viewers.Count == 0) return;
        var em = __instance.EntityManager;
        var lookup = __instance.World.GetExistingSystemManaged<ServerScriptMapper>()
            .GetSingleton<NetworkIdSystem.Singleton>()._NetworkIdLookupMap;
        empty.Clear();
        foreach (var (id, set) in viewers)
        {
            set.RemoveWhere(user => !em.HasComponent<User>(user) || !em.GetComponentData<User>(user).IsConnected);
            if (set.Count == 0 || !lookup.TryGetValue(NetworkId.CreateNormal(id.Index,id.Generation), out _)) empty.Add(id);
        }
        foreach (var id in empty) viewers.Remove(id);
    }

    internal static void ForgetViewer(Entity user)
    {
        empty.Clear();
        foreach (var pair in viewers) if (pair.Value.Remove(user) && pair.Value.Count == 0) empty.Add(pair.Key);
        foreach (var id in empty) viewers.Remove(id);
    }

    private static void Send(EntityManager em, User user, string text)
    {
        FixedString512Bytes message = text;
        ServerChatUtils.SendSystemMessageToClient(em, user, ref message);
    }
}
