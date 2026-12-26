using Microsoft.Xna.Framework;

namespace NsTut.Automation;

// Named for the machine's faces, not the direction the pipe points.
// Values are absolute insets in world pixels from the occupied 64px tile.
internal sealed class ConnectorOverride
{
    public int? Top { get; set; }
    public int? Right { get; set; }
    public int? Bottom { get; set; }
    public int? Left { get; set; }
}

internal readonly record struct ConnectorProfile(int Top, int Right, int Bottom, int Left)
{
    public static readonly ConnectorProfile Default = new(4, 8, 12, 8);
    public static readonly ConnectorProfile Pot = new(8, 8, 16, 8);
    public static readonly ConnectorProfile Flush = new(4, 4, 4, 4);

    public int Reach(Side direction) => direction switch
    {
        Side.North => Bottom,
        Side.East => Left,
        Side.South => Top,
        Side.West => Right,
        _ => throw new ArgumentOutOfRangeException(nameof(direction))
    };

    public ConnectorProfile Apply(ConnectorOverride? values)
    {
        static int Limit(int? value, int fallback) => Math.Clamp(value ?? fallback, 0, 32);
        return values == null ? this : new(Math.Clamp(values.Top ?? Top, -32, 32), Limit(values.Right, Right),
            Limit(values.Bottom, Bottom), Limit(values.Left, Left));
    }

    // The lower 16 rows of a 16x32 craftable occupy the tile. Search the
    // four center pixels of each face, ignoring shadows and isolated flecks.
    // Seat the connector one sprite pixel inside the first substantial edge.
    public static ConnectorProfile Measure(Color[] pixels)
    {
        if (pixels.Length != 16 * 32) return Default;
        int Edge(Side direction)
        {
            var (dx, dy) = Pipe.Offset(direction);
            // A tall sprite can extend into the pipe tile above it.
            for (int distance = dy > 0 ? -16 : 0; distance < 8; distance++)
            {
                int solid = 0;
                for (int cross = 6; cross < 10; cross++)
                {
                    int x = dx == 0 ? cross : dx > 0 ? distance : 15 - distance;
                    int y = dy == 0 ? cross : dy > 0 ? distance : 15 - distance;
                    if (pixels[(y + 16) * 16 + x].A >= 128 && ++solid == 2)
                        return Math.Max(-32, (distance + 1) * 4);
                }
            }
            return Default.Reach(direction);
        }
        return new(Edge(Side.South), Edge(Side.West), Edge(Side.North), Edge(Side.East));
    }
}
