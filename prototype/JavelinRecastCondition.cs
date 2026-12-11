using System;
using System.Runtime.CompilerServices;
using ProjectM;
using ProjectM.Shared;
using Stunlock.Core;
using Unity.Entities;

namespace ClassV1.Probe;

// Own one condition per server world. Only the eligible weapon type changes;
// lifetime, slot priority, source group, and all other native predicates stay native.
internal static class JavelinRecastCondition
{
    private static BlobAssetReference<ConditionBlob> native, borrowed;
    private static IntPtr ownerWorld;

    internal static unsafe bool Prepare(World world, ReplaceAbilityOnSlotBuff row)
    {
        if (borrowed.IsCreated) return ownerWorld == world.Pointer;
        if (!row.Condition.IsCreated) return false;
        var data = row.Condition.m_data;
        byte* start = data.m_Ptr;
        int length = data.Header->Length;
        if (length < sizeof(ConditionBlob) || length > 1024 * 1024) return false;
        // BlobArray offsets are relative to the offset field in the original
        // allocation. Reading the struct by value would invalidate this offset.
        var array = &((ConditionBlob*)start)->Conditionals;
        long offset = (byte*)&array->m_OffsetPtr - start + array->m_OffsetPtr;
        int count = array->m_Length;
        if (count <= 0 || offset < sizeof(ConditionBlob) || offset + (long)count * sizeof(ConditionElement) > length) return false;
        var bytes = new ReadOnlySpan<byte>(start, length).ToArray();
        fixed (byte* copy = bytes)
        {
            var predicates = (ConditionElement*)(copy + offset);
            bool changed = false;
            for (int i = 0; i < count; i++)
            {
                ref var predicate = ref predicates[i];
                ClassProbe.Events.LogInfo($"Javelin recast predicate {i}: {predicate.Source}.");
                if (predicate.Source != ConditionSource.HasBuff) continue;
                ref readonly var check = ref predicate.Union.TargetPrefab;
                ClassProbe.Events.LogInfo($"Javelin recast buff condition target={check.Target} prefab={check.Prefab.GuidHash} invert={check.Invert}.");
                // Iron Reaper Ability03 is the instance that actually supplies
                // Javelin in this trial; the native condition checks Twinblade equip.
                if (check.Invert || check.Prefab.GuidHash is not (-1138655105 or 188111866)) continue;
                // This is our byte copy, before publishing it as an immutable game blob.
                Unsafe.AsRef(in check.Prefab) = new PrefabIdentifier(-244154805);
                changed = true;
            }
            if (!changed) return false;
            borrowed = BlobAssetReference<ConditionBlob>.Create(copy, length);
        }
        native = row.Condition;
        ownerWorld = world.Pointer;
        ClassProbe.Events.LogInfo("Prepared Javelin recast condition for the Iron Reaper equipment buff.");
        return true;
    }

    internal static bool Apply(ref ReplaceAbilityOnSlotBuff row)
    {
        if (!borrowed.IsCreated || row.Slot != 1 || row.ReplaceGroupId.GuidHash != JavelinTrace.Throw ||
            row.NewGroupId.GuidHash != JavelinTrace.Recast || !row.Condition.Equals(native)) return false;
        row.Condition = borrowed;
        return true;
    }

    internal static void Release(World world)
    {
        if (world.Pointer != ownerWorld || !borrowed.IsCreated) return;
        borrowed.Dispose();
        borrowed = default;
        native = default;
        ownerWorld = IntPtr.Zero;
    }
}
