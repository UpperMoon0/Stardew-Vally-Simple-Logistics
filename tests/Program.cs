using StardewValley.GameData.Machines;
using NsTut.Automation;
using StardewValley;
using StardewValley.Objects;
using Machine = StardewValley.Object;

void Check(string name, string id, int stack, bool ready, int capacity, int moved, int loads, int minutes = 0)
{
    var machine = new Machine { QualifiedItemId = id, MinutesUntilReady = minutes };
    machine.heldObject.Value = stack == 0 ? null : new Machine { Stack = stack };
    machine.readyForHarvest.Value = ready;
    var chest = new Chest { Space = capacity };
    MachineDataUtility.Count = 0;
    Production.Run(machine, chest);
    bool emptied = stack > 0 && moved == stack;
    if (machine.Loads != loads || chest.Stored != moved || MachineDataUtility.Count != moved
        || (machine.heldObject.Value?.Stack ?? 0) != stack - moved
        || machine.readyForHarvest.Value != (ready && !emptied) || machine.Reset != emptied)
        throw new Exception(name);
    Console.WriteLine($"PASS {name}");
}

Check("idle keg requests input", "(BC)12", 0, false, 2, 0, 1);
Check("busy jar", "(BC)15", 1, false, 2, 0, 0);
Check("full chest", "(BC)16", 1, true, 0, 0, 0);
Check("partial transfer", "(BC)24", 3, true, 2, 2, 0);
Check("collect and refill", "(BC)13", 2, true, 2, 2, 1);
Check("unsupported machine", "(BC)10", 1, true, 2, 0, 0);
Check("timer still active", "(BC)17", 0, false, 2, 0, 0, 10);
Check("missing output", "(BC)19", 0, true, 2, 0, 0);
