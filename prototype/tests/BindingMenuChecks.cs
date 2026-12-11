using System;
using System.Collections.Generic;
using System.Linq;
using ClassV1.Input;

internal static class BindingMenuChecks
{
    internal static void Run()
    {
        var native = new[] { "Movement", "Skills & Attacks", "Primary", "Jump from Cliffs", "Action Wheel",
            "Power modifier", "Power 1", "Emote modifier", "Emote 1", "General", "Chat", "Emote Wheel",
            "Panels", "Vampire Powers menu", "Building", "Fill Wallpaper" };
        if (ClassBindingProfiles.Caption(null) != "(Universal Class Key Bindings)" ||
            ClassBindingProfiles.Caption("Grave Warden (Reaper)") != "* (Grave Warden Key Bind Profile)" ||
            ClassBindingProfiles.Titles.Any(title => ClassBindingProfiles.Caption(title) != $"* ({title.Split('(')[0].TrimEnd()} Key Bind Profile)"))
            throw new Exception("The binding caption should identify the selected class without repeating its weapon.");
        var layerControls = new[] { "Additional Abilities", ClassBindingProfiles.Caption(null), "Class Selection", "Copy Universal Layer Key Binds To All Classes", "Reset to Universal Layer Default" };
        var classes = layerControls.Concat(ClassSlots.MenuOrder.Select(s => s.Label())).ToArray();
        if (!classes.Skip(layerControls.Length).SequenceEqual(new[] { "Harvest/Combat Mode", "Secondary", "Weapon Skill 3", "Weapon Skill 4", "Weapon Skill 5", "Weapon Skill 6", "Javelin Recall" }))
            throw new Exception("Harvest/Combat Mode must precede Secondary and the four weapon skills.");
        var javelins = ClassV1.ClassRoster.All.Where(c => c.JavelinSkillNumber.HasValue)
            .ToDictionary(c => c.Title, c => c.JavelinSkillNumber);
        if (javelins.Count != 4 || javelins["Pit Fighter (Twinblade)"] != 1 || javelins["Blade Dancer (Sword)"] != 3 ||
            javelins["Grave Warden (Reaper)"] != 5 || javelins["Skirmisher (Daggers)"] != 5)
            throw new Exception("The recall row must follow the actual Javelin slot.");
        var powers = new[] { "Powers & Emotes", "Action Wheel", "Power modifier", "Power 1", "Emote modifier", "Emote 1", "Emote Wheel", "Vampire Powers menu" };
        var block = classes.Concat(powers).ToArray();
        var rows = native.Concat(classes).Concat(new[] { "Retro Camera", "Toggle camera", "Powers & Emotes" }).ToList();
        var expected = native.Take(4).Concat(block).Concat(new[] { "General", "Chat", "Panels", "Building", "Fill Wallpaper", "Retro Camera", "Toggle camera" });
        void Move(string row, int index) { rows.Remove(row); rows.Insert(index, row); }
        if (!BindingRowOrder.PlaceAfter("Jump from Cliffs", block, rows.IndexOf, Move) || !rows.SequenceEqual(expected))
            throw new Exception("Regrouping the displayed menu failed.");
        rows.Remove("Emote Wheel");
        rows.Insert(0, "Emote Wheel");
        if (!BindingRowOrder.PlaceAfter("Jump from Cliffs", block, rows.IndexOf, Move) || !rows.SequenceEqual(expected))
            throw new Exception("A power binding initially above combat landed in the wrong section.");
        if (!BindingRowOrder.PlaceAfter("Jump from Cliffs", block, rows.IndexOf, (_, _) => throw new Exception("An already ordered row moved.")))
            throw new Exception("Rechecking a completed layout failed.");
        Console.WriteLine("Passed displayed menu reordering, scattered power rows, camera placement and repeat layout checks.");
    }
}
