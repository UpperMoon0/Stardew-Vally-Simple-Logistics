using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData.BigCraftables;

namespace NsTut.Automation;

internal static class PipeAssets
{
    public const string Id = "NsTut.Automation_PushPipe";
    private const string Texture = "Mods/NsTut.Automation/Pipe";

    public static void Request(object? sender, AssetRequestedEventArgs e)
    {
        if (e.NameWithoutLocale.IsEquivalentTo(Texture))
            e.LoadFrom(CreateSprite, AssetLoadPriority.Exclusive);
        else if (e.NameWithoutLocale.IsEquivalentTo("Data/BigCraftables"))
            e.Edit(asset => asset.AsDictionary<string, BigCraftableData>().Data[Id] = new()
            {
                Name = Id,
                DisplayName = "Transfer Pipe",
                Description = "Right-click to choose where to pull from and send to.",
                Texture = Texture,
                SpriteIndex = 0,
                CanBePlacedIndoors = true,
                CanBePlacedOutdoors = true
            });
        else if (e.NameWithoutLocale.IsEquivalentTo("Data/CraftingRecipes"))
            e.Edit(asset => asset.AsDictionary<string, string>().Data[Id] =
                $"334 1 388 5/Home/{Id}/true/default/Transfer Pipe");
    }

    private static Texture2D CreateSprite()
    {
        string[] rows =
        {
            ".....######.....",
            "....#hyyyyc#....",
            "....#cbbbbd#....",
            ".....#hycd#.....",
            ".##.########.##.",
            "#hy#hyccccbc#hy#",
            "#yc#yc####dc#yc#",
            "#hc#c#haaa#b#hc#",
            "#yc#c#aatb#b#yc#",
            "#cb#b#tttb#d#cb#",
            "#bd#db####dd#bd#",
            ".##.########.##.",
            ".....#cybd#.....",
            "....#hyyyyc#....",
            "....#cbbbbd#....",
            ".....######....."
        };
        var pixels = new Color[16 * 32];
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < 16; x++)
                pixels[(16 + y) * 16 + x] = rows[y][x] switch
                {
                    '#' => new Color(52, 30, 39), 'h' => new Color(255, 236, 157),
                    'y' => new Color(243, 167, 79), 'c' => new Color(199, 99, 47),
                    'b' => new Color(133, 62, 45), 'd' => new Color(88, 43, 42),
                    'a' => new Color(96, 235, 207), 't' => new Color(30, 138, 145),
                    _ => Color.Transparent
                };
        var sprite = new Texture2D(Game1.graphics.GraphicsDevice, 16, 32);
        sprite.SetData(pixels);
        return sprite;
    }
}
