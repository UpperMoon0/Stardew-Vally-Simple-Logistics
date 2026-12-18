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
    internal const string Texture = "Mods/NsTut.Automation/Pipe";

    public static void Request(object? sender, AssetRequestedEventArgs e)
    {
        if (e.NameWithoutLocale.IsEquivalentTo(Texture))
            e.LoadFrom(CreateSprite, AssetLoadPriority.Exclusive);
        else if (e.NameWithoutLocale.IsEquivalentTo("Data/BigCraftables"))
            e.Edit(asset => asset.AsDictionary<string, BigCraftableData>().Data[Id] = new()
            {
                Name = Id,
                DisplayName = "Transfer Pipe",
                Description = "Links to nearby pipes. Right-click to set inputs, outputs, or a bridge.",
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
        var sprite = new Texture2D(Game1.graphics.GraphicsDevice, PipeArt.Width, PipeArt.Height);
        sprite.SetData(PipeArt.Build());
        return sprite;
    }
}
