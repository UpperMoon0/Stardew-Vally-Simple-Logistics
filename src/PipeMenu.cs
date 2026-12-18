using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace NsTut.Automation;

internal sealed class PipeMenu : IClickableMenu
{
    private const int W = 672, H = 492;
    private readonly Action<Ports> save;
    private Ports draft;
    private static readonly Port[] Modes = Enum.GetValues<Port>();

    public PipeMenu(Ports current, Action<Ports> save) : base(0, 0, W, H)
    {
        draft = current;
        this.save = save;
        Center();
    }

    private void Center()
    {
        xPositionOnScreen = (Game1.uiViewport.Width - W) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - H) / 2;
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Center();

    private Rectangle Box(int x, int y, int w, int h) =>
        new(xPositionOnScreen + x, yPositionOnScreen + y, w, h);

    private Rectangle Cancel => Box(158, 404, 164, 52);
    private Rectangle Save => Box(350, 404, 164, 52);
    private Rectangle Bridge => Box(371, 76, 240, 44);
    private Rectangle Junction => Box(61, 76, 240, 44);
    private Rectangle Choice(Side side, Port mode) =>
        Box(135 + (int)mode * 100, 136 + ((int)side - 1) * 50, 96, 44);

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (Cancel.Contains(x, y))
            exitThisMenu();
        else if (Save.Contains(x, y))
        {
            save(draft);
            exitThisMenu();
        }
        else if (Bridge.Contains(x, y) || Junction.Contains(x, y))
            draft = draft with { Bridge = Bridge.Contains(x, y) };
        else
        {
            foreach (Side side in Ports.Sides)
            foreach (Port mode in Modes)
            {
                if (!Choice(side, mode).Contains(x, y)) continue;
                draft = draft.Set(side, mode);
                if (playSound) Game1.playSound("shwip");
                return;
            }
        }
    }

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Escape)
            exitThisMenu();
        else
            base.receiveKeyPress(key);
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.staminaRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.45f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, W, H, Color.White);
        Label(b, Box(0, 28, W, 42), "Transfer Pipe", Game1.textColor, Game1.dialogueFont);
        Button(b, Junction, "Junction", !draft.Bridge);
        Button(b, Bridge, "Bridge", draft.Bridge);
        string hint = draft.Bridge ? "North to South and East to West stay separate."
            : "All connected sides share a network.";
        foreach (Side side in Ports.Sides)
        {
            Label(b, Box(29, 136 + ((int)side - 1) * 50, 102, 44), side.ToString(), Game1.textColor);
            foreach (var mode in Modes)
            {
                var box = Choice(side, mode);
                Button(b, box, mode.ToString(), draft[side] == mode);
                if (box.Contains(Game1.getMouseX(), Game1.getMouseY()))
                    hint = mode switch
                    {
                        Port.Auto => "Connect to nearby pipes automatically.",
                        Port.Link => "Force a pipe link unless the other side is closed.",
                        Port.Pull => "Take items from a chest or finished machine.",
                        Port.Send => "Deliver items to a chest or machine.",
                        _ => "Disconnect this side, even if the neighbor wants to link."
                    };
            }
        }
        Label(b, Box(28, 339, W - 56, 28), hint, Game1.textColor);
        Label(b, Box(28, 367, W - 56, 28), "Pull from sources. Send to destinations. Close a side to split lines.", Game1.textColor);
        Button(b, Cancel, "Cancel", false);
        Button(b, Save, "Save", true);
        drawMouse(b);
    }

    private static void Button(SpriteBatch b, Rectangle box, string text, bool selected)
    {
        bool hover = box.Contains(Game1.getMouseX(), Game1.getMouseY());
        Color fill = selected ? new Color(33, 99, 82) : new Color(255, 225, 163);
        b.Draw(Game1.staminaRect, box, hover ? Color.White : Game1.textColor);
        box.Inflate(-3, -3);
        b.Draw(Game1.staminaRect, box, fill);
        Label(b, box, text, selected ? Color.White : Game1.textColor);
    }

    private static void Label(SpriteBatch b, Rectangle box, string text, Color color, SpriteFont? font = null)
    {
        font ??= Game1.smallFont;
        var size = font.MeasureString(text);
        float scale = Math.Min(1f, (box.Width - 4) / size.X);
        var pos = new Vector2(box.Center.X, box.Center.Y) - size * (scale / 2);
        b.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
    }
}
