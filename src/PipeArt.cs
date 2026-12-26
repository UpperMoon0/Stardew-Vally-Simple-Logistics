using Microsoft.Xna.Framework;

namespace NsTut.Automation;

internal static class PipeArt
{
    // 16 connection masks each for junctions and bridges, plus icon and arrow overlays.
    public const int Width = 16 * 16, Height = 80;

    private static Color Ink(char key) => key switch
    {
        '#' => new Color(64, 32, 37),
        'h' => new Color(255, 246, 181),
        'y' => new Color(255, 205, 98),
        'g' => new Color(239, 143, 60),
        'c' => new Color(201, 85, 41),
        'b' => new Color(144, 57, 42),
        'd' => new Color(91, 42, 39),
        'r' => new Color(202, 58, 43),
        't' => new Color(255, 139, 74),
        'o' => new Color(255, 222, 117),
        _ => Color.Transparent
    };

    // Spare atlas cell next to the standard big-craftable placement sprite.
    public static readonly Rectangle MenuIcon = new(16, 0, 16, 16);

    private static readonly string[] IconRows =
    {
        ".........####...",
        "........#hyyg#..",
        ".......#yhhygg#.",
        "......#ybygygcc#",
        ".....#yhgbcggcb#",
        "....#yhygcdbgcb#",
        "...#yhygccb#bc#.",
        "..####gccbd###..",
        ".#hhygg#bd#.....",
        "#hybdbc#d#......",
        "#yb###bg#.......",
        "#gb###bg#.......",
        "#gcdddcg#.......",
        ".#ycccyc#.......",
        "..#gygc#........",
        "...####........."
    };

    public static Color[] Build()
    {
        var sheet = new Color[Width * Height];
        Paint(sheet, new Rectangle(0, 16, 16, 16), default);
        for (int y = 0; y < MenuIcon.Height; y++)
        for (int x = 0; x < MenuIcon.Width; x++)
            sheet[(MenuIcon.Y + y) * Width + MenuIcon.X + x] = Ink(IconRows[y][x]);
        for (int mask = 0; mask < 16; mask++)
        {
            var open = Ports.Sides.Where(side => (mask & Ports.Bit(side)) != 0).ToArray();
            if (open.Length > 2)
                PaintJoint(sheet, mask, false);
            else
                Paint(sheet, Joint(mask, false), new Pipe(open.ElementAtOrDefault(0), open.ElementAtOrDefault(1)));
            PaintJoint(sheet, mask, true);
        }
        foreach (Side side in Ports.Sides)
        foreach (Port mode in new[] { Port.Pull, Port.Auto, Port.Closed, Port.Both })
        {
            var bounds = Arrow(side, mode);
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                sheet[(bounds.Y + y) * Width + bounds.X + x] =
                    Ink(Mark(new Vector2(x - 7.5f, y - 7.5f), Direction(side), mode));
        }
        for (int y = 0; y < Fitting.Height; y++)
        for (int x = 0; x < Fitting.Width; x++)
        {
            sheet[(Fitting.Y + y) * Width + Fitting.X + x] = Ink(FittingRows[y][x]);
            sheet[(DualFitting.Y + y) * Width + DualFitting.X + x] = Ink(DualRows[y][x]);
        }
        return sheet;
    }

    // World pixels. The north sleeve runs under the base of the sprite,
    // while a chest to the south overhangs the pipe by six sprite rows.
    public static Vector2 PullOffset(Side side, bool chest) => side switch
    {
        Side.North => new(0, -12),
        Side.West => new(-4, 0),
        Side.East => new(4, 0),
        Side.South when chest => new(0, -24),
        _ => Vector2.Zero
    };

