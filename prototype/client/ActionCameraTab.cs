using System;
using System.Collections;
using HarmonyLib;
using ProjectM.UI;
using StunShared.UI;
using Stunlock.Localization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ClassV1.Input;

[HarmonyPatch]
internal static class ActionCameraTab
{
    private static OptionsMenu? menu;
    private static SimpleStunButton? tab;
    private static ScrollRect? cameraScroll, generalScroll;
    private static SettingsEntrySelectionGroup? cameraGroup, generalGroup;
    private static RectTransform? generalContent;
    private static bool open, entering;
    private static int tabDirection;
    internal static bool OwnsBindings { get; private set; }
    internal static bool Owns(OptionsMenu view) => menu == view && open;

    [HarmonyPostfix, HarmonyPatch(typeof(OptionsMenu), nameof(OptionsMenu.Awake))]
    private static void Install(OptionsMenu __instance)
    {
        var m = __instance;
        menu = m;
        open = entering = false;
        var panel = m.GeneralPanel;
        generalScroll = panel.ScrollRect;
        generalContent = panel.ContentNode;
        generalGroup = panel.EntriesSelectionGroup;
        cameraScroll = Object.Instantiate(generalScroll, generalScroll.transform.parent, false);
        cameraScroll.name = "Action Camera ScrollView";
        cameraScroll.gameObject.SetActive(false);
        var content = cameraScroll.content;
        for (int i = content.childCount - 1; i >= 0; --i)
            Object.DestroyImmediate(content.GetChild(i).gameObject);
        cameraGroup = content.GetComponent<SettingsEntrySelectionGroup>();
        cameraGroup.Entries.Clear();
        var group = cameraGroup;
        var scroll = cameraScroll;
        group.OnEntrySelected += (Il2CppSystem.Action<int>)(index => m.OnSettingsEntrySelected(group, scroll, index));
        tab = Object.Instantiate(m.SoundTabButton, m.SoundTabButton.transform.parent, false);
        tab.name = "Action Camera Tab";
        tab.transform.SetSiblingIndex(m.SoundTabButton.transform.GetSiblingIndex() + 1);
        tab.m_OnClick = new SimpleStunButton.ButtonClickedEvent();
        tab.onClick.AddListener((UnityEngine.Events.UnityAction)Show);
        foreach (var text in tab.GetComponentsInChildren<LocalizedText>(true)) text.ForceSet("Action Camera");
        if (!RetroCameraBridge.Available)
            Header(panel, "9494be10-9c89-4420-bff9-943cb3bb7950", RetroCameraBridge.Status);
    }

    private static void Header(OptionsPanel_Interface panel, string id, string label)
    {
        var row = UIHelper.InstantiatePrefabUnderAnchor(panel.HeaderPrefab, cameraScroll!.content);
        row.Initialize(StrikeBindingMenu.TextKey(id, label));
    }

    internal static bool Redirect(OptionsPanel_Interface panel)
    {
        if (menu == null || menu.GeneralPanel != panel || cameraGroup == null || tab == null) return false;
        UseCameraRows(panel, true);
        AddBindings(panel);
        return true;
    }

    // Reuse RetroCamera's own controls and their save callbacks. Only their destination differs.
    internal static void RestoreRows(OptionsPanel_Interface panel, bool success)
    {
        UseCameraRows(panel, false);
        if (!success) return;
        var content = cameraScroll!.content;
        // RetroCamera registers its strings while it builds the settings below these buttons.
        foreach (var button in content.GetComponentsInChildren<SettingsEntry_Button>(true))
            button.HeaderText.ForceSet(Localization.Get(button.HeaderText.LocalizationKey));
        var controls = content.GetComponentsInChildren<SettingsEntry_Checkbox>(true);
        foreach (var checkbox in controls)
        {
            if (RetroCameraBridge.OptionMatches(checkbox, "Enabled"))
            {
                checkbox.HeaderText.ForceSet("Enable Camera Mod");
                int index = checkbox.transform.GetSiblingIndex();
                if (index > 0 && content.GetChild(index - 1).GetComponent<SettingsEntry_Label>() is { } header)
                    header.Initialize(StrikeBindingMenu.TextKey("42d3ccf1-5bc6-4406-86bd-f45b1b508e08", "Camera Settings"));
            }
            if (RetroCameraBridge.OptionMatches(checkbox, "Action Mode Crosshair"))
                ReplaceCrosshairRow(panel, checkbox);
        }
        OwnsBindings = true;
    }

