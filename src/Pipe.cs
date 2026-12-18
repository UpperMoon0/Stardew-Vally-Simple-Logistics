namespace NsTut.Automation;

internal enum Side { Off, North, East, South, West }

internal readonly record struct Pipe(Side Pull, Side Output)
{
    public bool Active => Pull != Side.Off && Output != Side.Off && Pull != Output;
    public static Side Next(Side side) => side == Side.West ? Side.Off : side + 1;

    public static Side Read(string? value) => value switch
    {
        "North" => Side.North,
        "East" => Side.East,
        "South" => Side.South,
        "West" => Side.West,
        _ => Side.Off
    };

    public static (int X, int Y) Offset(Side side) => side switch
    {
        Side.North => (0, -1),
        Side.East => (1, 0),
        Side.South => (0, 1),
        Side.West => (-1, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(side))
    };

    public override string ToString() =>
        $"Pull from {Pull}  |  Send to {Output}" + (Active ? "" : "  (off)");
}
