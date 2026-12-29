using System.Text;

namespace Anima.C2E.Files;

/// <summary>GetFilesInDirectory @0053C6C0 / GetDirsInDirectory @0053C880: FindFirstFile/FindNextFile over the folder
/// (the pattern is the engine's, "*" here). Files = every entry that is not a directory; Dirs = every directory whose
/// name does not start with '.' (so "." and ".." are left out, as are ".git"-style folders). Both return false when the
/// first find fails (no folder, nothing matching). The order is the file system's (NTFS: case-insensitive), the
/// callers that care sort it themselves.</summary>
public static class DirList
{
    public static bool GetFilesInDirectory(string dir, List<string> into, string pattern = "*")
    {
        if (!Directory.Exists(dir)) return false;
        var all = Directory.GetFileSystemEntries(dir, pattern, FileCase.AnyCase);
        if (all.Length == 0) return false;
        into.AddRange(all.Where(p => !Directory.Exists(p)).Select(p => Path.GetFileName(p)));
        return true;
    }

    public static bool GetDirsInDirectory(string dir, List<string> into, string pattern = "*")
    {
        if (!Directory.Exists(dir)) return false;
        var all = Directory.GetFileSystemEntries(dir, pattern, FileCase.AnyCase);
        if (all.Length == 0) return false;
        into.AddRange(all.Where(Directory.Exists).Select(p => Path.GetFileName(p)).Where(n => !n.StartsWith('.')));
        return true;
    }

    /// <summary>Full paths of the files / sub-folders (empty when the find fails).</summary>
    public static IEnumerable<string> Files(string dir)
    {
        var l = new List<string>();
        GetFilesInDirectory(dir, l);
        return l.Select(n => Path.Combine(dir, n));
    }

    public static IEnumerable<string> Dirs(string dir)
    {
        var l = new List<string>();
        GetDirsInDirectory(dir, l);
        return l.Select(n => Path.Combine(dir, n));
    }
}
