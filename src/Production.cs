using StardewValley.Inventories;
using StardewValley;
using StardewValley.Objects;
using StardewValley.GameData.Machines;
using Placed = StardewValley.Object;

namespace NsTut.Automation;

internal static class Production
{
    internal static bool Storage(Placed obj) => obj is Chest chest && (chest.fridge.Value ||
        obj.QualifiedItemId is "(BC)130" or "(BC)232" or "(BC)BigChest" or "(BC)BigStoneChest"
            or "(BC)216" or "(BC)256" or "(BC)275");

    internal static bool Shipping(Placed obj) => obj is FarmPort { Shipping: true } or Chest { QualifiedItemId: "(BC)248" };
    internal static bool Grabber(Placed obj) => obj.QualifiedItemId == "(BC)165";
    internal static bool Machine(Placed obj) => obj is CrabPot or FarmPort || Grabber(obj)
        || obj is not Chest && (obj.IsTapper() || obj.GetMachineData() != null);

    public static bool Endpoint(Placed? obj) => obj != null && (Storage(obj) || Shipping(obj) || Machine(obj));

    internal static bool CanPull(Placed obj) => !Shipping(obj)
        && obj.QualifiedItemId is not ("(BC)101" or "(BC)254" or "(BC)156")
        && (obj is Chest or FarmPort or CrabPot || obj.GetMachineData()?.IsIncubator != true);

    internal static bool CanLoad(Placed obj) => AcceptsInput(obj, previousRecipeOnly: false);

    private static bool AcceptsInput(Placed obj, bool previousRecipeOnly)
    {
        if (obj is FarmPort port) return !port.Pond;
        if (obj is Chest or CrabPot) return true;
        if (Grabber(obj) || obj.IsTapper()) return false;
        if (obj.GetMachineData()?.OutputRules is not { } rules) return false;
        var input = previousRecipeOnly ? obj.lastInputItem.Value : null;
        if (previousRecipeOnly && (input == null || string.IsNullOrEmpty(obj.lastOutputRuleId.Value))) return false;
        foreach (var rule in rules)
        {
            if (rule.Triggers == null || (previousRecipeOnly && rule.Id != obj.lastOutputRuleId.Value)) continue;
            foreach (var trigger in rule.Triggers)
            {
                if ((trigger.Trigger & MachineOutputTrigger.ItemPlacedInMachine) == 0) continue;
                if (input == null) return true;
                if (!string.IsNullOrEmpty(trigger.RequiredItemId) && trigger.RequiredItemId != input.QualifiedItemId
                    && trigger.RequiredItemId != input.ItemId) continue;
                if (trigger.RequiredTags is not { Count: > 0 } tags
                    || ItemContextTagManager.DoAllTagsMatch(tags, input.GetContextTags())) return true;
            }
        }
        return false;
    }

    internal static bool Enabled(Placed obj, Rule receive) => CanLoad(obj)
        && (!(Shipping(obj) || obj.QualifiedItemId is "(BC)265" or "(BC)Anvil")
            || receive.HasFilter && !receive.Exclude);

    internal static bool Busy(Placed obj) => obj is FarmPort port ? port.Locked
        : obj is Chest chest ? chest.GetMutex().IsLocked()
        : Grabber(obj) && (obj.heldObject.Value is not Chest bin || bin.GetMutex().IsLocked() || NativeStation.MenuOpen(bin));

    internal static Chest? InventoryOf(Placed source) => source is FarmPort port ? port.Output
        : Grabber(source) ? source.heldObject.Value as Chest : Storage(source) ? (Chest)source : null;
    internal static Placed? Product(Placed source) => source is FarmPort port ? port.Catch
        : source.readyForHarvest.Value && !Grabber(source) ? NativeStation.Harvest(source) : null;

    internal static void RefreshGrabber(Placed source)
    {
        if (Grabber(source) && InventoryOf(source) is { } bin && bin.Items.CountItemStacks() == 0)
            source.showNextIndex.Value = false;
    }

    public static bool CanSupply(Placed source)
    {
        if (!CanPull(source) || Busy(source)) return false;
        if (InventoryOf(source) is not { } chest)
            return source is FarmPort port ? port.Catch != null : source.readyForHarvest.Value && source.heldObject.Value != null;
        var inventory = chest.GetItemsForPlayer();
        for (int i = 0; i < inventory.Count; i++)
            if (inventory[i] is { Stack: > 0 }) return true;
        return false;
    }

