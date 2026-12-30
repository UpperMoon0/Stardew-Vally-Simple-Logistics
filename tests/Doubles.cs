using StardewValley.Inventories;
// Only simulate the operations needed to verify transfer and reload decisions.
namespace StardewValley
{
    internal class Field<T> { public T Value = default!; }
    internal class Item { public string QualifiedItemId = ""; public string ItemId => QualifiedItemId.Split(')').Last(); public int Stack, Quality; public int maximumStackSize() => 999; public bool canStackWith(Item other) => other.QualifiedItemId == QualifiedItemId && Quality == other.Quality; public Item getOne() => new Object { Category = (this as Object)?.Category ?? 0, Stack = 1, Quality = Quality, QualifiedItemId = QualifiedItemId }; }
    internal static class ItemContextTagManager
    {
        public static bool DoAllTagsMatch(List<string> tags, HashSet<string> actual) => tags.All(actual.Contains);
    }
    internal class Object : Item
    {
        public HashSet<string> GetContextTags() => new();
        public static Inventory? autoLoadFrom;
        public Field<string?> lastOutputRuleId = new();
        public Field<Object?> heldObject = new(), lastInputItem = new();
        public Field<bool> readyForHarvest = new(), showNextIndex = new();
        public int Category, MinutesUntilReady, Loads;
        public bool canBeShipped() => Category != -999;
        public bool IsTapper() => QualifiedItemId is "(BC)105" or "(BC)264";
        public bool Reset;
        public void ResetParentSheetIndex() => Reset = true;
        public bool LoadSucceeds;
        public int Cost = 1, Fuel, DiagnosticCost, DescriptorCost;
        public bool PoolGrades, PreferHighGrades, AppendEmptyOnReject;
        public bool ThrowOnLoad, ThrowAfterConsumption;
        public string? Loaded;
        public bool AttemptAutoLoad(Inventory items, object farmer)
        {
            Loads++;
            autoLoadFrom = items;
            if (ThrowOnLoad) throw new InvalidOperationException("loader");
            return items.Count > 0 && Load(items, items[0]);
        }
        public bool performObjectDropInAction(Item item, bool probe, object farmer, bool show)
            => Load(autoLoadFrom!, item);

        private bool Load(Inventory items, Item item)
        {
            var primary = PoolGrades ? items.Where(i => i is { Stack: > 0 } && i.QualifiedItemId == item.QualifiedItemId).ToArray() : new[] { item };
            if (PoolGrades && (PreferHighGrades ? primary.OrderByDescending(i => i.Quality) : primary.AsEnumerable()).FirstOrDefault(i => i.Stack >= Cost) is { } complete) primary = new[] { complete };
            else if (PoolGrades && PreferHighGrades) primary = primary.OrderByDescending(i => i.Quality).ToArray();
            if (!LoadSucceeds || primary.Sum(i => i.Stack) < Cost || (Fuel > 0 && item.QualifiedItemId == "(O)382"))
            {
                if (AppendEmptyOnReject && item.QualifiedItemId == "(O)388") items.Add(null!);
                return false;
            }
            var coal = items.FirstOrDefault(i => i != item && i is { Stack: > 0 } && i.QualifiedItemId == "(O)382");
            if (Fuel > 0 && (coal == null || coal.Stack < Fuel)) return false;
            Loaded = item.QualifiedItemId;
            int remaining = Cost;
            foreach (var source in primary)
            {
                int take = Math.Min(source.Stack, remaining);
                source.Stack -= take;
                if (source.Stack == 0) items.Remove(source);
                remaining -= take;
                if (remaining == 0) break;
            }
            if (Fuel > 0 && (coal!.Stack -= Fuel) == 0) items.Remove(coal);
            if (ThrowAfterConsumption) throw new InvalidOperationException("after consumption");
            return true;
        }
        public Data? GetMachineData() => !QualifiedItemId.StartsWith("(BC)") || this is Objects.Chest ? null
            : new() { IsIncubator = ItemId is "101" or "254", OutputRules = ItemId is "154" or "DeluxeWormBin" or "10" or "117" or "246" or "231" or "9" or "280" or "127" or "160" or "128" or "MushroomLog" ? null : new[] { new TriggerRule
            {
                Id = ItemId == "13" ? "Default_CopperOre" : "Default",
                RequiredItemId = ItemId switch { "13" => "(O)378", "114" => "(O)388", _ => null }
            } }, AdditionalConsumedItems = Fuel > 0 ? new() { new CostData() } : null };
    }
    internal class CostData { public string ItemId => "382"; }
    internal class TriggerRule
    {
        public string Id = "";
        public string? RequiredItemId;
        public List<string>? RequiredTags => null;
        public TriggerRule[] Triggers => new[] { this };
        public GameData.Machines.MachineOutputTrigger Trigger => GameData.Machines.MachineOutputTrigger.ItemPlacedInMachine;
    }
    internal class Data { public bool IsIncubator; public TriggerRule[]? OutputRules; public List<CostData>? AdditionalConsumedItems; public object StatsToIncrementWhenHarvested => new(); }
    internal static partial class Game1 { public static object player => new(); public static object MasterPlayer => player; }
}

