using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using ProjectM.UI;
using UnityEngine;
using Unity.Entities;

namespace ClassV1.Input;

[BepInPlugin("classv1.probeinput", "CLASSv1 extra weapon key", "0.17.12")]
[BepInProcess("VRising.exe")]
[BepInDependency(RetroCameraBridge.Id, BepInDependency.DependencyFlags.SoftDependency)]
[HarmonyPatch]
public sealed class ProbeInput : BasePlugin
{
    internal const int IronReaper = -2081286944;
    private static ClassBindingSettings bindings = null!;
    private static Unity.Collections.FixedString32Bytes testAddress;
    private static ushort testPort;
    private static bool allowPrivateGame;
    internal static bool AllowPrivateGame => allowPrivateGame;
    internal static HostStartupTicker StartHostTicker() => hudTicker!.gameObject.AddComponent<HostStartupTicker>();
    private static GameBootstrap? privateHost;
    private static World? announcedHost;
    private static string? activeProfile;
    internal static string? ActiveProfile
    {
        get => activeProfile;
        set { if (value != activeProfile) { activeProfile = value; CooldownHud.RefreshKeyLabel(); } }
    }

    internal static KeyCode Key(ClassSlot slot) => Key(slot, activeProfile);
    internal static KeyCode Key(ClassSlot slot, string? profile) => bindings.Key(slot, profile);

    internal static ClassLoadout? Loadout(World world, Equipment equipment) =>
        ClassModeHud.Selected(world, equipment)?.Kit;

    internal static void SetKey(string? profile, ClassSlot slot, KeyCode key)
    {
        bindings.SetKey(profile, slot, key);
        CooldownHud.RefreshKeyLabel();
    }

    internal static void CopyBase(string? onlyClass)
    {
        bindings.CopyBase(onlyClass);
        CooldownHud.RefreshKeyLabel();
    }

    internal static PlaytestLog Events = null!;
    private readonly Harmony patches = new("classv1.probeinput");
    private static HudTicker? hudTicker;

    public override void Load()
    {
#if CLASSV1_DEV
        Events = Log;
#endif
        bindings = new ClassBindingSettings(Config);
        string host = Config.Bind("Connection", "TestServerIPv4", "127.0.0.1",
            "Fallback IPv4 address for older CLASSv1 servers without automatic discovery. Restart after editing.").Value;
        testPort = Config.Bind<ushort>("Connection", "TestServerPort", 19876, "CLASSv1 test server game port.").Value;
        allowPrivateGame = Config.Bind("Connection", "EnablePrivateGame", false,
            "Activate CLASSv1 when this client starts its own Private Game with the CLASSv1 server plugin installed.").Value;
        if (System.Net.IPAddress.TryParse(host, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            testAddress = ip.ToString();
#if CLASSV1_DEV
        else Log.LogWarning("Invalid TestServerIPv4. The legacy address fallback is disabled.");
        CombatInputAudit.Enabled = Config.Bind("Diagnostics", "TraceCombatInput", false,
            "Record individual input edges when diagnosing a binding issue.").Value;
#endif
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<PlayerPlateView>();
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<HostStartupTicker>();
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<ActionReticle>();
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<CameraBindCapture>();
        RetroCameraBridge.Load(Config);
        patches.PatchAll(typeof(ProbeInput).Assembly);
        hudTicker = AddComponent<HudTicker>();
#if CLASSV1_DEV
        foreach (var slot in ClassSlots.MenuOrder) Log.LogInfo($"{slot.Label()} binding is {Key(slot, null)}.");
#endif
    }

    public override bool Unload()
    {
        RetroCameraBridge.Unload();
        PrivateHostStartup.Clear();
        StrikeBindingMenu.Clear();
        activeProfile = null;
        privateHost = null;
        announcedHost = null;
        ClassNameplates.Clear();
        SlasherWeaponVisuals.Clear();
        if (hudTicker != null) Object.Destroy(hudTicker);
        patches.UnpatchSelf();
        CooldownHud.Clear();
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameBootstrap), nameof(GameBootstrap.Start))]
    private static void OnGameStarted(GameBootstrap __instance)
    {
        privateHost = allowPrivateGame && __instance.ShouldHaveDedicatedServerRunning ? __instance : null;
        if (privateHost != null) Events.LogInfo("CLASSv1 Private Game recognized through the local host launch.");
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameBootstrap), nameof(GameBootstrap.OnDestroy))]
    private static void OnGameClosed(GameBootstrap __instance)
    {
        if (privateHost == __instance) privateHost = null;
    }

    internal static void RecognizeHost(World world)
    {
        if (announcedHost?.Pointer == world.Pointer) return;
        announcedHost = world;
        Events.LogInfo("CLASSv1 host recognized from the server's welcome message.");
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ClientBootstrapSystem), nameof(ClientBootstrapSystem.OnClientDisconnected))]
    private static void OnClientDisconnected(ClientBootstrapSystem __instance) => ForgetHost(__instance.World);

    [HarmonyPrefix, HarmonyPatch(typeof(ClientBootstrapSystem), nameof(ClientBootstrapSystem.OnDestroy))]
    private static void OnClientWorldDestroyed(ClientBootstrapSystem __instance) => ForgetHost(__instance.World);

    private static void ForgetHost(World world)
    {
        if (announcedHost?.Pointer == world.Pointer) announcedHost = null;
    }

    internal static bool IsTestWorld(World world)
    {
        var bootstrap = world.GetExistingSystemManaged<ClientBootstrapSystem>();
        if (bootstrap == null) return false;
        if (privateHost != null || announcedHost?.Pointer == world.Pointer) return true;
        var address = bootstrap.LastConnectionData.ConnectAddress;
        return testAddress.Length != 0 && address.Port == testPort && address.Address.Equals(testAddress);
    }
}