    private static void AddBindings(OptionsPanel_Interface panel)
    {
        Header(panel, "8b7daf2e-f15e-473d-a67a-a6c5f33a231a", "Camera Keybinds");
        var content = cameraScroll!.content;
        foreach (DictionaryEntry pair in RetroCameraBridge.Bindings)
        {
            var key = pair.Value!;
            if (RetroCameraBridge.IsToggle(key)) continue;
            var row = UIHelper.InstantiatePrefabUnderAnchor(menu!.ControlsPanel.ButtonPrefab, content);
            row.Initialize(RetroCameraBridge.Title(key), new(RetroCameraBridge.Description(key)), default, new(RetroCameraBridge.Title(key)),
                (Il2CppSystem.Action)(() => CameraBindCapture.Begin(menu, row, key)));
            row.ButtonText.ForceSet(RetroCameraBridge.KeyLabel(key));
            SettingsEntryBase entry = row;
            cameraGroup!.AddEntry(ref entry);
        }
    }

    private static void ReplaceCrosshairRow(OptionsPanel_Interface panel, SettingsEntry_Checkbox old)
    {
        var dropdown = UIHelper.InstantiatePrefabUnderAnchor(panel.DropdownPrefab, cameraScroll!.content);
        var values = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var value in RetroCameraBridge.Styles) values.Add(value);
        dropdown.Initialize(old.HeaderText.LocalizationKey, old.Description, new Il2CppReferenceArray<LocalizedKeyValue>(0),
            values, old._DefaultValue ? 1 : 0, RetroCameraBridge.SelectedStyle,
            (Il2CppSystem.Action<int>)RetroCameraBridge.SelectStyle);
        dropdown.transform.SetSiblingIndex(old.transform.GetSiblingIndex());
        var entries = cameraGroup!.Entries;
        int index = entries.IndexOf(old);
        SettingsEntryBase entry = dropdown;
        if (index >= 0)
        {
            entries.RemoveAt(index);
            cameraGroup.AddEntry(ref entry, index, true);
        }
        else cameraGroup.AddEntry(ref entry);
        Object.DestroyImmediate(old.gameObject);
    }

    private static void UseCameraRows(OptionsPanel_Interface panel, bool camera)
    {
        panel.ContentNode = camera ? cameraScroll!.content : generalContent;
        panel.EntriesSelectionGroup = camera ? cameraGroup : generalGroup;
        panel.ScrollRect = camera ? cameraScroll : generalScroll;
    }

    private static void Show()
    {
        if (menu == null || open) return;
        entering = true;
        try { menu.OnButtonClick_GeneralTab(); }
        finally { entering = false; }
        Activate();
    }

    private static void Activate()
    {
        if (menu == null) return;
        open = true;
        UseCameraRows(menu.GeneralPanel, true);
        generalScroll!.gameObject.SetActive(false);
        cameraScroll!.gameObject.SetActive(true);
        cameraScroll.verticalNormalizedPosition = 1;
        menu.UpdateDetails();
        Highlight(menu);
    }

    private static void Leave()
    {
        if (!open || menu == null) return;
        CameraBindCapture.Cancel();
        open = false;
        UseCameraRows(menu.GeneralPanel, false);
        cameraScroll!.gameObject.SetActive(false);
        generalScroll!.gameObject.SetActive(true);
        if (tab != null) tab.ForceHighlight = false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(OptionsMenu), nameof(OptionsMenu.SwitchView))]
    private static void OnStockTab(OptionsMenu __instance, ref OptionsMenu.ViewState __0, bool __1, out bool __state)
    {
        __state = false;
        if (__instance != menu || entering) return;
        if (!__1 && tabDirection != 0)
        {
            // The stock controller cycle has four states. Insert the fifth page at its wrap point.
            __state = !open && ((tabDirection > 0 && __instance._CurrentViewState == OptionsMenu.ViewState.Sound &&
                __0 == OptionsMenu.ViewState.General) || (tabDirection < 0 && __instance._CurrentViewState == OptionsMenu.ViewState.General &&
                __0 == OptionsMenu.ViewState.Sound));
            if (__state || (open && tabDirection > 0)) __0 = OptionsMenu.ViewState.General;
        }
        Leave();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(OptionsMenu), nameof(OptionsMenu.SwitchView))]
    private static void AfterSwitch(bool __state)
    {
        if (__state) Activate();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(OptionsMenu), nameof(OptionsMenu.OnButtonClick_GeneralTab))]
    private static void GeneralClicked(OptionsMenu __instance)
    {
        if (menu == __instance && !entering && tabDirection == 0) Leave();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(OptionsMenu), nameof(OptionsMenu.RefreshAppearance))]
    private static void Highlight(OptionsMenu __instance)
    {
        if (menu != __instance || tab == null) return;
        tab.ForceHighlight = open;
        if (open) __instance.GeneralTabButton.ForceHighlight = false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(OptionsMenu), nameof(OptionsMenu.HandleInput))]
    private static bool PermitInput(ProjectM.InputState __0)
    {
        if (CameraBindCapture.TakingInput) return false;
        tabDirection = __0.IsInputDown(ProjectM.ButtonInputAction.Menu_TabLeft) ? -1 :
            __0.IsInputDown(ProjectM.ButtonInputAction.Menu_TabRight) ? 1 : 0;
        return true;
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(OptionsMenu), nameof(OptionsMenu.HandleInput))]
    private static void EndInput() => tabDirection = 0;

    [HarmonyPrefix, HarmonyPatch(typeof(OptionsMenu), nameof(OptionsMenu.OnDestroy))]
    private static void OnClosed(OptionsMenu __instance)
    {
        if (__instance != menu) return;
        Leave();
        menu = null;
        tab = null;
        cameraScroll = generalScroll = null;
        cameraGroup = generalGroup = null;
        generalContent = null;
    }
}

