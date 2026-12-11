using System;

namespace ClassV1.Input;

internal static class SlasherAppearance
{
    internal const int Ambush = -13231823;
    internal static bool UsesBlades(int group) => group is (int)ExtraSkill.SlasherPrimary or
        (int)ExtraSkill.ElusiveStrike or (int)ExtraSkill.Camouflage or Ambush;

    internal static string? Counterpart(string reaper)
    {
        const string prefix = "Item_Weapon_Reaper_";
        if (!reaper.StartsWith(prefix, StringComparison.Ordinal)) return null;
        string tier = reaper.Substring(prefix.Length);
        // The General's Soul Reaper has no named Slasher counterpart.
        if (tier == "T06_Iron_UndeadGeneral") tier = "T06_Iron_Reinforced";
        return "Item_Weapon_Slashers_" + tier;
    }
}
