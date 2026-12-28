namespace Anima.Terrarium;

/// <summary>
/// <c>terrarium prayarch FILE...</c>: for each PRAY file (.family, .creature) reads its CREA chunk as a
/// root-object archive (<see cref="SaveFile.ParseObjectArchive"/>), writes it back and compares the decompressed bytes.
/// </summary>
sealed class PrayArchiveCheck() : Command("prayarch", "CREA chunk round trip")
{
    /// <summary>The chunks of a PRAY file: type, name, data (zlib-inflated when flag 1 is set).</summary>
    public static List<(string Type, string Name, byte[] Data)> Chunks(byte[] file) =>
        !PrayFile.IsPray(file) ? throw new InvalidDataException("not a PRAY file")
        : PrayFile.Index(file).Select(c => (c.Type, c.Name, PrayFile.Unpack(file.AsSpan(c.DataPos, c.Stored).ToArray(), c.Flags, c.Size))).ToList();

    public override int Run(string[] args)
    {
        var files = new List<string>();
        if (Options().Args("FILE...", "PRAY files", files).Parse(args) is int code) return code;
        int bad = 0;
        foreach (var f in files)
            foreach (var (type, name, data) in Chunks(File.ReadAllBytes(f)))
            {
                if (type != "CREA" && type != "GLST") continue;
                try
                {
                    var (_, raw) = SaveFile.Unpack(data);
                    SaveFile s = type == "CREA" ? SaveFile.ParseObjectArchive(data, name) : SaveFile.ParseHistoryArchive(data, name);
                    // older versions are import-only (the reader drops what they lack): parsing to the last byte is the check
                    bool same = s.Version < 39 || (type == "CREA" ? s.SerializeObjectArchive() : s.SerializeHistoryArchive()).AsSpan().SequenceEqual(raw);
                    Console.WriteLine($"{(same ? "PASS" : "FAIL")} {Path.GetFileName(f)} {type} {name}: version {s.Version}, {s.Objects.Count} objects, {raw.Length} bytes{(s.Version < 39 ? " (read only)" : "")}");
                    if (!same) bad++;
                }
                catch (Exception e) { Console.WriteLine($"FAIL {Path.GetFileName(f)} {name}: {e.Message}"); bad++; }
            }
        return bad == 0 ? 0 : 1;
    }
}
