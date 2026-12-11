using System;
using System.Threading;
using HarmonyLib;
using ProjectM;

namespace ClassV1.Probe;

[HarmonyPatch]
internal static class PrivateHostReady
{
    private static EventWaitHandle? ready;

    [HarmonyPostfix, HarmonyPatch(typeof(ServerBootstrapSystem), nameof(ServerBootstrapSystem.ServerLoadingCompleted))]
    private static void WorldReady(ServerBootstrapSystem __instance)
    {
        if (__instance.GameBootstrap?._ParentProcess == null || ready != null) return;
        try
        {
            ready = HostReadySignal.Open((uint)Environment.ProcessId);
            ready.Set();
            ClassProbe.Events.LogInfo("Private world ready for the hosting client.");
        }
        catch (Exception e) { ClassProbe.Events.LogWarning("Private host readiness signal unavailable: " + e.Message); }
    }

    internal static void Close()
    {
        ready?.Dispose();
        ready = null;
    }
}
