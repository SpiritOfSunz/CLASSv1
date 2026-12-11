using System;
using System.Reflection;

namespace ClassV1.Input;

internal static class CombatCamera
{
    // RetroCamera 1.5.4 exposes its state on internal types. With no compatible
    // camera, leave the normal right-button camera control available.
    private static readonly Type? State = Type.GetType("RetroCamera.Utilities.CameraState, RetroCamera");
    private static readonly FieldInfo? ActionMode = State?.GetField("_isActionMode");
    private static readonly FieldInfo? MouseLocked = State?.GetField("_isMouseLocked");
    private static readonly FieldInfo? BuildMode = State?.GetField("_inBuildMode");
    private static readonly FieldInfo? Mounted = State?.GetField("_isMounted");
    private static readonly FieldInfo? Shapeshifted = State?.GetField("_isShapeshifted");
    private static readonly PropertyInfo? MenuOpen = State?.GetProperty("IsMenuOpen");
    private static readonly PropertyInfo? Enabled = Type.GetType("RetroCamera.Settings, RetroCamera")?.GetProperty("Enabled");

    public static bool AllowsPrimary => ActionMode?.GetValue(null) is true && MouseLocked?.GetValue(null) is true &&
        BuildMode?.GetValue(null) is false && Mounted?.GetValue(null) is false && Shapeshifted?.GetValue(null) is false &&
        MenuOpen?.GetValue(null) is false && Enabled?.GetValue(null) is true;
}
