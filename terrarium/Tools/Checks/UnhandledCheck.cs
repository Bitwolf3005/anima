using System.Text.RegularExpressions;
using Anima.C2E.Caos;

namespace Anima.Terrarium;

/// <summary><c>unhandled</c>: every op in caos.syntax with no handler in the terrarium's VM.</summary>
sealed class UnhandledCheck() : GameCommand("unhandled", "every CAOS op the VM lacks")
{
    public override int Run(string[] args)
    {
        if (Options().Parse(args) is int code) return code;
        string ds = InstallDir;
        var w = SaveImport.StartWorld(1);
        string[] tn = { "command", "integer", "variable", "float", "string", "agent" };
        foreach (var (t, n) in new C2ECaos(w, ds).Vm.Unhandled()) Console.WriteLine(tn[t] + "\t" + n);
        return 0;
    }
}
