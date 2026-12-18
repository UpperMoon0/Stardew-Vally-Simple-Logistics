using StardewValley.Inventories;
// Only simulate the operations needed to verify transfer and reload decisions.
namespace StardewValley
{
    internal class Field<T> { public T Value = default!; }
    internal class Item { public string QualifiedItemId = ""; public int Stack; public Item getOne() => new Item { Stack = 1, QualifiedItemId = QualifiedItemId }; }
    internal class Object : Item
    {
        public static Inventory? autoLoadFrom;
        public Field<Object?> heldObject = new();
        public Field<bool> readyForHarvest = new(), showNextIndex = new();
        public int MinutesUntilReady, Loads;
        public bool Reset;
        public void ResetParentSheetIndex() => Reset = true;
        public bool LoadSucceeds;
        public int Cost = 1;
        public string? Loaded;
        public bool AttemptAutoLoad(Inventory items, object farmer)
        {
            Loads++;
            if (!LoadSucceeds || items.Count == 0 || items[0].Stack < Cost) return false;
            Loaded = items[0].QualifiedItemId;
            items[0].Stack -= Cost;
            if (items[0].Stack == 0) items.RemoveAt(0);
            return true;
        }
        public bool performObjectDropInAction(Item item, bool probe, object farmer, bool show)
        {
            if (!LoadSucceeds) return false;
            Loaded = item.QualifiedItemId;
            autoLoadFrom!.Remove(item);
            return true;
        }
        public Data GetMachineData() => new();
    }
    internal class Data { public object StatsToIncrementWhenHarvested => new(); }
    internal static partial class Game1 { public static object player => new(); }
}

namespace StardewValley.GameData.Machines
{
    internal static class MachineDataUtility
    {
        public static int Count;
        public static void UpdateStats(object? stats, Item item, int amount) => Count += amount;
    }
}

namespace StardewValley.Objects
{
    internal class WoodChipper : Object { public Field<Object?> depositedItem = new(); }
    internal class Chest : Object
    {
        public int Space, Stored;
        public string? Received;
        public Inventory Items = new();
        public Item? addItem(Item item)
        {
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

namespace StardewValley.Inventories { internal sealed class Inventory : List<StardewValley.Item> { } }
