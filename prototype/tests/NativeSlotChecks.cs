using System;
using System.Collections.Generic;
using System.Linq;
using ClassV1.Input;
using ProjectM;
using Unity.Collections;

// These small stand-ins let the production filter run outside a Unity process.
namespace Unity.Collections
{
    internal readonly struct NativeList<T>
    {
        private readonly List<T>? values;
        internal NativeList(int capacity, params T[] items) { values = new(capacity); values.AddRange(items); }
        internal bool IsCreated => values != null;
        internal int Length => values!.Count;
        internal int Capacity => values!.Capacity;
        internal T this[int i] { get => values![i]; set => values![i] = value; }
        internal void RemoveAt(int i) => values!.RemoveAt(i);
        internal void AddNoResize(T value)
        {
            if (Length == Capacity) throw new InvalidOperationException("Input list capacity exceeded");
            values!.Add(value);
        }
        internal void InsertRangeWithBeginEnd(int start, int end)
        {
            if (end != start + 1 || Length == Capacity) throw new InvalidOperationException("Unexpected restore");
            values!.Insert(start, default!);
        }
        internal T[] Snapshot() => values!.ToArray();
    }
}

namespace ProjectM
{
    internal enum ButtonInputAction
    {
        Primary = 100, TravelSkill = 101, WeaponSkill1 = 102, WeaponSkill2 = 103,
        OffensiveSpell = 104, DefensiveSpell = 105, UltimateSpell = 106, Ability4 = 112, ActionBar1 = 200
    }
    internal struct InputState
    {
        internal NativeList<ButtonInputAction> InputsDown, InputsPressed, InputsUp;
        internal bool IsInputDown(ButtonInputAction a) => InputsDown.Snapshot().Contains(a);
        internal bool IsInputPressed(ButtonInputAction a) => InputsPressed.Snapshot().Contains(a);
        internal bool IsInputUp(ButtonInputAction a) => InputsUp.Snapshot().Contains(a);
    }
}

internal static class NativeSlotChecks
{
    private const ButtonInputAction Slot = ButtonInputAction.Ability4;
    private const ButtonInputAction Other = ButtonInputAction.TravelSkill;
    private const ButtonInputAction Primary = ButtonInputAction.Primary;

    internal static void Run()
    {
        for (int slot = 0; slot < 8; slot++)
        {
            var action = (ButtonInputAction)((int)ButtonInputAction.ActionBar1 + slot);
            var keys = new[] { Other, action, Primary, action };
            var state = new InputState { InputsDown = new(4, keys), InputsPressed = new(4, keys), InputsUp = new(4, keys) };
            if (CombatBarInputs.Presses(state) != (1 << slot)) throw new Exception("Combat slot press was misrouted.");
            var filter = new CombatBarInputs();
            filter.Apply(state);
            if (CombatBarInputs.Presses(state) != 0 || !state.InputsDown.Snapshot().SequenceEqual(new[]{ Other, Primary }) ||
                !state.InputsPressed.Snapshot().SequenceEqual(new[]{ Other, Primary }) || !state.InputsUp.Snapshot().SequenceEqual(new[]{ Other, Primary }))
                throw new Exception("A Combat hotkey reached the Harvest hotbar or swallowed a non-item action.");
            filter.Restore(state);
            if (!state.InputsDown.Snapshot().SequenceEqual(keys) || !state.InputsPressed.Snapshot().SequenceEqual(keys) ||
                !state.InputsUp.Snapshot().SequenceEqual(keys)) throw new Exception("Hotbar filter did not restore input order.");
            state.InputsDown = default;
            if (CombatBarInputs.Presses(state) != 0) throw new Exception("Holding or releasing a slot repeated item use.");
        }
        Console.WriteLine("Passed all eight Combat hotbar actions, duplicate edges, hold/release and native input restoration.");
        var source = new[] { Primary, ButtonInputAction.WeaponSkill1, Other, ButtonInputAction.WeaponSkill2,
            ButtonInputAction.UltimateSpell, ButtonInputAction.OffensiveSpell, ButtonInputAction.DefensiveSpell, ButtonInputAction.WeaponSkill1 };
        var harvestInputs = new InputState { InputsDown = new(source.Length, source), InputsPressed = new(source.Length, source), InputsUp = new(source.Length, source) };
        var harvestFilter = new HarvestInputFilter();
        harvestFilter.Apply(harvestInputs);
        var allowed = new[] { Primary, Other, ButtonInputAction.OffensiveSpell };
        var uiSlots = new[] { "Primary", "WeaponSkill1", "WeaponSkill2", "Travel", "Spell1", "Spell2", "Ultimate" };
        var marked = uiSlots.Where(s => HarvestInputFilter.BlocksBarEntry("AbilityBarEntry_" + s, null));
        if (!marked.SequenceEqual(new[] { "WeaponSkill1", "WeaponSkill2", "Spell2", "Ultimate" }) ||
            HarvestInputFilter.BlocksBarEntry("AbilityBarEntry_Travel", ButtonInputAction.UltimateSpell) ||
            !HarvestInputFilter.BlocksBarEntry("other", ButtonInputAction.DefensiveSpell) ||
            HarvestInputFilter.BlocksBarEntry("other", null)) throw new Exception("Harvest HUD marked the wrong slots.");
        if (!harvestInputs.InputsDown.Snapshot().SequenceEqual(allowed) || !harvestInputs.InputsPressed.Snapshot().SequenceEqual(allowed) ||
            !harvestInputs.InputsUp.Snapshot().SequenceEqual(source)) throw new Exception("Harvest inputs or releases changed unexpectedly.");
        harvestFilter.Restore(harvestInputs);
        if (!harvestInputs.InputsDown.Snapshot().SequenceEqual(source) || !harvestInputs.InputsPressed.Snapshot().SequenceEqual(source))
            throw new Exception("Harvest filter did not restore the original mapper inputs.");
        // Physical Ability4 and RMB may press, stay held, and release on different frames.
        foreach (var signal in Enum.GetValues<PrimaryButton>())
        for (int raw = 0; raw < 8; raw++)
        {
            var state = new InputState {
                InputsDown = List((raw & 1) != 0), InputsPressed = List((raw & 2) != 0), InputsUp = List((raw & 4) != 0)
            };
            var originals = Snapshot(state);
            if (NativeSlotInputs.HasAction(state) != (raw != 0)) throw new Exception("Detection failed");
            for (int mapper = 0; mapper < 2; mapper++)
            {
                var edits = new NativeSlotInputs();
                if (!edits.Apply(state, signal)) throw new Exception("Unexpected full list");
                Verify(state.InputsDown, signal == PrimaryButton.Down);
                Verify(state.InputsPressed, signal is PrimaryButton.Down or PrimaryButton.Held);
                Verify(state.InputsUp, signal == PrimaryButton.Up);
                edits.Restore(state);
                if (Snapshot(state) != originals) throw new Exception("Original bindings or ordering changed");
            }
        }
        var full = new InputState { InputsDown = new(1, Other), InputsPressed = List(true), InputsUp = List(true) };
        var before = Snapshot(full);
        var limited = new NativeSlotInputs();
        if (limited.Apply(full, PrimaryButton.Down) || NativeSlotInputs.HasAction(full)) throw new Exception("Partial press leaked");
        limited.Restore(full);
        if (Snapshot(full) != before) throw new Exception("Full list restore failed");
        Console.WriteLine("Passed 32 physical-slot/RMB combinations through both mappers, duplicate bindings, full lists and exact restoration.");
        CheckCombatBar();
    }

