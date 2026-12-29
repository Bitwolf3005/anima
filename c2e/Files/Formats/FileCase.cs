namespace Anima.C2E.Files;

/// <summary>File names as Windows sees them: the game's files are named in mixed case ("chwp.WAV", "Body Data"), and
/// scripts ask for them in any case. On a case-sensitive file system (Linux) a name is looked up without regard to
/// case; on Windows the plain path is the answer and nothing is listed.</summary>
public static class FileCase
{
    /// <summary>Directory.GetFiles(dir, pattern)'s own matching (Win32 wildcards, nothing skipped), case-insensitive.</summary>
    public static readonly EnumerationOptions AnyCase = new()
    {
        MatchType = MatchType.Win32, MatchCasing = MatchCasing.CaseInsensitive,
        AttributesToSkip = 0, IgnoreInaccessible = false,
    };

    /// <summary>The files of <paramref name="dir"/> matching <paramref name="pattern"/>, in any case.</summary>
    public static string[] GetFiles(string dir, string pattern) => System.IO.Directory.GetFiles(dir, pattern, AnyCase);

    /// <summary>The path of <paramref name="name"/> (one or more segments) under <paramref name="dir"/> as it is on disk,
    /// any segment matched without regard to case; null if there is no such file.</summary>
    public static string? File(string dir, string name) => Find(dir, name, file: true);

    /// <summary>The path of the folder <paramref name="name"/> under <paramref name="dir"/>, as <see cref="File"/>.</summary>
    public static string? Directory(string dir, string name) => Find(dir, name, file: false);

    /// <summary>The file at <paramref name="path"/>, its last segment matched without regard to case; null if none.</summary>
    public static string? File(string path) =>
        Path.GetDirectoryName(path) is { Length: > 0 } d ? File(d, Path.GetFileName(path)) : System.IO.File.Exists(path) ? path : null;

    static string? Find(string dir, string name, bool file)
    {
        string exact = Path.Combine(dir, name);
        if (file ? System.IO.File.Exists(exact) : System.IO.Directory.Exists(exact)) return exact;
        if (OperatingSystem.IsWindows()) return null;   // the file system already ignores case
        string at = dir;
        var parts = name.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            bool last = i == parts.Length - 1;
            if (!System.IO.Directory.Exists(at)) return null;
            string? hit = (last && file ? System.IO.Directory.EnumerateFiles(at) : System.IO.Directory.EnumerateDirectories(at))
                .FirstOrDefault(p => string.Equals(Path.GetFileName(p), parts[i], StringComparison.OrdinalIgnoreCase));
            if (hit == null) return null;
            at = hit;
        }
        return parts.Length == 0 ? null : at;
    }
}
