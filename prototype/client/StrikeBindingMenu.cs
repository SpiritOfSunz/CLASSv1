using System;
using System.Collections.Generic;
using HarmonyLib;
using ProjectM;
using ProjectM.UI;
using Stunlock.Core;
using Stunlock.Localization;
using StunShared.UI;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ClassV1.Input;

[HarmonyPatch]
internal static class StrikeBindingMenu
{
    internal const string SectionName = "Additional Abilities";
    private static readonly KeyCode[] Keys = Enum.GetValues<KeyCode>();
    private static RebindingMenu? menu;
    private static readonly Dictionary<ClassSlot, SettingsEntry_Binding> Rows = new();
    private static Transform? classHeader, powersHeader;
    private static TextMeshProUGUI? layerCaption;
    private static SettingsEntry_Dropdown? profilePicker;
    private static SettingsEntry_Button? copyBase, resetProfile;
    private static string? editing;
    private static WeaponClass? editingClass;
    private static SettingsEntry_Binding? mainQ, mainE;
    private static LocalizationKey universalQ, universalE;
    private static int pendingLayout;
    private static double nextLayoutCheck;
    private static SettingsEntry_Binding? capturing;
    private static ClassSlot? SkillFor(SettingsEntry_Binding? entry)
    {
        if (entry != null)
            foreach (var pair in Rows)
                if (pair.Value == entry) return pair.Key;
        return null;
    }
    private static GameObject? clickShield;
    private static int captureStarted = -1;
    private static int consumedFrame = -1;

    internal static bool IsOpen => (menu != null && menu.isActiveAndEnabled) || consumedFrame == Time.frameCount;
    internal static bool Capturing => captureStarted >= 0 || consumedFrame == Time.frameCount;

    [HarmonyPostfix, HarmonyPatch(typeof(RebindingMenu), nameof(RebindingMenu.Start))]
    private static void FinishBuild(RebindingMenu __instance)
    {
        if (__instance._BindingTypeToDisplay != ControllerType.KeyboardAndMouse || (__instance == menu && Rows.Count > 0)) return;
        Clear();
        menu = __instance;
        classHeader = AddHeader(menu, "5b36c245-aa31-4810-9255-a787ee7df501", SectionName);
        AddClassRows(menu);
        AddProfileControls(menu);
        powersHeader = AddHeader(menu, "42d030e2-d0d9-4435-8f39-a5b7a3221b14", "Powers & Emotes");
        pendingLayout = 12;
    }

    private static Transform AddHeader(RebindingMenu view, string id, string label)
    {
        view.AddHeader(TextKey(id, label));
        return view.ContentNode.GetChild(view.ContentNode.childCount - 1);
    }

