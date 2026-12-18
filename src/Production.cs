using StardewValley.Inventories;
using StardewValley;
using StardewValley.Objects;
using StardewValley.GameData.Machines;
using Placed = StardewValley.Object;

namespace NsTut.Automation;

internal static class Production
{
    private static bool Storage(Placed obj) => obj is Chest &&
        obj.QualifiedItemId is "(BC)130" or "(BC)232" or "(BC)BigChest" or "(BC)BigStoneChest";

    internal static bool Machine(Placed obj) => obj.QualifiedItemId is
        "(BC)12" or "(BC)15" or "(BC)24" or "(BC)16" or "(BC)17" or "(BC)19" or "(BC)13"
        or "(BC)211" or "(BC)114" or "(BC)20" or "(BC)163";

    public static bool Endpoint(Placed? obj) => obj != null && (Storage(obj) || Machine(obj));

    // The game's mutex covers both local and remote chest menus.
    internal static bool Busy(Placed obj) => obj is Chest chest && chest.GetMutex().IsLocked();

    public static bool CanSupply(Placed source)
    {
        if (Busy(source)) return false;
        if (source is not Chest chest)
            return source.readyForHarvest.Value && source.heldObject.Value != null;
        for (int i = 0; i < chest.Items.Count; i++)
            if (chest.Items[i] is { Stack: > 0 }) return true;
        return false;
    }

    internal static bool Idle(Placed machine) => Machine(machine) && machine.heldObject.Value is null
        && !machine.readyForHarvest.Value && machine.MinutesUntilReady <= 0;

    private static bool Allowed(Item item, Rule pull, Rule send) =>
        pull.Accepts(item.QualifiedItemId) && send.Accepts(item.QualifiedItemId);

    public static bool TryMove(Placed source, Placed target, Rule pull = default, Rule send = default)
    {
        if (ReferenceEquals(source, target) || Busy(source) || Busy(target)) return false;
        if (source is Chest input && Storage(input))
        {
            if (target is Chest output && Storage(output))
                return MoveOne(input, output, pull, send);
            if (!Idle(target)) return false;

            // Mirror the game's hopper for eligible primary inputs. Auxiliary fuel
            // still comes from this chest, never from the player's backpack.
            var previous = Placed.autoLoadFrom;
            try
            {
                if (!pull.HasFilter && !send.HasFilter)
                    return target.AttemptAutoLoad(input.Items, Game1.player);
                Placed.autoLoadFrom = input.Items;
                for (int i = 0; i < input.Items.Count; i++)
                {
                    var item = input.Items[i];
                    if (item is { Stack: > 0 } && Allowed(item, pull, send)
                        && target.performObjectDropInAction(item, false, Game1.player, false)) return true;
                }
                return false;
            }
            finally { Placed.autoLoadFrom = previous; }
        }

        if (!Machine(source) || !source.readyForHarvest.Value || source.heldObject.Value is not { } product
            || !Allowed(product, pull, send)) return false;
        int before = product.Stack;
        Placed? remainder;
        if (target is Chest destination && Storage(destination))
        {
            // A NetRef cannot have two parents. Stage the harvest and keep
            // the original attached to the machine until the chest accepts it.
            var copy = product.getOne();
            copy.Stack = before;
            int left = destination.addItem(copy)?.Stack ?? 0;
            if (left >= before) return false;
            if (left > 0) product.Stack = left;
            remainder = left > 0 ? product : null;
        }
        else if (Idle(target))
        {
            // Stage a copy so a failed recipe leaves the finished stack intact.
            // Only commit the amount actually consumed by the native machine.
            var copy = product.getOne();
            copy.Stack = before;
            var staging = new Inventory { copy };
            var previous = Placed.autoLoadFrom;
            try
            {
                target.AttemptAutoLoad(staging, Game1.player);
            }
            catch (Exception error)
            {
                // The loader can consume ingredients before throwing. The staging
                // inventory is authoritative even if the loader never returned.
                Placed.autoLoadFrom = previous;
                try { CommitStaged(source, product, before, staging); }
                catch (Exception cleanup) { error.Data["SimpleLogistics.Cleanup"] = cleanup; }
                throw;
            }
            finally { Placed.autoLoadFrom = previous; }
            return CommitStaged(source, product, before, staging);
        }
        else return false;

        return Complete(source, product, before, remainder);
    }

