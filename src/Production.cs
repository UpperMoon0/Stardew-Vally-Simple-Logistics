using StardewValley;
using StardewValley.Objects;
using StardewValley.GameData.Machines;
using Placed = StardewValley.Object;

namespace NsTut.Automation;

internal static class Production
{
    private static bool Storage(Placed obj) => obj is Chest &&
        obj.QualifiedItemId is "(BC)130" or "(BC)232" or "(BC)BigChest" or "(BC)BigStoneChest";

    private static bool Machine(Placed obj) => obj.QualifiedItemId is
        "(BC)12" or "(BC)15" or "(BC)24" or "(BC)16" or "(BC)17" or "(BC)19" or "(BC)13";

    public static void Transfer(Pipe pipe, Func<Side, Placed?> neighbor)
    {
        if (!pipe.Active || neighbor(pipe.Pull) is not { } source
            || neighbor(pipe.Output) is not { } target || ReferenceEquals(source, target))
            return;

        if (source is Chest input && Storage(input))
        {
            if (target is Chest output && Storage(output))
                MoveOne(input, output);
            else if (Machine(target) && target.heldObject.Value is null
                && !target.readyForHarvest.Value && target.MinutesUntilReady <= 0)
                target.AttemptAutoLoad(input.Items, Game1.player);
        }
        else if (Machine(source) && target is Chest destination && Storage(destination)
            && source.readyForHarvest.Value && source.heldObject.Value is { } product)
        {
            int before = product.Stack;
            var remainder = destination.addItem(product);
            int moved = before - (remainder?.Stack ?? 0);
            source.heldObject.Value = (Placed?)remainder;
            if (remainder is null)
            {
                source.readyForHarvest.Value = false;
                source.showNextIndex.Value = false;
                source.ResetParentSheetIndex();
            }
            if (moved > 0)
                MachineDataUtility.UpdateStats(source.GetMachineData()?.StatsToIncrementWhenHarvested, product, moved);
        }
    }

    private static void MoveOne(Chest source, Chest destination)
    {
        for (int i = 0; i < source.Items.Count; i++)
        {
            var item = source.Items[i];
            if (item is null || item.Stack <= 0)
                continue;
            // Preserve the actual item for singletons with unique state.
            var transfer = item.Stack == 1 ? item : item.getOne();
            if (destination.addItem(transfer) is null)
            {
                if (ReferenceEquals(item, transfer))
                    source.Items.RemoveAt(i);
                else
                    item.Stack--;
            }
            return;
        }
    }
}
