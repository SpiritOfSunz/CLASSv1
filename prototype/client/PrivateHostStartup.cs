using System;
using System.IO;
using System.Threading;
using BepInEx;
using HarmonyLib;
using ProjectM;
using ProjectM.UI;
using ProjectM.Shared;
using Stunlock.Network;
using TMPro;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object = UnityEngine.Object;

namespace ClassV1.Input;

[HarmonyPatch]
internal static class PrivateHostStartup
{
    internal const string Message = "Preparing your modded server for the first time.\nYour world will open automatically when it’s ready. Future launches are normally faster.";
    private static GameBootstrap? host;
    private static EventWaitHandle? ready;
    private static HostStartupTicker? ticker;
    private static Action? connect;
    private static ConnectingView? screen;
    private static Canvas? noticeCanvas;
    private static double deadline;
    private static double nextCheck;
    private static StunProcess_PInvoke? child;

    [HarmonyPostfix, HarmonyPatch(typeof(StunProcess_PInvoke), nameof(StunProcess_PInvoke.Start))]
    private static void OnServerStarted(StunProcess_PInvoke __instance, string __0)
    {
        if (!ProbeInput.AllowPrivateGame || ready != null || __instance.ProcessId == 0 ||
            !string.Equals(Path.GetFileName(__0), "VRisingServer.exe", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            string cache = Path.Combine(Path.GetDirectoryName(Paths.BepInExRootPath)!, "BepInEx_Server", "interop");
            string stamp = Path.Combine(cache, "assembly-hash.txt");
            string gameAssembly = Path.Combine(Paths.GameRootPath, "VRising_Server", "GameAssembly.dll");
            // ServerLaunchFix seeds a new server directory with the client's interop files.
            // Its copied hash is valid for the client while the server is still rebuilding.
            string clientStamp = Path.Combine(Paths.BepInExRootPath, "interop", "assembly-hash.txt");
            if (File.Exists(Path.Combine(cache, "ProjectM.dll")) && File.Exists(stamp) && File.Exists(clientStamp) &&
                File.GetLastWriteTimeUtc(stamp) >= File.GetLastWriteTimeUtc(gameAssembly) &&
                !string.Equals(File.ReadAllText(stamp).Trim(), File.ReadAllText(clientStamp).Trim(), StringComparison.Ordinal)) return;

            child = __instance;
            ready = HostReadySignal.Open(child.ProcessId);
            deadline = Time.realtimeSinceStartupAsDouble + 600;
            nextCheck = 0;
            ticker = ProbeInput.StartHostTicker();
            ProbeInput.Events.LogInfo($"First private launch: waiting for local server {child.ProcessId}.");
            ShowNotice();
        }
        catch (Exception e)
        {
            Clear();
            ProbeInput.Events.LogWarning("Continuing with normal private startup: " + e.Message);
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ClientBootstrapSystem), nameof(ClientBootstrapSystem.Connect))]
    private static bool BeforeConnect(ClientBootstrapSystem __instance, ConnectAddress __0, ConnectAddress __1,
        PlatformIdCollection __2, Il2CppStructArray<byte> __3, string __4)
    {
        if (ready == null) return true;
        host = __instance.GameBootstrap;
        connect = () =>
        {
            if (__instance.World != null && __instance.World.IsCreated)
                __instance.Connect(__0, __1, __2, __3, __4);
        };
        ProbeInput.Events.LogInfo("Holding the first local connection until the world is ready.");
        return false;
    }

    internal static void Check()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (ready == null || now < nextCheck) return;
        nextCheck = now + 0.25;
        bool signaled = ready.WaitOne(0);
        if (!signaled && now < deadline && child != null && !child.HasProcessExited()) return;

        var resume = connect;
        Clear();
        if (signaled) ProbeInput.Events.LogInfo("Private world ready. Resuming the native connection.");
        else ProbeInput.Events.LogWarning("Local host exited or setup wait expired. Returning control to the game.");
        resume?.Invoke();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ConnectingView), nameof(ConnectingView.Start))]
    private static void ScreenOpened(ConnectingView __instance)
    {
        screen = __instance;
        ShowNotice();
    }

    private static void ShowNotice()
    {
        if (ready == null || noticeCanvas != null || screen == null || screen.LoadingText == null) return;
        var source = screen.LoadingText;
        // The native connecting canvas can stay faded while its first network request is held.
        var overlay = new GameObject("CLASSv1 private setup overlay");
        var root = overlay.AddComponent<RectTransform>();
        noticeCanvas = overlay.AddComponent<Canvas>();
        noticeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        noticeCanvas.sortingOrder = short.MaxValue;
        var scaler = overlay.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        var rect = CooldownHud.Child("CLASSv1 first private launch", root,
            new Vector2(0.06f, 0.24f), new Vector2(0.94f, 0.36f), Vector2.zero, Vector2.zero);
        var notice = rect.gameObject.AddComponent<TextMeshProUGUI>();
        notice.font = source.font;
        notice.color = Color.white;
        notice.alignment = TextAlignmentOptions.Center;
        notice.enableAutoSizing = true;
        notice.fontSizeMin = 14;
        notice.fontSizeMax = 24;
        notice.raycastTarget = false;
        notice.text = Message;
        ProbeInput.Events.LogInfo("First-launch explanation displayed on the connecting screen.");
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ConnectingView), nameof(ConnectingView.BackButton_OnClick))]
    private static void Cancel() => Clear();

    [HarmonyPrefix, HarmonyPatch(typeof(ConnectingView), nameof(ConnectingView.OnDestroy))]
    private static void ScreenClosed(ConnectingView __instance)
    {
        if (screen == __instance) screen = null;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameBootstrap), nameof(GameBootstrap.OnDestroy))]
    private static void WorldClosed(GameBootstrap __instance)
    {
        if (host == __instance || (child != null && __instance._DedicatedServerProcess?.ProcessId == child.ProcessId)) Clear();
    }

    internal static void Clear()
    {
        connect = null;
        child = null;
        host = null;
        ready?.Dispose();
        ready = null;
        if (ticker != null) Object.Destroy(ticker);
        ticker = null;
        if (noticeCanvas != null) Object.Destroy(noticeCanvas.gameObject);
        noticeCanvas = null;
    }
}

public sealed class HostStartupTicker : MonoBehaviour
{
    public HostStartupTicker(IntPtr pointer) : base(pointer) { }
    public void Update() => PrivateHostStartup.Check();
}
