using System;
using System.Linq;

namespace ClassV1.Input;

internal enum ClassSlot { Secondary, WeaponSkill3, WeaponSkill4, WeaponSkill5, WeaponSkill6, ToggleClass, JavelinRecall }

internal static class ClassSlots
{
    internal static readonly ClassSlot[] Ordered = { ClassSlot.Secondary, ClassSlot.WeaponSkill3, ClassSlot.WeaponSkill4, ClassSlot.WeaponSkill5, ClassSlot.WeaponSkill6 };
    internal static readonly ClassSlot[] MenuOrder = new[] { ClassSlot.ToggleClass }.Concat(Ordered).Append(ClassSlot.JavelinRecall).ToArray();

    internal static string Label(this ClassSlot slot) => slot switch
    {
        ClassSlot.ToggleClass => "Harvest/Combat Mode",
        ClassSlot.JavelinRecall => "Javelin Recall",
        ClassSlot.Secondary => "Secondary",
        ClassSlot.WeaponSkill3 => "Weapon Skill 3",
        ClassSlot.WeaponSkill4 => "Weapon Skill 4",
        ClassSlot.WeaponSkill5 => "Weapon Skill 5",
        ClassSlot.WeaponSkill6 => "Weapon Skill 6",
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };
}

// The first sub-weapon supplies Secondary and skills 3/4. The other supplies skills 5/6.
internal sealed record ClassLoadout(ExtraSkill Secondary, ExtraSkill Sub1Q, ExtraSkill Sub1E, ExtraSkill Sub2Q, ExtraSkill Sub2E)
{
    internal static ClassLoadout GraveWarden => ClassRoster.GraveWarden.Kit;
    internal static ClassLoadout Beastslayer => ClassRoster.Beastslayer.Kit;

    internal ExtraSkill this[ClassSlot slot] => slot switch
    {
        ClassSlot.Secondary => Secondary, ClassSlot.WeaponSkill3 => Sub1Q, ClassSlot.WeaponSkill4 => Sub1E,
        ClassSlot.WeaponSkill5 => Sub2Q, ClassSlot.WeaponSkill6 => Sub2E,
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    internal ClassSlot? CooldownSlot(ExtraSkill skill)
    {
        foreach (var slot in ClassSlots.Ordered)
            if (slot != ClassSlot.Secondary && this[slot] == skill) return slot;
        return null;
    }
}