[HarmonyPatch(typeof(GameplayInputSystem), nameof(GameplayInputSystem.HandleInput))]
internal static class WeaponInput
{
    private static int lastFrame = -1;

    [HarmonyPostfix]
    private static void Postfix(GameplayInputSystem __instance)
    {
        if (lastFrame == Time.frameCount) return;
        lastFrame = Time.frameCount;
        ClassSlot? pressed = null;
        foreach (var slot in ClassSlots.MenuOrder)
        {
            if (slot == ClassSlot.Secondary) continue;
            var bound = ProbeInput.Key(slot);
            if (bound == KeyCode.None || !UnityEngine.Input.GetKeyDown(bound)) continue;
            pressed = slot;
            break;
        }
        if (!pressed.HasValue) return;
#if CLASSV1_DEV
        var key = ProbeInput.Key(pressed.Value);
#endif
        if (!Application.isFocused || __instance._InputActionSystem._InputDisabled || StrikeBindingMenu.IsOpen)
        {
            ProbeInput.Events.LogInfo("Extra key ignored: gameplay input has no focus.");
            return;
        }
        var world = __instance.World;
        var chat = world.GetExistingSystemManaged<ClientChatSystem>();
        string? blockedBy = ChatInputGate.BlockReason(chat) ??
            (ActionWheelSystem.IsWheelActive ? "action wheel" : OpenViewName<HUDMenu>() ?? OpenViewName<EscapeMenuView>());
        if (blockedBy != null)
        {
#if CLASSV1_DEV
            ProbeInput.Events.LogInfo($"Extra key {key} ignored by {blockedBy} utc={System.DateTime.UtcNow:O}.");
#endif
            return;
        }

        if (!ProbeInput.IsTestWorld(world))
        {
            ProbeInput.Events.LogInfo("Extra key ignored: current connection is outside the CLASSv1 test world.");
            return;
        }
        var em = __instance.EntityManager;
        if (pressed == ClassSlot.ToggleClass)
        {
            ClassModeHud.Request(world, em);
            return;
        }
        if (!ClassModeHud.InCombat(world)) return;
        if (!ConsoleShared.TryGetLocalCharacterInCurrentWorld(out var who, world) || !em.Exists(who) ||
            !em.HasComponent<Equipment>(who) || ClassModeHud.Selected(world, em.GetComponentData<Equipment>(who)) is not { } definition) return;
        if (!ClassModeHud.Unlocks(world, em.GetComponentData<Equipment>(who)).Allows(pressed.Value)) return;
        if (pressed == ClassSlot.JavelinRecall)
        {
            if (definition.JavelinSkillNumber.HasValue)
                ChatHelper.SendChatMessageOfType(em, ".classjavelinrecall", ChatMessageType.Local, default);
            return;
        }
        var skill = definition.Kit[pressed.Value];
        var command = ".classskill " + (int)skill;
        ChatHelper.SendChatMessageOfType(em, command, ChatMessageType.Local, default);
#if CLASSV1_DEV
        ProbeInput.Events.LogInfo($"Sent {skill.Name()} on {pressed.Value.Label()} utc={System.DateTime.UtcNow:O} bind={key} chatPanelOpen={chat?.IsChatOpen}.");
#endif
    }

    internal static string? OpenViewName<T>() where T : Behaviour
    {
        foreach (var view in UnityEngine.Object.FindObjectsOfType<T>())
            if (view.isActiveAndEnabled) return view.gameObject.name;
        return null;
    }
}
