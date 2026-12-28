namespace Anima.Terrarium;

/// <summary>A command that reads the game install: takes --game, gives <see cref="Game"/> and <see cref="InstallDir"/>.</summary>
abstract class GameCommand(string name, string summary) : Command(name, summary)
{
    protected readonly WorldSetup Setup = new();
    protected string Game => Setup.Game;
    protected string InstallDir => Setup.InstallDir;

    protected override CommandOptions Options()
    {
        var o = base.Options();
        Setup.AddGameOption(o);
        return o;
    }
}
