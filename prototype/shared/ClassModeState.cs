using System;
using System.Globalization;

namespace ClassV1;

internal readonly record struct ClassModeState(bool Combat, double ReadyAt, int Weapon = 0, int SkillUnlocks = -1)
{
    // Ordinary clients see a welcome message; CLASSv1 clients use this exact server message for discovery.
    internal const string HostAnnouncement = "[CLASSv1] This world supports class controls (protocol 1).";
    internal const double Cooldown = 3;
    internal const string Prefix = "[CLASSv1-MODE1] ";
    internal bool CanSwitch(double now) => now >= ReadyAt;
    internal ClassModeState Switch(double now, int heldWeapon = 0) => new(!Combat, now + Cooldown, Combat ? 0 : heldWeapon);
    // While cooling, the label names the mode the player is waiting to enter.
    internal bool LabelNamesCombat(bool cooling) => cooling ? !Combat : Combat;
    internal string Label(bool cooling)
    {
        var mode = LabelNamesCombat(cooling) ? "Combat Mode" : "Harvest Mode";
        return cooling ? mode + " Cooldown" : mode;
    }
    internal string Encode(double now) => FormattableString.Invariant(
        $"{Prefix}{(Combat ? 1 : 0)} {now:R} {ReadyAt:R} {Weapon}") + (SkillUnlocks < 0 ? "" : " " + SkillUnlocks.ToString(CultureInfo.InvariantCulture));
    internal static bool TryRead(string text, out ClassModeState state, out double sent)
    {
        state = default;
        sent = 0;
        if (!text.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        var fields = text.Substring(Prefix.Length).Split(' ');
        int weapon = 0, unlocks = -1;
        if (fields.Length is not (3 or 4 or 5) || fields[0] is not ("0" or "1") ||
            (fields.Length == 5 && (!int.TryParse(fields[4], out unlocks) || (uint)unlocks > 3)) ||
            (fields.Length >= 4 && !int.TryParse(fields[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out weapon)) ||
            !ReadTime(fields[1], out sent) || !ReadTime(fields[2], out var ready) || ready > sent + Cooldown) return false;
        state = new(fields[0] == "1", ready, fields[0] == "1" ? weapon : 0, unlocks);
        return true;
    }
    private static bool ReadTime(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value) && value >= 0;
}
