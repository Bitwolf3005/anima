using System.IO.Compression;
using System.Text;

namespace Anima.C2E.Caos;

/// <summary>
/// The engine's shipped caos.syntax (a serialised CAOSDescription, CAOSDescription::SaveSyntax
/// @004BFC50, read back as OpSpec::Read does). Tables 0-5: commands, integer r-values,
/// variables, float r-values, string r-values, agent r-values; the rest are sub-command tables.
/// </summary>
public sealed class CaosSyntax
{
    public const int Commands = 0, IntRV = 1, Variables = 2, FloatRV = 3, StringRV = 4, AgentRV = 5;

    public string EngineVersion { get; }
    public IReadOnlyList<string> Categories { get; }
    public IReadOnlyList<string> ScriptNames { get; }
    public IReadOnlyList<IReadOnlyList<OpSpec>> Tables { get; }
    readonly Dictionary<string, OpSpec>[] byName;
    readonly Dictionary<int, OpSpec>[] byId;

    public static readonly Encoding Latin1 = Encoding.Latin1;

    CaosSyntax(string version, List<string> categories, List<string> scriptNames, List<List<OpSpec>> tables)
    {
        EngineVersion = version;
        Categories = categories;
        ScriptNames = scriptNames;
        Tables = tables;
        byName = tables.Select(t => t.GroupBy(o => o.Name.ToLowerInvariant())
                                     .ToDictionary(g => g.Key, g => g.Last())).ToArray();
        byId = tables.Select(t => t.GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.Last())).ToArray();
    }

    /// <summary>The folder the file was loaded from (the install folder, which also holds engine.exe).</summary>
    public string? Folder { get; private init; }

    CaosHelp? help;
    /// <summary>The MANN/HELP/APRO generators over these tables, built on first use.</summary>
    public CaosHelp Help => help ??= CaosHelp.From(this, Folder == null ? null : Path.Combine(Folder, "engine.exe"));

    public OpSpec? Find(int table, string name) =>
        byName[table].TryGetValue(name.ToLowerInvariant(), out var op) ? op : null;

    public OpSpec? ById(int table, int id) => byId[table].TryGetValue(id, out var op) ? op : null;

    /// <summary>Text header, 0x1A, one marker byte, then a zlib stream (a CreaturesArchive).</summary>
    public static byte[] ReadArchive(string path)
    {
        byte[] raw = File.ReadAllBytes(path);
        int i = Array.IndexOf(raw, (byte)0x1A) + 2;
        using var z = new ZLibStream(new MemoryStream(raw, i, raw.Length - i), CompressionMode.Decompress);
        using var ms = new MemoryStream();
        z.CopyTo(ms);
        return ms.ToArray();
    }

    public static CaosSyntax Load(string path)
    {
        var r = new BinaryReader(new MemoryStream(ReadArchive(path)));
        string Str() => Latin1.GetString(r.ReadBytes(r.ReadInt32()));
        r.ReadInt32();                                     // archive version
        if (r.ReadInt32() != 6) throw new InvalidDataException("unexpected caos.syntax magic");
        string version = Str();
        var categories = new List<string>();
        int n = r.ReadInt32();
        for (int k = 0; k < n; k++) categories.Add(Str());
        var scripts = new List<string>();
        n = r.ReadInt32();
        for (int k = 0; k < n; k++) scripts.Add(Str());
        var tables = new List<List<OpSpec>>();
        int nt = r.ReadInt32();
        for (int t = 0; t < nt; t++)
        {
            var ops = new List<OpSpec>();
            int no = r.ReadInt32();
            for (int k = 0; k < no; k++)
                ops.Add(new OpSpec(r.ReadInt32(), Str(), Str(), r.ReadInt32(), r.ReadInt32(),
                                   Str(), r.ReadInt32(), Str(), r.ReadInt32()));
            tables.Add(ops);
        }
        if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("trailing bytes in caos.syntax");
        return new CaosSyntax(version, categories, scripts, tables) { Folder = Path.GetDirectoryName(Path.GetFullPath(path)) };
    }
}
