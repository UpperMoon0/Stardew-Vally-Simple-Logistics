using StardewValley;
using StardewValley.Objects;
using StardewValley.GameData.Machines;
using Machine = StardewValley.Object;

namespace NsTut.Automation;

internal static class Production
{
    public static void Run(Machine machine, Chest chest)
    {
        // Keg, preserves jar, mayonnaise machine, cheese press, loom, oil maker, furnace.
        if (machine.QualifiedItemId is not ("(BC)12" or "(BC)15" or "(BC)24" or "(BC)16"
            or "(BC)17" or "(BC)19" or "(BC)13"))
            return;

        if (machine.heldObject.Value is { } product)
        {
            if (!machine.readyForHarvest.Value)
                return;

            // addItem may transfer only part of a stack. Keep exactly the remainder.
            int before = product.Stack;
            var remainder = chest.addItem(product);
            int moved = before - (remainder?.Stack ?? 0);
            machine.heldObject.Value = (Machine?)remainder;
            if (remainder is null)
            {
                machine.readyForHarvest.Value = false;
                machine.showNextIndex.Value = false;
                machine.ResetParentSheetIndex();
            }
            if (moved > 0)
                MachineDataUtility.UpdateStats(machine.GetMachineData()?.StatsToIncrementWhenHarvested, product, moved);
            if (remainder is not null)
                return;
        }

        // The game's hopper logic handles recipes, fuel and ingredient consumption.
        if (!machine.readyForHarvest.Value && machine.MinutesUntilReady <= 0)
            machine.AttemptAutoLoad(chest.Items, Game1.player);
    }
}
