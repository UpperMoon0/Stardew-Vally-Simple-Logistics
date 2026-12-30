using StardewValley;
using StardewValley.GameData.Machines;
using StardewValley.Menus;
using StardewValley.Objects;
using Placed = StardewValley.Object;

namespace NsTut.Automation;

internal static class NativeStation
{
    internal static bool MenuOpen(Chest bin) => Game1.activeClickableMenu is ItemGrabMenu menu
        && ReferenceEquals(menu.ItemsToGrabMenu?.actualInventory, bin.Items);

    // Bee houses resolve nearby flowers at collection. Preview without replacing
    // the stored stack, so rejected filters and full chests leave it intact.
    internal static Placed? Harvest(Placed machine)
    {
        var original = machine.heldObject.Value;
        if (original == null || machine.lastOutputRuleId.Value is not { } id
            || machine.GetMachineData() is not { } data || machine.Location == null) return original;
        var rule = data.OutputRules?.FirstOrDefault(r => r.Id == id);
        if (rule?.RecalculateOnCollect != true) return original;
        var input = machine.lastInputItem.Value;
        var output = MachineDataUtility.GetOutputData(machine, data, rule, input, Game1.player, machine.Location);
        if (MachineDataUtility.GetOutputItem(machine, output, input, Game1.player, true, out _) is not Placed projected || ReferenceEquals(projected, original))
            return original;
        // Match Object.OutputMachine's heldObjectOnly collection path, while
        // keeping rejected routes non-mutating.
        projected.FixQuality();
        projected.FixStackSize();
        return projected;
    }

    internal static int PrimaryCost(Placed machine, Item item, IEnumerable<Item> staged, out bool complete)
    {
        complete = false;
        if (machine.GetMachineData() is not { } data) return 0;
        complete = MachineDataUtility.TryGetMachineOutputRule(machine, data,
            MachineOutputTrigger.ItemPlacedInMachine, item, Game1.player, machine.Location,
            out _, out var trigger, out _, out var shortTrigger);
        var matched = complete ? trigger : shortTrigger;
        if (matched is null || matched.RequiredCount <= 0) return 0;
        // Native selection or a count-error diagnostic is not proof of the
        // recipe a custom loader will consume (a diagnostic can also prefer a
        // later rule with InvalidCountMessage). Bound every private-fuel
        // attempt by all potentially applicable thresholds for this item ID.
        // Ignore tags/conditions deliberately: that can only reduce private
        // sponsorship when several rules might apply.
        int minimum = matched.RequiredCount;
        if (data.OutputRules != null)
            foreach (var rule in data.OutputRules)
            {
                if (rule.Triggers == null) continue;
                foreach (var candidate in rule.Triggers)
                    if ((candidate.Trigger & MachineOutputTrigger.ItemPlacedInMachine) != 0
                        && (string.IsNullOrEmpty(candidate.RequiredItemId) || string.Equals(candidate.RequiredItemId, item.QualifiedItemId, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(candidate.RequiredItemId, item.ItemId, StringComparison.OrdinalIgnoreCase))) minimum = Math.Min(minimum, candidate.RequiredCount);
            }
        if (minimum <= 0) return 0;
        if (complete) return minimum;
        var matching = staged.Where(candidate => candidate is { Stack: > 0 } && candidate.QualifiedItemId == item.QualifiedItemId).ToArray();
        // A custom loader may prefer a different complete stack and never
        // debit this private fuel owner's primary. Only offer the fallback
        // when all matching stacks are short, so pooling is necessary.
        if (matching.Any(candidate => candidate.Stack >= minimum)
            || matching.Sum(candidate => (long)candidate.Stack) < minimum) return 0;
        // A custom machine can prefer a different mixture of grades. Only
        // sponsor as many private owners as this staged grade must contribute.
        long other = matching.Where(candidate => !ReferenceEquals(candidate, item)).Sum(candidate => (long)candidate.Stack);
        return (int)Math.Max(0, minimum - other);
    }
    internal static void Restart(Placed machine, Placed product)
    {
        if (machine.Location is not { } location || machine.GetMachineData() is not { } data) return;
        if (MachineDataUtility.TryGetMachineOutputRule(machine, data, MachineOutputTrigger.OutputCollected,
            product.getOne(), Game1.player, location, out var rule, out _, out _, out _))
            machine.OutputMachine(data, rule, machine.lastInputItem.Value, Game1.player, location, probe: false);
    }
}