    // Work on the displayed objects after Start and the other menu plugins finish.
    // Moving siblings keeps the original buttons, bindings and click callbacks.
    private static void PlaceSections()
    {
        if (menu == null || !menu.isActiveAndEnabled || Time.realtimeSinceStartupAsDouble < nextLayoutCheck) return;
        nextLayoutCheck = Time.realtimeSinceStartupAsDouble + .25;
        pendingLayout--;
        var content = menu.ContentNode;
        var powerRows = new List<Transform>();
        Transform? lastCombat = null;
        bool actionWheel = false, powerModifier = false;
        foreach (var entry in content.GetComponentsInChildren<SettingsEntry_Binding>(true))
        {
            var row = RootRow(content, entry.transform);
            if (row == null) continue;
            var action = entry._ButtonInputAction;
            if (action == ButtonInputAction.WeaponSkill1 && mainQ == null)
            {
                mainQ = entry;
                universalQ = entry.HeaderText.LocalizationKey;
            }
            if (action == ButtonInputAction.WeaponSkill2 && mainE == null)
            {
                mainE = entry;
                universalE = entry.HeaderText.LocalizationKey;
            }
            if (IsCombat(action))
            {
                if (lastCombat == null || row.GetSiblingIndex() > lastCombat.GetSiblingIndex()) lastCombat = row;
            }
            else if (IsPowerOrEmote(action))
            {
                powerRows.Add(row);
                actionWheel |= action == ButtonInputAction.ToggleActionWheel;
                powerModifier |= action == ButtonInputAction.Shapeshift_Modifier;
            }
        }
        if (lastCombat == null || !actionWheel || !powerModifier || classHeader == null || powersHeader == null)
        {
            if (pendingLayout == 0) ProbeInput.Events.LogWarning($"Bindings layout missing an anchor: combat={lastCombat != null}, actionWheel={actionWheel}, powerModifier={powerModifier}, powers={powerRows.Count}.");
            return;
        }
        if (profilePicker == null) AddProfileControls(menu);
        RefreshMainLabels();
        var recall = RootRow(content, Rows[ClassSlot.JavelinRecall].transform);
        if (recall == null) return;
        if (editingClass?.JavelinSkillNumber == 1)
        {
            if (mainQ == null || RootRow(content, mainQ.transform) is not { } qRow) return;
            BindingRowOrder.PlaceAfter(qRow, new[] { recall }, static t => t.GetSiblingIndex(), static (t, n) => t.SetSiblingIndex(n));
        }
        var block = new List<Transform> { classHeader };
        if (layerCaption != null) block.Add(layerCaption.transform);
        if (profilePicker != null) block.Add(profilePicker.transform);
        if (copyBase != null) block.Add(copyBase.transform);
        if (resetProfile != null) block.Add(resetProfile.transform);
        foreach (var slot in ClassSlots.MenuOrder)
        {
            if (slot == ClassSlot.JavelinRecall && editingClass != null) continue;
            var row = RootRow(content, Rows[slot].transform);
            if (row == null) return;
            block.Add(row);
            if ((slot == ClassSlot.WeaponSkill3 && editingClass?.JavelinSkillNumber == 3) ||
                (slot == ClassSlot.WeaponSkill5 && editingClass?.JavelinSkillNumber == 5)) block.Add(recall);
        }
        block.Add(powersHeader);
        powerRows.Sort((left, right) => left.GetSiblingIndex().CompareTo(right.GetSiblingIndex()));
        block.AddRange(powerRows);
        bool placed = BindingRowOrder.PlaceAfter(lastCombat, block,
            static row => row.GetSiblingIndex(), static (row, index) => row.SetSiblingIndex(index));
        if (placed)
        {
            LayoutRebuilder.MarkLayoutForRebuild(content);
            if (profilePicker != null) pendingLayout = 0;
            ProbeInput.Events.LogInfo($"Verified bindings row order in the live menu: combat ends at {lastCombat.GetSiblingIndex()}, {SectionName} at {classHeader.GetSiblingIndex()}, Powers & Emotes at {powersHeader.GetSiblingIndex()}, followed by {powerRows.Count} native bindings.");
        }
        else if (pendingLayout == 0) ProbeInput.Events.LogWarning("Bindings menu sibling positions did not match the requested order.");
    }

    internal static bool IsCombat(ButtonInputAction action) => action is ButtonInputAction.Primary or
        ButtonInputAction.WeaponSkill1 or ButtonInputAction.WeaponSkill2 or ButtonInputAction.TravelSkill or
        ButtonInputAction.OffensiveSpell or ButtonInputAction.DefensiveSpell or ButtonInputAction.UltimateSpell or
        ButtonInputAction.CliffJump;

    internal static bool IsPowerOrEmote(ButtonInputAction action) => action is
        ButtonInputAction.ToggleActionWheel or ButtonInputAction.ToggleEmoteWheel or
        ButtonInputAction.VampirePowersMenu or ButtonInputAction.EmotesMenu or
        (>= ButtonInputAction.Shapeshift_Modifier and <= ButtonInputAction.Shapeshift_12) or
        (>= ButtonInputAction.Emotes_Modifier and <= ButtonInputAction.Emotes_12);

    private static Transform? RootRow(Transform content, Transform node)
    {
        while (node != null && node.parent != content) node = node.parent;
        return node;
    }

