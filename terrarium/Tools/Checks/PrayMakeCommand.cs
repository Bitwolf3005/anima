namespace Anima.Terrarium;

/// <summary><c>terrarium praymake SCRIPT OUT</c>: build a PRAY file from a PrayBuilder script.</summary>
sealed class PrayMakeCommand() : Command("praymake", "build a PRAY file from a PrayBuilder script; prints the log")
{
    public override int Run(string[] args)
    {
        var files = new List<string>();
        if (Options().Args("SCRIPT OUT", "a PrayBuilder script and the PRAY file to write", files, 2).Parse(args) is int code) return code;
        var pb = new PrayBuilder(files[0], files[1], Path.GetDirectoryName(Path.GetFullPath(files[0]))!);
        Console.Write(pb.Output);
        return pb.Successful ? 0 : 1;
    }
}
