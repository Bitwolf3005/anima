// The terrarium, headless: the command table. `terrarium --help` lists the commands,
// `terrarium <command> --help` a command's options. With no command: run.
// Commands are in App/Commands (simulations, DS comparisons) and Checks (checks); how their worlds are made is
// in WorldSetup.cs. The window is anima/host (Start.cs), not a command here.
using Anima.Terrarium;

// Each command is a Command (App/Command.cs): its name, summary and code; its options answer --help.
var commands = new (string Group, Command Command)[]
{
    ("headless", new RunCommand()),
    ("headless", new BreedCommand()),
    ("headless", new EggsCommand()),
    ("headless", new VerifyCommand()),
    ("headless", new FromSaveCommand()),
    ("headless", new BeliefsCommand()),

    ("DS comparison", new CaosCommand()),
    ("DS comparison", new BaselineCommand()),
    ("DS comparison", new SaveCheck()),

    ("checks", new PhysicsCheck()),
    ("checks", new CaCheck()),
    ("checks", new SightCheck()),
    ("checks", new SpritesCheck()),
    ("checks", new MapSaveCheck()),
    ("checks", new TextCheck()),
    ("checks", new TextKeysCheck()),
    ("checks", new PrayArchiveCheck()),

    ("utilities", new PrayMakeCommand()),
    ("utilities", new MissingCheck()),
    ("utilities", new UnhandledCheck()),
};

string name = args.Length > 0 ? args[0] : "run";
if (name is "--help" or "-h" or "help")
{
    Console.WriteLine("terrarium <command> [options]; terrarium <command> --help for a command's options (default: run)");
    foreach (var group in commands.GroupBy(c => c.Group))
    {
        Console.WriteLine($"\n{group.Key}:");
        foreach (var (_, c) in group) Console.WriteLine($"  {c.Name,-10} {c.Summary}");
    }
    return 0;
}
var command = Array.Find(commands, c => c.Command.Name == name);

//AS: is this the right way to handle unknown commands? I think it is, but I want to make sure.
if (command.Command == null) { Console.Error.WriteLine($"unknown command {name} (terrarium --help)"); return 2; }

string[] rest = args.Length > 0 ? args[1..] : args;
try { return command.Command.Run(rest); }
catch (Anima.C2E.Files.NoInstallException e) { Console.Error.WriteLine(e.Message); return 2; }