    private static void AddProfileControls(RebindingMenu view)
    {
        if (profilePicker != null || classHeader == null) return;
        OptionsPanel_Controls? source = null;
        foreach (var panel in Resources.FindObjectsOfTypeAll<OptionsPanel_Controls>())
            if (panel.DropdownPrefab != null && panel.ButtonPrefab != null) { source = panel; break; }
        if (source == null)
        {
            if (pendingLayout == 1) ProbeInput.Events.LogWarning("Controls menu templates unavailable for class binding profiles.");
            return;
        }

        var captionObject = new GameObject("Class binding layer");
        captionObject.layer = view.gameObject.layer;
        var rect = captionObject.AddComponent<RectTransform>();
        rect.SetParent(view.ContentNode, false);
        layerCaption = captionObject.AddComponent<TextMeshProUGUI>();
        var headerText = classHeader.GetComponentInChildren<TMP_Text>(true);
        if (headerText != null)
        {
            layerCaption.font = headerText.font;
            layerCaption.fontSharedMaterial = headerText.fontSharedMaterial;
            layerCaption.color = headerText.color;
        }
        layerCaption.fontSize = headerText != null ? headerText.fontSize * .68f : 20;
        layerCaption.alignment = TextAlignmentOptions.MidlineLeft;
        layerCaption.raycastTarget = false;
        captionObject.AddComponent<LayoutElement>().preferredHeight = layerCaption.fontSize * 1.6f;

        var choices = new Il2CppSystem.Collections.Generic.List<string>();
        choices.Add("Universal Layer");
        foreach (var title in ClassBindingProfiles.Titles) choices.Add(title);
        profilePicker = UIHelper.InstantiatePrefabUnderAnchor(source.DropdownPrefab, view.ContentNode);
        profilePicker.Initialize(TextKey("9e5374d0-9f31-43a3-9fcb-26344aaa3422", "Class Selection"), default,
            new Il2CppReferenceArray<LocalizedKeyValue>(0), choices, 0, 0, (Il2CppSystem.Action<int>)SelectProfile);
        RegisterEntry(view, profilePicker);
        copyBase = Button("66735195-06b3-4ef8-93cc-d8db8b42625a", "Copy Universal Layer Key Binds To All Classes", () => { if (editing == null) Copy(null); });
        resetProfile = Button("e0a49115-af5c-48ee-82bd-83cedc9fda0d", "Reset to Universal Layer Default", () => { if (editing != null) Copy(editing); });
        SelectProfile(0);

        SettingsEntry_Button Button(string id, string label, System.Action click)
        {
            var button = UIHelper.InstantiatePrefabUnderAnchor(source.ButtonPrefab, view.ContentNode);
            var text = TextKey(id, label);
            button.Initialize(TextKey("f9e02a50-6ccf-4436-97c6-32f1642c94db", "Keybinds"), default, default,
                new Il2CppSystem.Nullable_Unboxed<LocalizationKey>(text), (Il2CppSystem.Action)(() => click()));
            var caption = button.ButtonText?.Text;
            if (caption != null) { caption.enableAutoSizing = true; caption.fontSizeMin = 12; }
            RegisterEntry(view, button);
            return button;
        }
    }

    private static void RegisterEntry(RebindingMenu view, SettingsEntryBase entry) =>
        view.EntriesSelectionGroup.AddEntry(ref entry);

    private static void SelectProfile(int index)
    {
        if (index < 0 || index > ClassBindingProfiles.Titles.Length) return;
        if (captureStarted >= 0) Finish(null);
        editingClass = index == 0 ? null : ClassRoster.All[index - 1];
        editing = editingClass?.Title;
        pendingLayout = 12;
        nextLayoutCheck = 0;
        RefreshMainLabels();
        foreach (var slot in ClassSlots.Ordered)
        {
            string label = slot.Label();
            if (editingClass != null) label += $" ({editingClass.Kit[slot].Name()})";
            Rows[slot].HeaderText.ForceSet(label);
        }
        Rows[ClassSlot.JavelinRecall].gameObject.SetActive(editingClass == null || editingClass.JavelinSkillNumber.HasValue);
        if (layerCaption != null) layerCaption.text = ClassBindingProfiles.Caption(editing);
        if (copyBase != null) copyBase.gameObject.SetActive(editing == null);
        if (resetProfile != null) resetProfile.gameObject.SetActive(editing != null);
        RefreshRows();
        if (menu != null) LayoutRebuilder.MarkLayoutForRebuild(menu.ContentNode);
    }

    private static void RefreshMainLabels()
    {
        if (mainQ != null)
        {
            if (editingClass == null) mainQ.HeaderText.Set(universalQ);
            else mainQ.HeaderText.ForceSet($"Weapon Skill 1 ({editingClass.MainWeapon.Q.Name()})");
        }
        if (mainE != null)
        {
            if (editingClass == null) mainE.HeaderText.Set(universalE);
            else mainE.HeaderText.ForceSet($"Weapon Skill 2 ({editingClass.MainWeapon.E.Name()})");
        }
    }

    private static void Copy(string? destination)
    {
        ProbeInput.CopyBase(destination);
        RefreshRows();
    }

    private static void RefreshRows()
    {
        foreach (var row in Rows) row.Value.SetPrimary(Display(ProbeInput.Key(row.Key, editing)));
    }

    private static void AddClassRows(RebindingMenu menu)
    {
        var description = TextKey("9448c912-b6cb-4cf0-b202-5207d8c6c191",
            "Choose a keyboard key or mouse button. Escape cancels. Backspace clears the binding.");
        void Add(ClassSlot slot, string id) => Rows.Add(slot,
            MakeRow(menu, TextKey(id, slot.Label()), description, ProbeInput.Key(slot, editing)));
        Add(ClassSlot.JavelinRecall, "11d3f924-4bdc-44f7-a0cf-45350610610c");
        Add(ClassSlot.ToggleClass, "66c90b09-2620-42ae-80c0-6008cab42a9d");
        Add(ClassSlot.Secondary, "2fcab168-5193-4daf-82a2-370c1edc45c7");
        Add(ClassSlot.WeaponSkill3, "bbacf5b1-d9ac-4acf-b011-4fc593da30ab");
        Add(ClassSlot.WeaponSkill4, "8588ac94-a2d8-4e50-b43a-afc8b25224da");
        Add(ClassSlot.WeaponSkill5, "da338679-d509-4daa-ad05-82f815e6675e");
        Add(ClassSlot.WeaponSkill6, "6df3e508-2451-4753-bd13-b8eda751af80");
    }