public sealed class CameraBindCapture : MonoBehaviour
{
    private static CameraBindCapture? active;
    private static int finished = -1;
    private static readonly KeyCode[] keys = (KeyCode[])Enum.GetValues(typeof(KeyCode));
    private SettingsEntry_Button? row;
    private object? binding;
    private int frame;

    public CameraBindCapture(IntPtr p) : base(p) { }
    internal static bool TakingInput => active != null || Time.frameCount == finished;
    internal static void Begin(OptionsMenu menu, SettingsEntry_Button entry, object key)
    {
        if (active != null) return;
        var shield = CooldownHud.Child("Camera binding capture", menu.GetComponent<RectTransform>(),
            Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        shield.gameObject.AddComponent<Image>().color = Color.clear;
        active = shield.gameObject.AddComponent<CameraBindCapture>();
        active.row = entry;
        active.binding = key;
        active.frame = Time.frameCount;
        entry.ButtonText.ForceSet("Press a key…");
    }

    public void Update()
    {
        if (Time.frameCount <= frame || !UnityEngine.Input.anyKeyDown) return;
        foreach (var key in keys)
        {
            if (key == KeyCode.None || !UnityEngine.Input.GetKeyDown(key)) continue;
            Accept(key);
            return;
        }
    }

    internal void Accept(KeyCode key)
    {
        if (active != this) return;
        if (key != KeyCode.Escape) RetroCameraBridge.Bind(binding!, key == KeyCode.Backspace ? KeyCode.None : key);
        Cancel();
    }

    internal static void Cancel()
    {
        if (active == null) return;
        if (active.row != null) active.row.ButtonText.ForceSet(RetroCameraBridge.KeyLabel(active.binding!));
        finished = Time.frameCount;
        Destroy(active.gameObject);
        active = null;
    }
}
