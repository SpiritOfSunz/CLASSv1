using System;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Hook;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime.Runtime;
using ProjectM;
using Unity.Entities;
using Unity.Transforms;

namespace StrafeFollow;

[BepInPlugin("classv1.strafefollow", "Strafe Follow", "0.1.1")]
[BepInProcess("VRising.exe")]
public sealed unsafe class CameraPlugin : BasePlugin
{
    // IL2CPP passes value-type instance methods an unboxed job pointer and a trailing MethodInfo pointer.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetPose(TopdownCameraSystem.CameraUpdateJob* job, TopdownCameraState* state, Translation* position, Rotation* rotation, IntPtr methodInfo);

    private static readonly SetPose Follow = SetCameraPose;
    private static SetPose original = null!;
    private static ConfigEntry<bool> enabled = null!;
    private INativeDetour? detour;

    public override void Load()
    {
        enabled = Config.Bind("Camera", "Enabled", true, "Keep the camera aligned with sideways movement during normal play.");
        var method = typeof(TopdownCameraSystem.CameraUpdateJob).GetMethod(
            nameof(TopdownCameraSystem.CameraUpdateJob.SetCameraPositionRotation),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new[] { typeof(TopdownCameraState).MakeByRefType(), typeof(Translation).MakeByRefType(), typeof(Rotation).MakeByRefType() }, null);
        if (method == null) throw new MissingMethodException("Cannot locate the game's camera pose routine.");
        var field = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(method);
        if (field?.GetValue(null) is not IntPtr info || info == IntPtr.Zero)
            throw new InvalidOperationException("The game's camera pose routine has no IL2CPP method information.");
        var address = UnityVersionHandler.Wrap((Il2CppMethodInfo*)info).MethodPointer;
        if (address == IntPtr.Zero) throw new InvalidOperationException("The game's camera pose routine has no entry point.");
        detour = INativeDetour.CreateAndApply(address, Follow, out original);
#if CLASSV1_DEV
        Log.LogInfo("Strafe follow attached to the client camera.");
#endif
    }

    private static void SetCameraPose(TopdownCameraSystem.CameraUpdateJob* job, TopdownCameraState* state, Translation* position, Rotation* rotation, IntPtr methodInfo)
    {
        if (enabled.Value && state->LastTargetEntity != Entity.Null && !job->InBuildMode && !state->InBuildMode &&
            !state->InstantJump && state->FocusMode == TopdownCameraFocusMode.None)
        {
            // The game has smoothed its pivot. Remove only the camera-right component of that lag.
            // The native pose calculation still applies shoulder framing, pan, pitch and zoom.
            var (sin, cos) = MathF.SinCos(state->Yaw);
            ref var current = ref state->Current.LookAtRootPos;
            ref var target = ref state->Target.LookAtRootPos;
            float sideways = (target.x - current.x) * cos - (target.z - current.z) * sin;
            current.x += sideways * cos;
            current.z -= sideways * sin;
        }
        original(job, state, position, rotation, methodInfo);
    }

    public override bool Unload()
    {
        detour?.Dispose();
        detour = null;
        return true;
    }
}