    // Insets in world pixels, measured along the centerline of the pipe.
    // The chipper has a recessed slot between its feet. Tappers are asymmetric.
    internal static Vector2 MachineOffset(Side side, string id, bool tapper)
    {
        if (side == Side.North)
            return new(0, id switch
            {
                "(BC)211" => -20,
                "(BC)264" => -8,
                "(BC)17" or "(BC)13" => 0,
                "(BC)12" or "(BC)163" => -8,
                "(BC)15" or "(BC)24" or "(BC)16" or "(BC)19" => -4,
                _ => -12
            });
        if (side == Side.South) return Vector2.Zero;
        float inset = tapper ? (side == Side.East ? 12 : 8) : id switch
        {
            "(BC)17" => 8,
            "(BC)114" or "(BC)163" => 0,
            _ => 4
        };
        return Direction(side) * inset;
    }

    // Match CrabPot.draw, including its per-column phase. Interpolate the
    // bank offset across the whole exposed pipe so corners stay connected.
    internal static (Vector2 Start, Vector2 Rim, float Rotation) PotTube(
        Side side, Vector2 pipe, Vector2 pot, Vector2 bank, double milliseconds)
    {
        var axis = Direction(side);
        var start = pipe * 64 + new Vector2(32) + axis * 16;
        int bob = (int)(Math.Sin(milliseconds / 500 + pot.X * 64) * 8 + 8);
        var center = pot * 64 + new Vector2(32, 32 + bob) + bank;
        var rim = center - axis * (side == Side.North ? 16 : 24);
        var delta = rim - start;
        return (start, rim, MathF.Atan2(-delta.X, delta.Y));
    }

    // Spare atlas cell following the twelve directional markers.
    private static readonly Rectangle Fitting = new(13 * 16, 64, 8, 4);
    private static readonly Rectangle DualFitting = new(14 * 16, 64, 8, 4);
    private static readonly string[] DualRows = { ".######.", "#hdyydg#", "#dyhygd#", ".######." };
    private static readonly string[] FittingRows =
    {
        ".######.",
        "#hhddyg#",
        "#ydyydg#",
        ".######."
    };

    // A tall machine south of a pipe hides its end. A chest also hides the
    // only free section below a bend or crossing. Use a small brass fitting
    // on the overhanging sprite in those cases, clear of the horizontal run.
    public static (Rectangle Source, Vector2 Offset, float Depth) PullFitting(
        Side side, Ports visible, bool chest, float depth, string? id = null, bool tapper = false)
    {
        var source = Arrow(side, visible[side] == Port.Both ? Port.Both : Port.Pull);
        if (side == Side.South && (!chest || visible.Bridge
            || visible.East != Port.Closed || visible.West != Port.Closed))
        {
            // Four rows at the very end of the pipe, including the upward
            // chevron. Render immediately above the adjacent object's base.
            return (visible[side] == Port.Both ? DualFitting : Fitting, new Vector2(16, 48), depth + 128f / 20000f);
        }
        var offset = chest || id == null ? PullOffset(side, chest) : MachineOffset(side, id, tapper);
        return (source, offset, depth + .000004f);
    }

    public static Rectangle? Marker(Side side, Port mode, int missing, bool hover)
    {
        if ((missing & Ports.Bit(side)) != 0) return Arrow(side, Port.Closed);
        return mode is Port.Pull or Port.Both || (hover && mode == Port.Auto) ? Arrow(side, mode) : null;
    }

    public static Rectangle Straight(Side side) => Joint(Pipe.Offset(side).X == 0 ? 5 : 10, false);

    public static Rectangle Arrow(Side side, Port mode) => mode == Port.Both
        ? new Rectangle(((int)side + 1)*16, 0, 16, 16) :
        new(((int)side + (mode == Port.Pull ? 0 : mode == Port.Auto ? 4 : 8)) * 16, 64, 16, 16);

    private static Rectangle Joint(int mask, bool bridge) =>
        new(mask * 16, bridge ? 48 : 32, 16, 16);

    public static Rectangle Shape(Ports visible)
    {
        int mask = 0;
        foreach (var side in Ports.Sides)
            if (visible[side] != Port.Closed) mask |= Ports.Bit(side);
        return Joint(mask, visible.Bridge);
    }

