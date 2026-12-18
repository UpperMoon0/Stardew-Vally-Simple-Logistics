// Only simulate the operations needed to verify transfer and reload decisions.
namespace StardewValley
{
    internal class Field<T> { public T Value = default!; }
    internal class Item { public int Stack; public Item getOne() => new Item { Stack = 1 }; }
    internal class Object : Item
    {
        public string QualifiedItemId = "";
        public Field<Object?> heldObject = new();
        public Field<bool> readyForHarvest = new(), showNextIndex = new();
        public int MinutesUntilReady, Loads;
        public bool Reset;
        public void ResetParentSheetIndex() => Reset = true;
        public bool LoadSucceeds;
        public bool AttemptAutoLoad(object items, object farmer) { Loads++; return LoadSucceeds; }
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
    internal class Chest : Object
    {
        public int Space, Stored;
        public List<Item> Items = new();
        public Item? addItem(Item item)
        {
            int amount = Math.Min(Space - Stored, item.Stack);
            Stored += amount;
            if (amount == item.Stack)
                return null;
            item.Stack -= amount;
            return item;
        }
    }
}
