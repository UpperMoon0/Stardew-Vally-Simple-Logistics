using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using Placed = StardewValley.Object;

namespace NsTut.Automation;

public sealed class ModEntry : Mod
{
    private const string PullKey = "NsTut.Automation/Pull";
    private const string OutputKey = "NsTut.Automation/Output";

    public override void Entry(IModHelper helper)
    {
        helper.Events.Content.AssetRequested += PipeAssets.Request;
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (!Context.IsMultiplayer && !Game1.player.craftingRecipes.ContainsKey(PipeAssets.Id))
                Game1.player.craftingRecipes.Add(PipeAssets.Id, 0);
        };
        helper.Events.Input.ButtonPressed += Configure;
        helper.Events.GameLoop.TimeChanged += Tick;
    }

    private static bool IsPipe(Placed obj) => obj.QualifiedItemId == "(BC)" + PipeAssets.Id;

    private static Pipe Settings(Placed obj)
    {
        obj.modData.TryGetValue(PullKey, out var pull);
        obj.modData.TryGetValue(OutputKey, out var output);
        return new Pipe(Pipe.Read(pull), Pipe.Read(output));
    }

    private void Configure(object? sender, ButtonPressedEventArgs e)
    {
        if (e.Button is not (SButton.F8 or SButton.F9 or SButton.F7)
            || !Context.IsPlayerFree || Context.IsMultiplayer)
            return;
        if (!Game1.currentLocation.Objects.TryGetValue(e.Cursor.GrabTile, out var obj) || !IsPipe(obj))
            return;

        var pipe = Settings(obj);
        if (e.Button == SButton.F8)
            obj.modData[PullKey] = Pipe.Next(pipe.Pull).ToString();
        if (e.Button == SButton.F9)
            obj.modData[OutputKey] = Pipe.Next(pipe.Output).ToString();
        Game1.showGlobalMessage(Settings(obj).ToString());
    }

    private static void Tick(object? sender, TimeChangedEventArgs e)
    {
        if (!Context.IsWorldReady || Context.IsMultiplayer || !Context.IsMainPlayer)
            return;

        Utility.ForEachLocation(location =>
        {
            foreach (var pair in location.Objects.Pairs.Where(p => IsPipe(p.Value)).ToArray())
            {
                var pipe = Settings(pair.Value);
                Production.Transfer(pipe, side =>
                {
                    var (x, y) = Pipe.Offset(side);
                    location.Objects.TryGetValue(pair.Key + new Vector2(x, y), out var obj);
                    return obj;
                });
            }
            return true;
        });
    }
}