    // Continue the tube beneath an inset chest or machine sprite. Only the
    // endpoint tile gets this short sleeve, never a closed or pipe-to-pipe edge.
    public static (Rectangle Source, Vector2 Offset)? Sleeve(Side side, Port mode)
    {
        if (mode is not (Port.Pull or Port.Auto or Port.Both)) return null;
        var (dx,dy) = Pipe.Offset(side);
        var strip = Joint(dx == 0 ? 5 : 10, false);
        if (dx == 0) strip.Height = 4;
        else strip.Width = 4;
        return (strip, new Vector2(dx < 0 ? -16 : dx * 64, dy < 0 ? -16 : dy * 64));
    }

    private static float Rise(float x) => x < 4 ? 2 : x < 5 ? 1 : 0;

    // A tee is a union of tube sections. On bridges the raised horizontal
    // barrel occludes the vertical tube, with two narrow brass retaining bands.
    private static void PaintJoint(Color[] sheet, int mask, bool bridge)
    {
        var rect = Joint(mask, bridge);
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++)
        {
            float dx = x - 7.5f, dy = y - 7.5f;
            bool horizontal = (mask & (x < 8 ? 8 : 2)) != 0;
            bool vertical = (mask & (y < 8 ? 1 : 4)) != 0;
            float h = Math.Abs(dy), v = Math.Abs(dx);
            bool barrel = bridge && (v < 6 || horizontal);
            bool under = bridge && (h < 6 || vertical);
            bool band = barrel && v > 4 && v < 6;
            char key = '.';
            if (bridge)
            {
                if (under && v < 4)
                    key = v >= 3 || (!vertical && h > 5) ? '#' : Shade(dx, 1, false);
                dy += Rise(v);
                h = Math.Abs(dy);
                if (v < 4 && h >= 4 && h < 6 && key != '.') key = 'd';
                if (barrel && h < (band ? 5 : 4))
                    key = h >= (band ? 4 : 3) || (!horizontal && v > 5)
                        ? '#' : Shade(dy, 1, band);
            }
            else
            {
                bool useH = horizontal && h < 4;
                bool useV = vertical && v < 4;
                // Merge highlights inside an open junction. Only a bridge
                // should carry an uninterrupted edge across another run.
                if (useH && useV && h < 3 && v < 3)
                    key = Shade(Math.Abs(dx + 1.5f) < Math.Abs(dy + 1.5f) ? dx : dy, 1, false);
                else if (useH && (!useV || h < 3)) key = h >= 3 ? '#' : Shade(dy, 1, false);
                else if (useV) key = v >= 3 ? '#' : Shade(dx, 1, false);
            }
            sheet[(rect.Y + y) * Width + rect.X + x] = Ink(key);
        }
    }

    // Use the same centerline for the animation and the copper body.
    public static Vector2 PulsePoint(Pipe flow, float progress, Ports visible)
    {
        var inlet = Direction(flow.Pull);
        var outlet = Direction(flow.Output);
        var center = new Vector2(8);
        int count = 0;
        foreach (var side in Ports.Sides)
            if (visible[side] != Port.Closed) count++;
        if (visible.Bridge || count > 2 || inlet + outlet == Vector2.Zero)
        {
            var point = center + (progress < .5f ? inlet : outlet) * (7 * Math.Abs(1 - 2 * progress));
            if (visible.Bridge && inlet.X != 0) point.Y -= Rise(Math.Abs(point.X - 8));
            return point;
        }
        float angle = progress * MathF.PI / 2;
        return center + (inlet + outlet) * 8 - 8 * (outlet * MathF.Cos(angle) + inlet * MathF.Sin(angle));
    }

    // Sample one cylindrical profile along either a straight line or a quarter circle.
    // The corner shared by the two ports is the center of the bend.
    private static void Paint(Color[] sheet, Rectangle rect, Pipe route)
    {
        var inlet = route.Pull == Side.Off ? Vector2.Zero : Direction(route.Pull);
        var outlet = route.Output == Side.Off ? Vector2.Zero : Direction(route.Output);
        bool bend = route.Active && inlet + outlet != Vector2.Zero;
        var corner = new Vector2(8) + (inlet + outlet) * 8;
        var axis = inlet != Vector2.Zero ? inlet : outlet;
        if (axis == Vector2.Zero) axis = -Vector2.UnitX;
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++)
        {
            var pixel = new Vector2(x + .5f, y + .5f);
            var local = pixel - new Vector2(8);
            float across = axis.X != 0 ? local.Y : local.X;
            float along = Vector2.Dot(local, axis);
            bool cap = false;
            float light = 1;
            if (bend)
            {
                var radial = pixel - corner;
                across = radial.Length() - 8;
                light = Math.Clamp((radial.X + radial.Y) / radial.Length(), -1, 1);
            }
            else if (!route.Active)
            {
                // Leave a short capped stub facing the remaining neighbor.
                float end = inlet == outlet ? Math.Abs(along) : 2 - along;
                if (end > 7) continue;
                cap = end > 4;
                if (cap && (end > 6 || end < 5))
                {
                    if (Math.Abs(across) < 5) sheet[(rect.Y + y) * Width + rect.X + x] = Ink('#');
                    continue;
                }
            }
            float radius = cap ? 5 : 4;
            if (Math.Abs(across) >= radius) continue;
            char ink = Math.Abs(across) >= radius - 1 ? '#' : Shade(across, light, cap);
            sheet[(rect.Y + y) * Width + rect.X + x] = Ink(ink);
        }
    }

    private static Vector2 Direction(Side side)
    {
        var (x, y) = Pipe.Offset(side);
        return new Vector2(x, y);
    }

    private static char Shade(float across, float light, bool brass)
    {
        // Keep the highlight on the lit side as the surface turns.
        float shade = Math.Abs(across + 1.5f * light);
        return shade switch
        {
            < .55f => 'h',
            < 1.4f => brass ? 'y' : 'g',
            < 2.4f => brass ? 'y' : 'c',
            < 3.4f => brass ? 'g' : 'c',
            _ => 'b'
        };
    }

    // A brass ferrule with a recessed chevron. Rotate the engraving while
    // keeping the metal highlight on the top or left of the tube.
    private static readonly string[] Intake =
    {
        ".##..",
        "#yh#.",
        "#hyy#",
        "#dhy#",
        "#ydh#",
        "#ydy#",
        "#dyg#",
        "#ggc#",
        "#cb#.",
        ".##.."
    };

    private static readonly string[] Dual =
    {
        ".##..",
        "#yh#.",
        "#hdy#",
        "#dhy#",
        "#ydy#",
        "#ydy#",
        "#yhd#",
        "#gdc#",
        "#cb#.",
        ".##.."
    };

    private static readonly string[] Fault =
    {
        ".##..",
        "#tt#.",
        "#trr#",
        "#hbh#",
        "#bhb#",
        "#bhb#",
        "#yby#",
        "#rbb#",
        "#bd#.",
        ".##.."
    };

    private static char Mark(Vector2 pixel, Vector2 side, Port mode)
    {
        float depth = 8 - Vector2.Dot(pixel, side);
        float width = Math.Abs(side.X == 0 ? pixel.X : pixel.Y);
        if (mode is Port.Pull or Port.Closed or Port.Both)
        {
            if (width >= 5 || depth >= 5) return '.';
            int row = (int)((side.X == 0 ? pixel.X : pixel.Y) + 4.5f);
            return (mode == Port.Pull ? Intake : mode == Port.Both ? Dual : Fault)[row][(int)depth];
        }
        if (width >= 2) return '.';
        float delta = depth - width - 1;
        return delta == 0 ? 'o' : Math.Abs(delta) == 1 ? 'd' : '.';
    }
}
