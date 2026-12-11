using System;
using System.Globalization;

namespace ClassV1;

// A recycled network index must never inherit another character's class.
internal readonly record struct PlateId(int Index, byte Generation)
{
    internal const int BatchSize = 12;
    internal const string CastPrefix = "[CLSVIS] ";
    internal const string Prefix = "[CLSPLATE] ";
    public override string ToString() => FormattableString.Invariant($"{Index}.{Generation}");

    internal static bool TryRead(string text, out PlateId id)
    {
        id = default;
        var parts = text.Split('.');
        if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
            !byte.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out byte generation)) return false;
        id = new(index, generation);
        return true;
    }
}