    private static SettingsEntry_Binding MakeRow(RebindingMenu menu, LocalizationKey title, LocalizationKey description, KeyCode key)
    {
        var row = UIHelper.InstantiatePrefabUnderAnchor(menu.ControlsInputEntryPrefab, menu.ContentNode);
        row.Initialize(ControllerType.KeyboardAndMouse, ButtonInputAction.None, AnalogInputAction.None,
            true, false, true,
            (Il2CppSystem.Action<SettingsEntry_Binding, bool, ButtonInputAction, AnalogInputAction, bool>)BeginCapture,
            (Il2CppSystem.Action<SettingsEntry_Binding, ButtonInputAction>)ClearBinding, true, true);
        row.SetInputInfo(title, description);
        row.SetPrimary(Display(key));
        row.SecondaryButton.gameObject.SetActive(false);
        SettingsEntryBase entry = row;
        menu.EntriesSelectionGroup.AddEntry(ref entry);
        return row;
    }

    internal static LocalizationKey TextKey(string id, string label)
    {
        var asset = AssetGuid.FromGuid(new Il2CppSystem.Guid(id));
        Localization._LocalizedStrings.TryAdd(asset, label);
        return new LocalizationKey(asset);
    }

    private static void BeginCapture(SettingsEntry_Binding entry, bool primary, ButtonInputAction button,
        AnalogInputAction analog, bool positive)
    {
        if (captureStarted >= 0 || !SkillFor(entry).HasValue || menu == null) return;
        capturing = entry;
        captureStarted = Time.frameCount;
        entry.SetPrimary("Press a key…");
        // Keep a mouse binding from clicking any other settings button under the pointer.
        clickShield = new GameObject("CLASSv1 binding capture");
        clickShield.layer = menu.gameObject.layer;
        var rect = clickShield.AddComponent<RectTransform>();
        rect.SetParent(menu.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        clickShield.AddComponent<Image>().color = Color.clear;
    }

    private static void ClearBinding(SettingsEntry_Binding entry, ButtonInputAction action)
    {
        if (!SkillFor(entry).HasValue) return;
        capturing = entry;
        Finish(KeyCode.None);
    }

    // Capture only while our row is listening. Native input contexts own their ECS input buffers.
    internal static void PollCapture()
    {
        if (pendingLayout > 0) PlaceSections();
        if (captureStarted < 0) return;
        if (menu == null || !menu.isActiveAndEnabled || !Application.isFocused) Finish(null);
        else if (Time.frameCount != captureStarted)
        {
            foreach (var key in Keys)
            {
                if (key <= KeyCode.None || key > KeyCode.Mouse6 || !UnityEngine.Input.GetKeyDown(key)) continue;
                Finish(key switch { KeyCode.Escape => null, KeyCode.Backspace => KeyCode.None, _ => key });
                break;
            }
        }
    }

    private static void Finish(KeyCode? choice)
    {
        if (SkillFor(capturing) is { } skill)
        {
            if (choice.HasValue) ProbeInput.SetKey(editing, skill, choice.Value);
            RefreshRows();
        }
        capturing = null;
        consumedFrame = Time.frameCount;
        captureStarted = -1;
        if (clickShield != null) UnityEngine.Object.Destroy(clickShield);
        clickShield = null;
    }

    internal static void Clear()
    {
        if (captureStarted >= 0) Finish(null);
        classHeader = powersHeader = null;
        editing = null; editingClass = null; mainQ = mainE = null;
        profilePicker = null; copyBase = resetProfile = null; layerCaption = null;
        pendingLayout = 0;
        nextLayoutCheck = 0;
        menu = null;
        Rows.Clear();
    }

    internal static string Display(KeyCode value)
    {
        if (value == KeyCode.None) return "Unbound";
        if (value == KeyCode.Mouse1) return "RMB";
        if (value >= KeyCode.Mouse0 && value <= KeyCode.Mouse6) return $"M{1 + (int)value - (int)KeyCode.Mouse0}";
        if (value >= KeyCode.Alpha0 && value <= KeyCode.Alpha9) return ((int)value - (int)KeyCode.Alpha0).ToString();
        return value.ToString();
    }
}