    internal static bool Idle(Placed machine)
    {
        if (machine is CrabPot or FarmPort or Chest || machine.heldObject.Value != null
            || machine.readyForHarvest.Value) return false;
        if (machine.MinutesUntilReady <= 0) return CanLoad(machine);

        // Native input recipes hold their product (or egg) throughout processing.
        // An empty, inactive machine can retain the previous recipe's timer. Only
        // admit a new attempt for a known input rule. The native loader owns the
        // replacement timer, so a rejected batch leaves the saved state untouched.
        return !machine.showNextIndex.Value && machine is not WoodChipper { depositedItem.Value: not null }
            && AcceptsInput(machine, previousRecipeOnly: true);
    }

    private static bool Allowed(Item item, Rule pull, Rule send) =>
        pull.Accepts(item.QualifiedItemId) && send.Accepts(item.QualifiedItemId);

    public static bool TryMove(Placed source, Placed target, Rule pull = default, Rule send = default)
    {
        if (ReferenceEquals(source, target) || Busy(source) || Busy(target) || !CanPull(source) || !Enabled(target, send)) return false;
        try { return Move(source, target, pull, send); }
        finally { RefreshGrabber(source); }
    }

    private static bool Move(Placed source, Placed target, Rule pull, Rule send)
    {
        if (target is Chest mini && Shipping(mini))
            return TransferOne(source, item => item is Placed { Stack: > 0 } obj && obj.canBeShipped()
                && Allowed(obj, pull, send) && mini.addItem(obj.getOne()) == null);
        if (target is FarmPort building) return Deposit(source, building, pull, send);
        if (target is CrabPot pot) return Bait(source, pot, pull, send);
        if (InventoryOf(source) is { } input)
        {
            if (target is Chest output && Storage(output))
                return MoveOne(input, output, pull, send);
            if (!Idle(target)) return false;

            // Mirror the game's hopper for eligible primary inputs. Auxiliary fuel
            // still comes from this chest, never from the player's backpack.
            var inventory = input.GetItemsForPlayer();
            var previous = Placed.autoLoadFrom;
            try
            {
                if (!pull.HasFilter && !send.HasFilter)
                    return target.AttemptAutoLoad(inventory, Game1.player);
                Placed.autoLoadFrom = inventory;
                for (int i = 0; i < inventory.Count; i++)
                {
                    var item = inventory[i];
                    if (item is { Stack: > 0 } && Allowed(item, pull, send)
                        && target.performObjectDropInAction(item, false, Game1.player, false)) return true;
                }
                return false;
            }
            finally { Placed.autoLoadFrom = previous; }
        }

        if (!Machine(source) || Product(source) is not { } product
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

    private static bool Deposit(Placed source, FarmPort target, Rule pull, Rule send)
    {
        bool Insert(Item? item) => item is Placed { Stack: > 0 } obj && Allowed(item, pull, send) && target.Deposit(obj, send);
        return TransferOne(source, Insert);
    }

    // Vanilla bait insertion assigns the acting farmer as the owner. Preserve
    // the existing owner and their Luremaster profession on world transfers.
    private static bool Bait(Placed source, CrabPot pot, Rule pull, Rule send)
    {
        if (pot.heldObject.Value != null || pot.readyForHarvest.Value || !pot.NeedsBait(Game1.MasterPlayer))
            return false;
        bool Insert(Item? item)
        {
            if (item is not Placed { Category: -21, Stack: > 0 } bait || !Allowed(bait, pull, send)) return false;
            pot.bait.Value = (Placed)bait.getOne();
            pot.tileIndexToShow = 713;
            return true;
        }
        return TransferOne(source, Insert);
    }

    private static bool TransferOne(Placed source, Func<Item?,bool> insert)
    {
        if (InventoryOf(source) is { } chest)
        {
            var inventory = chest.GetItemsForPlayer();
            for (int i = 0; i < inventory.Count; i++)
            {
                var item = inventory[i];
                if (!insert(item)) continue;
                if (item.Stack == 1) inventory.RemoveAt(i);
                else item.Stack--;
                return true;
            }
            return false;
        }
        if (!Machine(source) || Product(source) is not { } product
            || !insert(product)) return false;
        int before = product.Stack;
        if (before > 1) product.Stack--;
        return Complete(source, product, before, before > 1 ? product : null);
    }

    internal readonly record struct Supply(Placed Source, Item Item, int Route);

    // Copies can be combined only when Stardew considers the two stacks
    // interchangeable. Keep the original slot and route for every contribution.
    private sealed class Batch
    {
        public readonly Inventory Items = new();
        private readonly List<(Supply Supply, Item Copy, int Before)> parts = new();
        private readonly Dictionary<string, List<Item>> stacks = new();
        private readonly HashSet<Item> seen = new(ReferenceEqualityComparer.Instance);

        private readonly Dictionary<Item,int> staged = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<Item,Item> privateFuel = new(ReferenceEqualityComparer.Instance);

        public void Add(Supply supply)
        {
            var item = supply.Item;
            if (!seen.Add(item)) return;
            if (!stacks.TryGetValue(item.QualifiedItemId, out var candidates))
                stacks[item.QualifiedItemId] = candidates = new();
            var copy = candidates.Find(c => c.canStackWith(item));
            if (copy == null)
            {
                copy = item.getOne();
                copy.Stack = Math.Min(item.Stack, copy.maximumStackSize());
                Items.Add(copy);
                candidates.Add(copy);
            }
            else copy.Stack += Math.Min(item.Stack, Math.Max(0, copy.maximumStackSize() - copy.Stack));
            // Only the delta of the actual staged stack can be consumed. The
            // original sources may greatly exceed one native stack.
            staged[copy] = copy.Stack;
            parts.Add((supply, copy, item.Stack));
        }

        // Vanilla lets a chest provide fuel for its own primary even when
        // only the primary passes its filter. Never extend that exception
        // to a chest which contributes no matching primary.
        public Batch? WithLocalFuel(Item primary, Placed target, List<Supply> supplies)
        {
            var costs = target.GetMachineData()?.AdditionalConsumedItems;
            if (costs == null || costs.Count == 0) return null;
            Batch? local = null;
            var visited = new HashSet<Chest>(ReferenceEqualityComparer.Instance);
            int? budget = null;
            bool complete = false;
            foreach (var part in parts)
            {
                if (!ReferenceEquals(part.Copy, primary) || part.Supply.Source is not Chest chest
                    || !visited.Add(chest)) continue;
                bool reserved = false;
                foreach (var item in chest.GetItemsForPlayer())
                {
                    if (item is not { Stack: > 0 } || item.QualifiedItemId == primary.QualifiedItemId
                        || !costs.Any(c => c.ItemId == item.QualifiedItemId || c.ItemId == item.ItemId)) continue;
                    bool filtered = !seen.Contains(item);
                    if (filtered && !reserved)
                    {
                        budget ??= NativeStation.PrimaryCost(target, primary, Items, out complete);
                        if (budget <= 0) continue;
                        budget--;
                        reserved = true;
                    }
                    if (local == null)
                    {
                        local = new Batch();
                        foreach (var candidate in parts)
                            if (ReferenceEquals(candidate.Copy, primary)) local.Add(candidate.Supply);
                    }
                    if (filtered) local.privateFuel[item] = part.Supply.Item;
                    int route = part.Supply.Route;
                    foreach (var allowed in supplies)
                        if (ReferenceEquals(allowed.Item, item)) { route = allowed.Route; break; }
                    local.Add(new(chest, item, route));
                }
            }
            if (local == null) return null;
            foreach (var supply in supplies)
            {
                // When the selected stack already satisfies a native trigger,
                // don't expose competing grades of its item ID to a custom
                // loader using that stack's private fuel. The selected copy's
                // contributors are already staged; unrelated permitted inputs
                // remain available, and the original batch stays untouched.
                if (complete && local.privateFuel.Count > 0 && supply.Item.QualifiedItemId == primary.QualifiedItemId) continue;
                local.Add(supply);
            }
            return local;
        }

        public void Commit(Dictionary<int,string> used)
        {
            foreach (var item in Items)
                if (item != null && staged.TryGetValue(item, out int count))
                    staged[item] = Math.Max(0, count - item.Stack);

            // Fuel is staged after the primary. Debit each consumed private
            // fuel's owner at least one primary, then honor source priority.
            var reserve = new HashSet<Item>(ReferenceEqualityComparer.Instance);
            var debit = new int[parts.Count];
            for (int i = 0; i < parts.Count; i++)
            {
                var (supply, copy, count) = parts[i];
                if (privateFuel.Count > 0 && ReferenceEquals(copy, parts[0].Copy)) continue;
                debit[i] = Math.Min(staged[copy], count);
                staged[copy] -= debit[i];
                if (debit[i] > 0 && privateFuel.TryGetValue(supply.Item, out var owner)) reserve.Add(owner);
            }
            if (privateFuel.Count > 0)
            {
                var primary = parts[0].Copy;
                int amount = staged[primary];
                for (int i = 0; i < parts.Count && amount > 0; i++)
                    if (reserve.Contains(parts[i].Supply.Item)) { debit[i]++; amount--; }
                for (int i = 0; i < parts.Count && amount > 0; i++)
                {
                    if (!ReferenceEquals(parts[i].Copy, primary)) continue;
                    int take = Math.Min(amount, parts[i].Before - debit[i]);
                    debit[i] += take;
                    amount -= take;
                }
            }
            Exception? failure = null;
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                var (supply, _, count) = parts[i];
                int left = count - debit[i];
                if (left == count) continue;
                used[supply.Route] = supply.Item.QualifiedItemId;
                if (left > 0) supply.Item.Stack = left;
                if (supply.Source is Chest chest)
                {
                    // Route alternatives may enumerate different slots of one
                    // chest out of order. Never remove a shifted neighbour.
                    if (left != 0) continue;
                    var inventory = chest.GetItemsForPlayer();
                    for (int slot = 0; slot < inventory.Count; slot++)
                        if (ReferenceEquals(inventory[slot], supply.Item))
                        {
                            inventory.RemoveAt(slot);
                            break;
                        }
                }
                else
                {
                    var product = (Placed)supply.Item;
                    try { Complete(supply.Source, product, count, left > 0 ? product : null); }
                    catch (Exception error) { failure ??= error; }
                }
            }
            if (failure != null) throw failure;
        }
    }

    internal static void LoadTogether(Placed target, List<Supply> supplies, Dictionary<int,string> used)
    {
        if (supplies.Count < 2 || !Idle(target)) return;
        var batch = new Batch();
        foreach (var supply in supplies) batch.Add(supply);
        var previous = Placed.autoLoadFrom;
        Batch attempted = batch;
        try
        {
            for (int i = 0; i < batch.Items.Count; i++)
            {
                if (batch.Items[i] is not { Stack: > 0 } item) continue;
                var local = batch.WithLocalFuel(item, target, supplies);
                attempted = local ?? batch;
                Placed.autoLoadFrom = attempted.Items;
                var primary = local == null ? item : local.Items[0];
                if (target.performObjectDropInAction(primary, false, Game1.player, false)) break;
            }
        }
        finally
        {
            Placed.autoLoadFrom = previous;
            attempted.Commit(used);
        }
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
        if (source is FarmPort port)
        {
            if (remainder == null) port.Collected();
            return moved > 0;
        }
        // A fresh collection projection must not be generated again from
        // the original recipe after part of its output has already left.
        if (remainder != null && !ReferenceEquals(source.heldObject.Value, product))
            source.lastOutputRuleId.Value = null;
        source.heldObject.Value = remainder;
        if (remainder is null)
        {
            if (source is WoodChipper chipper) chipper.depositedItem.Value = null;
            source.readyForHarvest.Value = false;
            source.showNextIndex.Value = false;
            // Final delivery proves this batch ended even if a previous partial
            // delivery retired the rule ID. Native restart may set a fresh timer.
            if (source.MinutesUntilReady > 0 && source is not CrabPot && CanLoad(source))
                source.MinutesUntilReady = 0;
            if (source is CrabPot pot)
            {
                pot.bait.Value = null;
                pot.tileIndexToShow = 710;
                pot.shakeTimer = 0;
                pot.lidFlapping = false;
            }
            else
            {
                source.ResetParentSheetIndex();
                NativeStation.Restart(source, product);
                FarmPort.RestartTapper(source, product);
            }
        }
        if (moved > 0 && source is not CrabPot)
            MachineDataUtility.UpdateStats(source.GetMachineData()?.StatsToIncrementWhenHarvested, product, moved);
        return moved > 0;
    }

    private static bool MoveOne(Chest source, Chest destination, Rule pull, Rule send)
    {
        var inventory = source.GetItemsForPlayer();
        for (int i = 0; i < inventory.Count; i++)
        {
            var item = inventory[i];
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
        var inventory = source.GetItemsForPlayer();
        var output = destination.GetItemsForPlayer();
        if (ReferenceEquals(inventory, output)) return false;
        var item = inventory[i];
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
        bool detach = output.CountItemStacks() < destination.GetActualCapacity();
        if (detach) inventory[i] = null!;
        try
        {
            if (destination.addItem(item) != null) return false;
            inventory.RemoveAt(i);
            detach = false;
            return true;
        }
        finally
        {
            if (detach && !output.Contains(item)) inventory[i] = item;
        }
    }
}
