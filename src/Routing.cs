using System.Text.Json;

namespace NsTut.Automation;

// Filters compare qualified item IDs. Empty slots don't consume or reserve items.
internal readonly record struct Rule(int Priority = 0, bool Exclude = false, string[]? Items = null)
{
    public const int Slots = 5;
    public bool HasFilter => Items is { Length: > 0 };
    public bool Accepts(string id) => !HasFilter || Exclude != (Array.IndexOf(Items!, id) >= 0);

    public Rule Change(int slot, string? id)
    {
        var items = Items?.ToList() ?? new List<string>();
        if (id == null)
        {
            if (slot >= 0 && slot < items.Count) items.RemoveAt(slot);
        }
        else if (!items.Contains(id))
        {
            if (slot < items.Count) items[slot] = id;
            else if (items.Count < Slots) items.Add(id);
        }
        return this with { Items = items.Count == 0 ? null : items.ToArray() };
    }
}

internal readonly record struct Routing(Rule North, Rule East, Rule South, Rule West)
{
    public Rule this[Side side] => side switch
    {
        Side.North => North, Side.East => East, Side.South => South, Side.West => West, _ => default
    };

    public Routing Set(Side side, Rule rule) => side switch
    {
        Side.North => this with { North = rule }, Side.East => this with { East = rule },
        Side.South => this with { South = rule }, Side.West => this with { West = rule }, _ => this
    };

    public string Encode() => JsonSerializer.Serialize(this);

    public static bool TryRead(string? data, out Routing rules)
    {
        rules = default;
        if (string.IsNullOrEmpty(data)) return true;
        try
        {
            rules = JsonSerializer.Deserialize<Routing>(data);
            foreach (var side in Ports.Sides)
            {
                var rule = rules[side];
                if (rule.Priority is < -1 or > 1 || rule.Items is { Length: > Rule.Slots }
                    || rule.Items?.Any(string.IsNullOrWhiteSpace) == true) return false;
            }
            return true;
        }
        catch (JsonException) { return false; }
    }
}
