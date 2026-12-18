using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace NsTut.Automation;

internal sealed class PipeMenu : IClickableMenu
{
    private const int W = 672, H = 440;
    private readonly Action<Pipe> save;
    private Pipe draft;
    private bool Conflict => draft.Pull != Side.Off && draft.Pull == draft.Output;

    public PipeMenu(Pipe current, Action<Pipe> save) : base(0, 0, W, H)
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

    private Rectangle Cancel => Box(158, 350, 164, 52);
    private Rectangle Save => Box(350, 350, 164, 52);

    private IEnumerable<(Rectangle Bounds, Side Side, bool Pull)> Choices()
    {
        foreach (var side in Enum.GetValues<Side>())
        {
            var (dx, dy) = side == Side.Off ? (0, 0) : Pipe.Offset(side);
            yield return (Box(135 + dx * 94, 176 + dy * 56, 88, 48), side, true);
            yield return (Box(449 + dx * 94, 176 + dy * 56, 88, 48), side, false);
        }
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (Cancel.Contains(x, y))
            exitThisMenu();
        else if (Save.Contains(x, y) && !Conflict)
        {
            save(draft);
            exitThisMenu();
        }
        else
        {
            foreach (var choice in Choices())
            {
                if (!choice.Bounds.Contains(x, y))
                    continue;
                draft = choice.Pull ? draft with { Pull = choice.Side } : draft with { Output = choice.Side };
                if (playSound)
                    Game1.playSound("shwip");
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
        Label(b, Box(40, 76, 278, 36), "Pull from", Game1.textColor);
        Label(b, Box(354, 76, 278, 36), "Send to", Game1.textColor);
        foreach (var choice in Choices())
        {
            bool selected = (choice.Pull ? draft.Pull : draft.Output) == choice.Side;
            Button(b, choice.Bounds, choice.Side.ToString(), selected);
        }

        string status = Conflict ? "Choose two different sides."
            : draft.Active ? $"From {draft.Pull} to {draft.Output}" : "Pipe off";
        Label(b, Box(30, 294, W - 60, 40), status, Conflict ? Color.DarkRed : Game1.textColor);
        Button(b, Cancel, "Cancel", false);
        Button(b, Save, "Save", true, !Conflict);
        drawMouse(b);
    }

    private static void Button(SpriteBatch b, Rectangle box, string text, bool selected, bool enabled = true)
    {
        bool hover = enabled && box.Contains(Game1.getMouseX(), Game1.getMouseY());
        Color fill = !enabled ? new Color(185, 162, 132)
            : selected ? new Color(33, 99, 82) : new Color(255, 225, 163);
        b.Draw(Game1.staminaRect, box, hover ? Color.White : Game1.textColor);
        box.Inflate(-3, -3);
        b.Draw(Game1.staminaRect, box, fill);
        Label(b, box, text, selected && enabled ? Color.White : Game1.textColor);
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