    internal const string Coal = "(O)382";

    // A furnace must see both ingredients in one hopper inventory. Never
    // attach live objects to a second NetRef or borrow from a farmer.
    public static bool TryFire(Chest chest, Placed kiln, Placed furnace, Rule pull, Rule receive)
    {
        if (Busy(chest) || furnace.QualifiedItemId != "(BC)13" || !Idle(furnace)
            || kiln.QualifiedItemId != "(BC)114" || !kiln.readyForHarvest.Value
            || kiln.heldObject.Value is not { QualifiedItemId: Coal, Stack: > 0 } coal) return false;

        for (int slot = 0; slot < chest.Items.Count; slot++)
        {
            if (chest.Items[slot] is not { Stack: > 0 } item || item.QualifiedItemId == Coal
                || !Allowed(item, pull, receive)) continue;
            var primary = item.getOne();
            int before = primary.Stack = item.Stack;
            var staged = new Inventory { primary, coal.getOne() };
            var previous = Placed.autoLoadFrom;
            bool accepted;
            int used = 0;
            bool burned = false;
            try
            {
                Placed.autoLoadFrom = staged;
                accepted = furnace.performObjectDropInAction(primary, false, Game1.player, false);
            }
            finally
            {
                Placed.autoLoadFrom = previous;
                // Vanilla can clear a slot or compact it. Account by ID even
                // when another mod throws after partial consumption.
                used = before;
                burned = true;
                foreach (var left in staged)
                {
                    if (left == null) continue;
                    if (left.QualifiedItemId == item.QualifiedItemId) used -= left.Stack;
                    if (left.QualifiedItemId == Coal && left.Stack > 0) burned = false;
                }
                if (used >= before) chest.Items.RemoveAt(slot);
                else if (used > 0) item.Stack -= used;
                if (burned)
                {
                    int count = coal.Stack;
                    if (count > 1) coal.Stack--;
                    Complete(kiln, coal, count, count > 1 ? coal : null);
                }
            }
            if (accepted || used > 0 || burned) return true;
        }
        return false;
    }

    private static bool CommitStaged(Placed source, Placed product, int before, Inventory staging)
    {
        int left = staging.Count == 0 ? 0 : staging[0]?.Stack ?? 0;
        if (left >= before) return false;
        if (left > 0) product.Stack = left;
        return Complete(source, product, before, left > 0 ? product : null);
    }

    private static bool Complete(Placed source, Placed product, int before, Placed? remainder)
    {
        int moved = before - (remainder?.Stack ?? 0);
        source.heldObject.Value = remainder;
        if (remainder is null)
        {
            if (source is WoodChipper chipper) chipper.depositedItem.Value = null;
            source.readyForHarvest.Value = false;
            source.showNextIndex.Value = false;
            source.ResetParentSheetIndex();
        }
        if (moved > 0)
            MachineDataUtility.UpdateStats(source.GetMachineData()?.StatsToIncrementWhenHarvested, product, moved);
        return moved > 0;
    }

    private static bool MoveOne(Chest source, Chest destination, Rule pull, Rule send)
    {
        for (int i = 0; i < source.Items.Count; i++)
        {
            var item = source.Items[i];
            if (item is null || item.Stack <= 0 || !Allowed(item, pull, send))
                continue;
            if (MoveSlot(source, destination, i)) return true;
            // Another eligible stack may still fit an existing destination stack.
        }
        return false;
    }

    internal static bool MoveSlot(Chest source, Chest destination, int i)
    {
        if (Busy(source) || Busy(destination)) return false;
        var item = source.Items[i];
        if (item.Stack > 1)
        {
            if (destination.addItem(item.getOne()) != null) return false;
            item.Stack--;
            return true;
        }

        // Preserve unique singletons. A full chest can only merge the item
        // into a stack, so failed probes needn't dirty the source inventory.
        // Chest.addItem compacts empty slots first. Inventory.Contains(null)
        // always returns false, even when a slot is vacant.
        bool detach = destination.Items.CountItemStacks() < destination.GetActualCapacity();
        if (detach) source.Items[i] = null!;
        try
        {
            if (destination.addItem(item) != null) return false;
            source.Items.RemoveAt(i);
            detach = false;
            return true;
        }
        finally
        {
            if (detach && !destination.Items.Contains(item)) source.Items[i] = item;
        }
    }
}
