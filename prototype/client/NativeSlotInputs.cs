using System.Collections.Generic;
using ProjectM;
using Unity.Collections;

namespace ClassV1.Input;

// Keep releases visible if the mode changes while the player is holding a skill.
internal struct HarvestInputFilter
{
    private FilteredButtons down, held;
    internal static bool Blocks(ButtonInputAction action) => action is
        ButtonInputAction.WeaponSkill1 or ButtonInputAction.WeaponSkill2 or
        ButtonInputAction.DefensiveSpell or ButtonInputAction.UltimateSpell;

    internal static bool BlocksBarEntry(string name, ButtonInputAction? indexedAction)
    {
        // Stock entries keep these names even when the keys or equipped spells change.
        ButtonInputAction? action = name switch
        {
            "AbilityBarEntry_Primary" => ButtonInputAction.Primary,
            "AbilityBarEntry_WeaponSkill1" => ButtonInputAction.WeaponSkill1,
            "AbilityBarEntry_WeaponSkill2" => ButtonInputAction.WeaponSkill2,
            "AbilityBarEntry_Travel" => ButtonInputAction.TravelSkill,
            "AbilityBarEntry_Spell1" => ButtonInputAction.OffensiveSpell,
            "AbilityBarEntry_Spell2" => ButtonInputAction.DefensiveSpell,
            "AbilityBarEntry_Ultimate" => ButtonInputAction.UltimateSpell,
            _ => indexedAction
        };
        return action.HasValue && Blocks(action.Value);
    }

    internal void Apply(InputState inputs)
    {
        down.Remove(inputs.InputsDown, Blocks);
        held.Remove(inputs.InputsPressed, Blocks);
    }
    internal void Restore(InputState inputs)
    {
        down.Restore(inputs.InputsDown);
        held.Restore(inputs.InputsPressed);
    }
}

internal struct FilteredButtons
{
    private List<(int Index, ButtonInputAction Action)>? removed;
    internal void Remove(NativeList<ButtonInputAction> list, System.Predicate<ButtonInputAction> matches)
    {
        if (!list.IsCreated) return;
        for (int i = list.Length - 1; i >= 0; i--)
        {
            var action = list[i];
            if (!matches(action)) continue;
            (removed ??= new()).Add((i, action));
            list.RemoveAt(i);
        }
    }
    internal void Restore(NativeList<ButtonInputAction> list)
    {
        if (removed == null) return;
        for (int i = removed.Count - 1; i >= 0; i--)
        {
            var (index, action) = removed[i];
            list.InsertRangeWithBeginEnd(index, index + 1);
            list[index] = action;
        }
        removed = null;
    }
}

internal struct CombatBarInputs
{
    private FilteredButtons down, held, up;
    internal static bool IsSlot(ButtonInputAction action) =>
        (uint)((int)action - (int)ButtonInputAction.ActionBar1) < 8;

    internal static int Presses(InputState inputs)
    {
        int mask = 0;
        var edges = inputs.InputsDown;
        if (edges.IsCreated)
            for (int i = 0; i < edges.Length; i++)
                if (IsSlot(edges[i])) mask |= 1 << ((int)edges[i] - (int)ButtonInputAction.ActionBar1);
        return mask;
    }

    internal void Apply(InputState inputs)
    {
        down.Remove(inputs.InputsDown, IsSlot);
        held.Remove(inputs.InputsPressed, IsSlot);
        up.Remove(inputs.InputsUp, IsSlot);
    }

    internal void Restore(InputState inputs)
    {
        down.Restore(inputs.InputsDown);
        held.Restore(inputs.InputsPressed);
        up.Restore(inputs.InputsUp);
    }
}

// Only the two combat mappers see this temporary view. Other mappers get the
// exact original list, including the position of a native Shift binding.
internal struct NativeSlotInputs
{
    private const ButtonInputAction Slot = ButtonInputAction.Ability4;
    private ListEdit down, held, up;

    internal static bool HasAction(InputState inputs) =>
        (inputs.InputsDown.IsCreated && inputs.IsInputDown(Slot)) ||
        (inputs.InputsPressed.IsCreated && inputs.IsInputPressed(Slot)) ||
        (inputs.InputsUp.IsCreated && inputs.IsInputUp(Slot));

    internal bool Apply(InputState inputs, PrimaryButton signal)
    {
        bool wantDown = signal == PrimaryButton.Down;
        bool wantHeld = wantDown || signal == PrimaryButton.Held;
        bool wantUp = signal == PrimaryButton.Up;
        bool fits = (!wantDown || CanSupply(inputs.InputsDown)) &&
                    (!wantHeld || CanSupply(inputs.InputsPressed)) &&
                    (!wantUp || CanSupply(inputs.InputsUp));
        down.Set(inputs.InputsDown, fits && wantDown);
        held.Set(inputs.InputsPressed, fits && wantHeld);
        up.Set(inputs.InputsUp, fits && wantUp);
        return fits;
    }

    private static bool CanSupply(NativeList<ButtonInputAction> inputs)
    {
        if (!inputs.IsCreated) return false;
        if (inputs.Length < inputs.Capacity) return true;
        for (int i = 0; i < inputs.Length; i++)
            if (inputs[i] == Slot) return true;
        return false;
    }

    internal void Restore(InputState inputs)
    {
        down.Restore(inputs.InputsDown);
        held.Restore(inputs.InputsPressed);
        up.Restore(inputs.InputsUp);
    }

    private struct ListEdit
    {
        private bool added, removed;
        private int index;
        private List<int>? otherIndices;

        public void Set(NativeList<ButtonInputAction> inputs, bool wanted)
        {
            if (!inputs.IsCreated) return;
            bool present = false;
            for (int i = inputs.Length - 1; i >= 0; i--)
            {
                if (inputs[i] != Slot) continue;
                if (wanted && !present) { present = true; continue; }
                if (!removed) { index = i; removed = true; }
                else (otherIndices ??= new()).Add(i);
                inputs.RemoveAt(i);
            }
            if (wanted && !present)
            {
                index = inputs.Length;
                inputs.AddNoResize(Slot);
                added = true;
            }
        }

        public void Restore(NativeList<ButtonInputAction> inputs)
        {
            if (added)
            {
                if (index < inputs.Length && inputs[index] == Slot) inputs.RemoveAt(index);
                return;
            }
            if (!removed) return;
            if (otherIndices != null)
                for (int i = otherIndices.Count - 1; i >= 0; i--) Insert(inputs, otherIndices[i]);
            Insert(inputs, index);
        }

        private static void Insert(NativeList<ButtonInputAction> inputs, int at)
        {
            inputs.InsertRangeWithBeginEnd(at, at + 1);
            inputs[at] = Slot;
        }
    }
}
