using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace StardewValley
{
    internal interface IKeyboardSubscriber
    {
        bool Selected { get; set; }
        void RecieveTextInput(char input);
        void RecieveTextInput(string input);
        void RecieveCommandInput(char command);
        void RecieveSpecialInput(Keys key);
    }

    internal class KeyboardDispatcher
    {
        private IKeyboardSubscriber? current;
        public IKeyboardSubscriber? Subscriber
        {
            get => current;
            set
            {
                if (current != null) current.Selected = false;
                current = value;
                if (current != null) current.Selected = true;
            }
        }
    }

    internal static partial class Game1
    {
        public static KeyboardDispatcher keyboardDispatcher = new();
        public static Rectangle uiViewport = new(0, 0, 1280, 720);
        public static void playSound(string sound) { }
        public static int getMouseX() => 0;
        public static int getMouseY() => 0;
        public static Texture2D staminaRect => throw new NotSupportedException();
        public static Color textColor => Color.Black;
        public static SpriteFont dialogueFont => throw new NotSupportedException();
        public static SpriteFont smallFont => throw new NotSupportedException();
    }
}

namespace StardewValley.Menus
{
    // Run the actual menu hit testing without starting a graphics device.
    internal abstract class IClickableMenu
    {
        public int xPositionOnScreen, yPositionOnScreen, width, height;
        public bool Closed { get; private set; }
        protected IClickableMenu(int x, int y, int width, int height) { }
        protected virtual void cleanupBeforeExit() { }
        protected void exitThisMenu() { cleanupBeforeExit(); Closed = true; }
        protected static void drawTextureBox(SpriteBatch b, int x, int y, int w, int h, Color c) { }
        protected void drawMouse(SpriteBatch b) { }
        public abstract void draw(SpriteBatch b);
        public abstract void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds);
        public virtual void receiveKeyPress(Keys key) { }
        public virtual void receiveRightClick(int x, int y, bool playSound = true) { }
        public abstract void receiveLeftClick(int x, int y, bool playSound = true);
    }
}
