namespace Anima.Terrarium;

/// <summary>A command that makes worlds through <see cref="Setup"/>: --game, --seed, --quirk and the chosen
/// <see cref="WorldParts"/>. Its own options go on the list <see cref="Options"/> returns.</summary>
abstract class WorldCommand(string name, string summary, WorldParts parts = WorldParts.All) : GameCommand(name, summary)
{
    protected override CommandOptions Options()
    {
        var o = base.Options();
        Setup.AddWorldOptions(o);
        if (parts.HasFlag(WorldParts.Save)) Setup.AddSaveOption(o);
        if (parts.HasFlag(WorldParts.Build)) Setup.AddBuildOptions(o);
        if (parts.HasFlag(WorldParts.Creatures)) Setup.AddCreatureOptions(o, pairOption: !Setup.Pair);   // a preset pair has no --pair
        if (parts.HasFlag(WorldParts.Tally)) Setup.AddTallyOption(o);
        return o;
    }
}
