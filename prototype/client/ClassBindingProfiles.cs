using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ClassV1.Input;

// Profile titles also identify the class selected by the weapon registry. A
// profile can be configured before that class has a playable loadout.
internal static class ClassBindingProfiles
{
    internal static readonly string[] Titles = ClassRoster.All.Select(c => c.Title).ToArray();

    internal static string Caption(string? title)
    {
        if (title == null) return "(Universal Class Key Bindings)";
        int weapon = title.LastIndexOf(" (", StringComparison.Ordinal);
        string className = weapon < 0 ? title : title[..weapon];
        return $"* ({className} Key Bind Profile)";
    }

    // Persist in explicit menu order, independently of enum numeric values.
    internal static int[] Copy(Func<ClassSlot, int> read) => ClassSlots.MenuOrder.Select(read).ToArray();

    internal static void Assign(int[] keys, ClassSlot slot, int key)
    {
        int target = Array.IndexOf(ClassSlots.MenuOrder, slot);
        if (key != 0)
            for (int i = 0; i < keys.Length; i++)
                if (i != target && keys[i] == key) keys[i] = 0;
        keys[target] = key;
    }

    internal static string Encode(int[] keys) => string.Join(",", keys.Select(key => key.ToString(CultureInfo.InvariantCulture)));

    internal static int[]? Decode(string value, Func<int, bool> valid)
    {
        var fields = value.Split(',');
        int size = ClassSlots.MenuOrder.Length;
        if (fields.Length != size && fields.Length != size - 1) return null;
        var keys = new int[size];
        keys[^1] = -1; // A profile saved before Recall inherits its Universal binding.
        for (int i = 0; i < fields.Length; i++)
            if (!(i == size - 1 && fields[i] == "-1") &&
                (!int.TryParse(fields[i], NumberStyles.None, CultureInfo.InvariantCulture, out keys[i]) || !valid(keys[i]))) return null;
        return keys;
    }
}

