using System.Text;

namespace Anima.C2E.Caos;

public sealed partial class CaosMachine
{
    public CaosInput? Input;
    string? outputPath;
    bool outputAppend;

    /// <summary>FILE OOPE: OUTS/OUTV/OUTX write to the file until FILE OCLO, another open or the script's end.
    /// A null path discards what is written.</summary>
    public void OpenOutput(string? path, bool append)
    {
        FlushOutput();
        (outputPath, outputAppend) = (path, append);
        Output = new StringBuilder();
    }

    /// <summary>FILE OCLO (@00469C50): the machine has no output stream afterwards.</summary>
    public void CloseOutput()
    {
        FlushOutput();
        Output = null;
    }

    /// <summary>FILE OFLU (@00469C70): run error 0x5e without an output stream; otherwise write out what is buffered and keep the stream open.</summary>
    public void FlushOpenOutput()
    {
        if (Output == null) throw new CaosRunError(0x5e, "no output stream");
        if (outputPath == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        File.AppendAllText(outputPath, Output.ToString(), Encoding.Latin1);
        if (!outputAppend) outputAppend = true;
        Output.Clear();
    }

    void FlushOutput()
    {
        if (outputPath == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        if (outputAppend) File.AppendAllText(outputPath, Output!.ToString(), Encoding.Latin1);
        else File.WriteAllText(outputPath, Output!.ToString(), Encoding.Latin1);
        outputPath = null;
        Output = null;
    }
}
