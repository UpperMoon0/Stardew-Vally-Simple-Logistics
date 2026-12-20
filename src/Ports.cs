namespace NsTut.Automation;

internal enum Port { Auto, Link, Pull, Closed = 4, Both = 5 }

internal readonly record struct Ports(Port North, Port East, Port South, Port West, bool Bridge = false)
{
    public Routing Rules { get; init; } = default;
    // Rules stores the active single direction, or Pull for a Both side.
    public Routing ReceiveRules { get; init; } = default;
    public Rule Receive(Side side) => this[side] == Port.Both ? ReceiveRules[side] : Rules[side];

    public Ports SelectMode(Side side, Port mode)
    {
        var result = Set(side, mode);
        if ((this[side] == Port.Auto) != (mode == Port.Auto))
            result = result with { Rules = Rules.Set(side, ReceiveRules[side]), ReceiveRules = ReceiveRules.Set(side, Rules[side]) };
        return result;
    }

    public static readonly Side[] Sides = { Side.North, Side.East, Side.South, Side.West };
    public static readonly Ports Shut = new(Port.Closed, Port.Closed, Port.Closed, Port.Closed);

    public Port this[Side side] => side switch
    {
        Side.North => North, Side.East => East, Side.South => South, Side.West => West,
        _ => Port.Closed
    };

    public Ports Set(Side side, Port mode) => side switch
    {
        Side.North => this with { North = mode }, Side.East => this with { East = mode },
        Side.South => this with { South = mode }, Side.West => this with { West = mode },
        _ => this
    };

    // Closing a machine for manual removal must not leave its old filter
    // on the next machine. Keep explicit closures and forced links intact.
    public Ports Unplug(Side side) => this[side] == Port.Link ? this
        : Set(side, this[side] == Port.Closed ? Port.Closed : Port.Auto)
            with { Rules = Rules.Set(side, default), ReceiveRules = ReceiveRules.Set(side, default) };

    public static int Bit(Side side) => 1 << ((int)side - 1);

    public static Side Opposite(Side side) => side switch
    {
        Side.North => Side.South, Side.East => Side.West,
        Side.South => Side.North, Side.West => Side.East,
        _ => Side.Off
    };

    // Fixed-width NESW settings. Unknown data must never enable a transfer.
    public string Encode() => $"{(Bridge ? 'B' : 'J')}{(int)North}{(int)East}{(int)South}{(int)West}";

    public static Ports Read(string? data, string? pull, string? send)
    {
        if (data == null)
        {
            if (pull == null && send == null) return default;
            var old = new Pipe(Pipe.Read(pull), Pipe.Read(send));
            return old.Active ? Shut.Set(old.Pull, Port.Pull).Set(old.Output, Port.Auto) : Shut;
        }
        if (data.Length != 5 || data[0] is not ('B' or 'J')) return Shut;
        var result = new Ports { Bridge = data[0] == 'B' };
        foreach (Side side in Sides)
        {
            int value = data[(int)side] - '0';
            if (value < 0 || value > (int)Port.Both) return Shut;
            // Old Send ports are now receiving Auto ports. Keep Closed at its saved value.
            result = result.Set(side, value == 3 ? Port.Auto : (Port)value);
        }
        return result;
    }
}
