using System;
using System.Collections;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using ProjectM.UI;
using UnityEngine;

namespace ClassV1.Input;

// This adapter is loaded only for a compatible camera. Ordinary CLASSv1 inputs
// and the Options tab have no assembly dependency on RetroCamera.
internal static class RetroCameraBridge
{
    internal const string Id = "io.zfolmt.RetroCamera";
    internal static string Status { get; private set; } = "Retro Camera Mod Not Installed";
    internal static bool Available { get; private set; }
    internal static ConfigEntry<string> Style = null!;
    internal static readonly string[] Styles = { "Off", "Original", "Dot", "Plus", "Open Cross", "Ring" };
    private static PropertyInfo show = null!, bindings = null!, keyLabel = null!;
    private static FieldInfo toggleKey = null!, actionKey = null!, nameKey = null!, descriptionKey = null!, cameraPrefab = null!, actionMode = null!;
    private static MethodInfo rebind = null!, save = null!, optionKey = null!;
    private static readonly Harmony patches = new("classv1.actioncamera.integration");

    internal static void Load(ConfigFile config)
    {
        Style = config.Bind("Action Camera", "CrosshairStyle", "Original",
            "Preferred action camera reticle. RetroCamera saves whether the action crosshair is enabled.");
        if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(Id, out var info)) return;
        try
        {
            var asm = info.Instance.GetType().Assembly;
            Type TypeOf(string name) => asm.GetType("RetroCamera." + name, true)!;
            MethodInfo Method(Type type, string name, params Type[] args) =>
                AccessTools.Method(type, name, args) ?? throw new MissingMethodException(type.FullName, name);
            FieldInfo Field(Type type, string name) => AccessTools.Field(type, name) ?? throw new MissingFieldException(type.FullName, name);
            PropertyInfo Property(Type type, string name) => AccessTools.Property(type, name) ?? throw new MissingMemberException(type.FullName, name);
            var settings = TypeOf("Settings");
            var keys = TypeOf("Configuration.KeybindsManager");
            var key = TypeOf("Configuration.Keybinding");
            var camera = TypeOf("Systems.RetroCamera");
            var menus = TypeOf("Patches.OptionsMenuPatches");
            show = Property(settings, "ActionModeCrosshair");
            toggleKey = Field(settings, "_enabledKeybind");
            actionKey = Field(settings, "_actionModeKeybind");
            bindings = Property(keys, "Keybinds");
            nameKey = Field(key, "NameKey");
            descriptionKey = Field(key, "DescriptionKey");
            keyLabel = Property(key, "PrimaryName");
            rebind = Method(keys, "Rebind", key, typeof(KeyCode));
            save = Method(TypeOf("Utilities.Persistence"), "SaveOptions");
            optionKey = Method(TypeOf("Configuration.LocalizationManager"), "GetLocalizationKey", typeof(string));
            cameraPrefab = Field(camera, "_crosshairPrefab");
            actionMode = Field(TypeOf("Utilities.CameraState"), "_isActionMode");
            HarmonyMethod Hook(string name) => new(typeof(RetroCameraBridge), name);
            patches.Patch(Method(menus, "StartPostfix", typeof(OptionsPanel_Interface)),
                prefix: Hook(nameof(BeforeOptions)), finalizer: Hook(nameof(AfterOptions)));
            patches.Patch(Method(menus, "StartPostfix", typeof(RebindingMenu)), prefix: Hook(nameof(OriginalBindings)));
            patches.Patch(Method(key, "KeyDown"), prefix: Hook(nameof(KeyDown)), postfix: Hook(nameof(KeyHandled)));
            patches.Patch(Method(camera, "BuildCrosshair"), postfix: Hook(nameof(CrosshairBuilt)));
            patches.Patch(Method(camera, "ActionMode", typeof(bool)), postfix: Hook(nameof(ModeChanged)));
            patches.Patch(Method(TypeOf("Utilities.CameraState"), "Reset"), postfix: Hook(nameof(ModeChanged)));
            var resume = Method(TypeOf("Patches.EscapeMenuViewPatch"), "OnResumeRoutine");
            var iterator = resume.GetCustomAttribute<System.Runtime.CompilerServices.IteratorStateMachineAttribute>()?.StateMachineType;
            if (iterator != null) patches.Patch(Method(iterator, "MoveNext"), postfix: Hook(nameof(AfterResume)));
            Available = true;
        }
        catch (Exception ex)
        {
            patches.UnpatchSelf();
            Status = "This version of RetroCamera is unsupported";
            ProbeInput.Events.LogWarning("Action Camera integration unavailable: " + ex.Message);
        }
    }

    private static void BeforeOptions(OptionsPanel_Interface __0, out bool __state) =>
        __state = ActionCameraTab.Redirect(__0);

    private static void AfterOptions(OptionsPanel_Interface __0, bool __state, Exception? __exception)
    {
        if (__state) ActionCameraTab.RestoreRows(__0, __exception == null);
    }

    private static bool OriginalBindings() => !ActionCameraTab.OwnsBindings;
    private static bool KeyDown(object __instance) => !CameraBindCapture.TakingInput && !ReferenceEquals(__instance, toggleKey.GetValue(null));
    // The packaged 1.5.4 action key and pause coroutine can also change mode directly.
    private static void KeyHandled(object __instance)
    {
        if (ReferenceEquals(__instance, actionKey.GetValue(null))) ActionReticle.Refresh();
    }
    private static void AfterResume(bool __result) { if (!__result) ActionReticle.Refresh(); }
    private static void CrosshairBuilt()
    {
        if (cameraPrefab.GetValue(null) is GameObject prefab && prefab.GetComponent<ActionReticle>() == null)
            prefab.AddComponent<ActionReticle>();
    }
    private static void ModeChanged() => ActionReticle.Refresh();
    internal static bool InAction => Available && (bool)actionMode.GetValue(null)!;
    internal static int SelectedStyle => !(bool)show.GetValue(null)! ? 0 : Math.Max(1, Array.IndexOf(Styles, Style.Value));
    internal static void SelectStyle(int index)
    {
        if ((uint)index >= Styles.Length) return;
        if (index > 0) Style.Value = Styles[index];
        show.SetValue(null, index != 0);
        save.Invoke(null, null);
        ActionReticle.Refresh();
    }
    internal static bool OptionMatches(SettingsEntryBase row, string name) =>
        row.HeaderText.LocalizationKey.Equals((Stunlock.Localization.LocalizationKey)optionKey.Invoke(null, new object[] {name})!);
    internal static IDictionary Bindings => (IDictionary)bindings.GetValue(null)!;
    internal static bool IsToggle(object binding) => ReferenceEquals(binding, toggleKey.GetValue(null));
    internal static Stunlock.Localization.LocalizationKey Title(object key) => (Stunlock.Localization.LocalizationKey)nameKey.GetValue(key)!;
    internal static Stunlock.Localization.LocalizationKey Description(object key) => (Stunlock.Localization.LocalizationKey)descriptionKey.GetValue(key)!;
    internal static string KeyLabel(object key) => (string)keyLabel.GetValue(key)!;
    internal static void Bind(object key, KeyCode value) => rebind.Invoke(null, new object[] { key, value });

    internal static void Unload()
    {
        patches.UnpatchSelf();
        ActionReticle.Release();
        Available = false;
    }
}