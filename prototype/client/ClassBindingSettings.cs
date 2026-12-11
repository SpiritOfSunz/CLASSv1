using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace ClassV1.Input;

internal sealed class ClassBindingSettings
{
    private readonly ConfigFile config;
    private readonly Dictionary<ClassSlot, ConfigEntry<KeyCode>> bindings = new();
    private readonly Dictionary<string, ConfigEntry<string>> entries = new();
    private readonly Dictionary<string, int[]> profiles = new();

    internal ClassBindingSettings(ConfigFile config)
    {
        this.config = config;
        SaveTogether(() =>
        {
            foreach (var slot in ClassSlots.Ordered)
            {
                var legacy = config.Bind("Input", ClassLoadout.GraveWarden[slot].ToString(), KeyCode.None, "");
                bindings.Add(slot, config.Bind("Class Slots", slot.ToString(), legacy.Value,
                    "Base layer key in Options > Controls > Key Bindings > Additional Abilities."));
                config.Remove(legacy.Definition);
            }
            bindings.Add(ClassSlot.JavelinRecall, config.Bind("Class Slots", "JavelinRecall", KeyCode.None,
                "Recall your active Javelin along its normal return path."));
            bindings.Add(ClassSlot.ToggleClass, config.Bind("Class Slots", "ToggleClass", KeyCode.None,
                "Switch between Harvest Mode and Combat Mode."));
            foreach (var title in ClassBindingProfiles.Titles)
            {
                var entry = config.Bind("Class Binding Profiles", title, "", "An empty profile uses the base layer.");
                entries.Add(title, entry);
                var stored = ClassBindingProfiles.Decode(entry.Value, code => Enum.IsDefined(typeof(KeyCode), code));
                if (stored != null) profiles[title] = stored;
            }
        });
    }

    internal KeyCode Key(ClassSlot slot, string? profile)
    {
        if (profile == null || !profiles.TryGetValue(profile, out var keys)) return bindings[slot].Value;
        int code = keys[Array.IndexOf(ClassSlots.MenuOrder, slot)];
        if (code >= 0) return (KeyCode)code;
        // Older profiles inherit the new action without stealing a customized key.
        var universal = bindings[slot].Value;
        return Array.IndexOf(keys, (int)universal) < 0 ? universal : KeyCode.None;
    }

    internal void SetKey(string? profile, ClassSlot slot, KeyCode key)
    {
        var keys = ClassBindingProfiles.Copy(s => (int)Key(s, profile));
        bool inheritRecall = profile != null && slot != ClassSlot.JavelinRecall &&
            (!profiles.TryGetValue(profile, out var existing) || existing[^1] == -1);
        ClassBindingProfiles.Assign(keys, slot, (int)key);
        if (inheritRecall) keys[^1] = -1;
        SaveTogether(() =>
        {
            if (profile != null) Store(profile, keys);
            else for (int i = 0; i < keys.Length; i++) bindings[ClassSlots.MenuOrder[i]].Value = (KeyCode)keys[i];
        });
    }

    internal void CopyBase(string? onlyClass)
    {
        var keys = ClassBindingProfiles.Copy(s => (int)Key(s, null));
        SaveTogether(() =>
        {
            if (onlyClass != null) Store(onlyClass, keys);
            else foreach (string title in ClassBindingProfiles.Titles) Store(title, (int[])keys.Clone());
        });
    }

    private void Store(string title, int[] keys)
    {
        profiles[title] = keys;
        entries[title].Value = ClassBindingProfiles.Encode(keys);
    }

    private void SaveTogether(Action update)
    {
        bool auto = config.SaveOnConfigSet;
        config.SaveOnConfigSet = false;
        try { update(); config.Save(); }
        finally { config.SaveOnConfigSet = auto; }
    }
}