namespace StardewValley.GameData.Machines
{
    internal enum MachineOutputTrigger { ItemPlacedInMachine = 1 }
    internal static class MachineDataUtility
    {
        public static int Count;
        public static void UpdateStats(object? stats, Item item, int amount) => Count += amount;
    }
}

namespace StardewValley.Objects
{
    internal class CrabPot : Object
    {
        public Field<Object?> bait = new();
        public bool lidFlapping, Luremaster;
        public int tileIndexToShow, shakeTimer;
        public bool NeedsBait(object player) => !Luremaster && bait.Value == null;
    }
    internal class WoodChipper : Object { public Field<Object?> depositedItem = new(); }
    internal class Chest : Object
    {
        public Field<bool> fridge = new();
        public Inventory GetItemsForPlayer() => Items;
        public int GetActualCapacity() => 36;
        public bool Locked;
        public Chest GetMutex() => this;
        public bool IsLocked() => Locked;
        public int Space, Stored;
        public string? Received, Reject;
        public Item? Last;
        public Action<Item>? BeforeAdd;
        public Inventory Items = new();
        public Item? addItem(Item item)
        {
            BeforeAdd?.Invoke(item);
            if (Reject != null && item.QualifiedItemId == Reject) return item;
            Last = item;
            int amount = Math.Min(Space - Stored, item.Stack);
            if (amount > 0) Received = item.QualifiedItemId;
            Stored += amount;
            if (amount == item.Stack)
                return null;
            item.Stack -= amount;
            return item;
        }
    }
}

namespace StardewValley.Inventories { internal sealed class Inventory : List<StardewValley.Item>
    {
        public new bool Contains(StardewValley.Item item) => item != null && base.Contains(item);
        public int CountItemStacks() => this.Count(item => item != null);
    } }

namespace NsTut.Automation
{
    internal static class NativeStation
    {
        public static bool MenuOpen(StardewValley.Objects.Chest chest) => false;
        public static StardewValley.Object? Harvest(StardewValley.Object obj) =>
            obj.lastOutputRuleId.Value == "Recalculate" ? new StardewValley.Object { Stack = 2, QualifiedItemId = "(O)184" } : obj.heldObject.Value;
        public static int PrimaryCost(StardewValley.Object machine, StardewValley.Item item, IEnumerable<StardewValley.Item> staged, out bool complete)
        {
            int descriptor = machine.DescriptorCost > 0 ? machine.DescriptorCost : machine.Cost;
            complete = item.Stack >= descriptor;
            if (complete) return Math.Min(descriptor,machine.Cost);
            var matching = staged.Where(candidate => candidate is { Stack: > 0 } && candidate.QualifiedItemId == item.QualifiedItemId).ToArray();
            int diagnostic = machine.DiagnosticCost > 0 ? Math.Min(machine.DiagnosticCost,machine.Cost) : machine.Cost;
            if (matching.Any(candidate => candidate.Stack >= diagnostic) || matching.Sum(candidate => (long)candidate.Stack) < diagnostic) return 0;
            return (int)Math.Max(0,diagnostic - matching.Where(candidate => !ReferenceEquals(candidate,item)).Sum(candidate => (long)candidate.Stack));
        }
        public static int Restarts;
        public static void Restart(StardewValley.Object obj, StardewValley.Object product) => Restarts++;
    }
    internal sealed class FarmPort : StardewValley.Object
    {
        public Microsoft.Xna.Framework.Vector2 Anchor { get; init; }
        public StardewValley.Objects.Chest? Output { get; init; }
        public StardewValley.Object? Catch { get; set; }
        public bool Locked { get; init; }
        public bool Shipping { get; init; }
        public bool Pond { get; init; }
        public void Collected() => Catch = null;
        public bool Deposit(StardewValley.Object item, Rule rule) => false;
        public static void RestartTapper(StardewValley.Object machine, StardewValley.Object product) { }
    }
}
