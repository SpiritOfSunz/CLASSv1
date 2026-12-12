using System;
using System.Collections.Generic;
using HarmonyLib;
using System.IO;
using System.Text.Json;
using ProjectM;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ClassV1.Input;

[HarmonyPatch]
internal static class AdvancedTooltipInput
{
    private static readonly List<ButtonControl> buttons = new();
    private static InputActionSystem? input;
    private static InputActionAsset? asset;
    private static InputAction? action;
    private static TooltipGesture gesture;
    private static bool rightAltBound;
#if CLASSV1_DEV
    private static string? reportedPaths;
#endif
    private static DateTime settingsStamp;
    private static string? diskOverrides;
    private static bool bindingsDirty = true;

    [HarmonyPostfix, HarmonyPatch(typeof(InputActionSystem), nameof(InputActionSystem.ReloadInputActions))]
    private static void Reloaded() => bindingsDirty = true;

    [HarmonyPostfix, HarmonyPatch(typeof(InputActionSystem), nameof(InputActionSystem.ApplyClientBindingsOverrides))]
    private static void Applied() => bindingsDirty = true;

    [HarmonyPostfix, HarmonyPatch(typeof(InputActionSystem), nameof(InputActionSystem.SaveSettings))]
    private static void Saved() => bindingsDirty = true;

    internal static bool Expanded => gesture.Expanded;
    internal static void Toggle()
    {
        gesture.Toggle();
        ProbeInput.Events.LogInfo($"Advanced Tooltip button: {(Expanded ? "expanded" : "standard")}.");
    }

    internal static void Sample()
    {
        if (CombatHotbar.CurrentWorld == null || !Application.isFocused || StrikeBindingMenu.Capturing) return;
        input ??= CombatHotbar.CurrentWorld.GetExistingSystemManaged<InputActionSystem>();
        double now = Time.realtimeSinceStartupAsDouble;
        var current = input?._LoadedInputActions;
        if (current != asset || bindingsDirty)
        {
            asset = current;
            buttons.Clear();
            rightAltBound = false;
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            action = asset?.FindAction("Core/AdvancedTooltip", false) ?? asset?.FindAction("AdvancedTooltip", false);
            if (action != null)
            {
                var bindings = action.bindings;
                for (int i = 0; i < bindings.Count; i++)
                {
                    var binding = bindings[i];
                    var path = binding.effectivePath;
                    if (binding.isComposite || binding.isPartOfComposite || string.IsNullOrEmpty(path)) continue;
                    paths.Add(path);
                }
            }
            var json = input?._InputSettings?.InputActionOverridesAsJson;
            if (string.IsNullOrWhiteSpace(json) || json == "{}") json = SavedOverrides();
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    using var settings = JsonDocument.Parse(json);
                    if (settings.RootElement.TryGetProperty("bindings", out var saved))
                        foreach (var row in saved.EnumerateArray())
                            if (row.TryGetProperty("action", out var name) &&
                                string.Equals(name.GetString(), "Core/AdvancedTooltip", StringComparison.OrdinalIgnoreCase) &&
                                row.TryGetProperty("path", out var savedPath) && savedPath.GetString() is { Length: > 0 } path && path != "null")
                                paths.Add(path);
                }
                catch (JsonException) { /* The live action still supplies its effective paths. */ }
            }
            foreach (var path in paths)
                if (InputSystem.FindControl(path)?.TryCast<ButtonControl>() is { } button) buttons.Add(button);
            rightAltBound = paths.Contains("<Keyboard>/rightAlt");
#if CLASSV1_DEV
            string description = string.Join(", ", paths);
            if (description != reportedPaths)
            {
                ProbeInput.Events.LogInfo($"Advanced Tooltip controls: {description}; matched {buttons.Count}.");
                reportedPaths = description;
            }
#endif
            bindingsDirty = false;
        }

        // Menu transitions can replace the gameplay input context. Sample the bound action and device.
        bool held = action?.IsPressed() == true;
        bool down = action?.WasPressedThisFrame() == true;
        foreach (var button in buttons) { held |= button.isPressed; down |= button.wasPressedThisFrame; }
        if (rightAltBound)
        {
            var key = Keyboard.current?.rightAltKey;
            held |= key?.isPressed == true;
            down |= key?.wasPressedThisFrame == true;
            held |= UnityEngine.Input.GetKey(KeyCode.RightAlt) || UnityEngine.Input.GetKey(KeyCode.AltGr);
            down |= UnityEngine.Input.GetKeyDown(KeyCode.RightAlt) || UnityEngine.Input.GetKeyDown(KeyCode.AltGr);
        }
#if CLASSV1_DEV
        bool previous = Expanded;
#endif
        gesture.Sample(held, down, now);
#if CLASSV1_DEV
        if (previous != Expanded) ProbeInput.Events.LogInfo($"Advanced Tooltip input: {(Expanded ? "expanded" : "standard")}.");
#endif
    }

    private static string? SavedOverrides()
    {
        var path = Path.Combine(Application.persistentDataPath, "Settings", "v4", "InputSettings.json");
        try
        {
            var stamp = File.GetLastWriteTimeUtc(path);
            if (stamp != settingsStamp && File.Exists(path))
            {
                using var file = JsonDocument.Parse(File.ReadAllText(path));
                diskOverrides = file.RootElement.TryGetProperty("InputActionOverridesAsJson", out var value) ? value.GetString() : null;
                settingsStamp = stamp;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return diskOverrides;
    }

    internal static void Clear()
    {
        input = null;
        asset = null;
        action = null;
        buttons.Clear();
        rightAltBound = false;
        bindingsDirty = true;
#if CLASSV1_DEV
        reportedPaths = null;
#endif
        gesture = default;
    }
}
