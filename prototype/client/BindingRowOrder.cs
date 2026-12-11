using System;
using System.Collections.Generic;

namespace ClassV1.Input;

internal static class BindingRowOrder
{
    internal static bool PlaceAfter<T>(T anchor, IReadOnlyList<T> rows, Func<T, int> indexOf, Action<T, int> move)
    {
        var previous = anchor;
        foreach (var row in rows)
        {
            int from = indexOf(row);
            // Removing an earlier sibling shifts the anchor left before insertion.
            int after = indexOf(previous);
            int target = from < after ? after : after + 1;
            if (from != target) move(row, target);
            previous = row;
        }
        int start = indexOf(anchor) + 1;
        for (int i = 0; i < rows.Count; i++)
            if (indexOf(rows[i]) != start + i) return false;
        return true;
    }
}