    private static void CheckCombatBar()
    {
        var native = Enum.GetValues<ButtonInputAction>().Where(button => button != Slot).ToArray();
        int cases = 0;
        // All subsets include Space alone, E alone and Space+E. Offset the masks
        // across down, held and up so that copying into the wrong list is visible.
        int combinations = 1 << native.Length;
        for (int mask = 0; mask < combinations; mask++)
        foreach (var signal in Enum.GetValues<PrimaryButton>())
        foreach (bool nativeSlotBound in new[] { false, true })
        {
            ButtonInputAction[] Select(int bits) => native.Where((_, i) => (bits & (1 << i)) != 0).ToArray();
            var down = Select(mask);
            var held = Select((mask + 1) % combinations);
            var up = Select((mask + 2) % combinations);
            NativeList<ButtonInputAction> Make(ButtonInputAction[] buttons) =>
                new(12, nativeSlotBound ? buttons.Append(Slot).ToArray() : buttons);
            var state = new InputState { InputsDown = Make(down), InputsPressed = Make(held), InputsUp = Make(up) };
            string original = Snapshot(state);
            for (int mapper = 0; mapper < 2; mapper++)
            {
                var edits = new NativeSlotInputs();
                if (!edits.Apply(state, signal) || !Matches(state.InputsDown, down, signal == PrimaryButton.Down) ||
                    !Matches(state.InputsPressed, held, signal is PrimaryButton.Down or PrimaryButton.Held) ||
                    !Matches(state.InputsUp, up, signal == PrimaryButton.Up)) throw new Exception("Combat action crossed slots");
                edits.Restore(state);
                if (Snapshot(state) != original) throw new Exception("Native combat bar restore failed");
            }
            cases++;
        }
        Console.WriteLine($"Passed {cases} combat-bar input combinations across both mappers.");
    }

    private static bool Matches(NativeList<ButtonInputAction> list, ButtonInputAction[] expected, bool wantSlot)
    {
        var values = list.Snapshot();
        return values.Count(x => x == Slot) == (wantSlot ? 1 : 0) && values.Where(x => x != Slot).SequenceEqual(expected);
    }

    private static NativeList<ButtonInputAction> List(bool present) =>
        present ? new(8, Slot, Other, Slot, Primary, Slot) : new(8, Other, Primary);

    private static void Verify(NativeList<ButtonInputAction> values, bool wanted)
    {
        var result = values.Snapshot();
        if (result.Count(x => x == Slot) != (wanted ? 1 : 0) ||
            !result.Where(x => x != Slot).SequenceEqual(new[] { Other, Primary })) throw new Exception("Unexpected mapper inputs");
    }

    private static string Snapshot(InputState state) =>
        string.Join(" / ", new[] { state.InputsDown, state.InputsPressed, state.InputsUp }.Select(x => string.Join(",", x.Snapshot())));
}
