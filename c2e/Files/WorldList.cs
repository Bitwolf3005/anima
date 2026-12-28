namespace Anima.C2E.Files;

/// <summary>DS's My Worlds folder for the world switcher: the world list, passwords and journal
/// files. LOAD, QUIT, PSWD and BUZZ only record the request; the host acts on it.</summary>
public sealed class WorldList
{
    /// <summary>My Worlds; one folder per world. Null: the terrarium is one world and has no journal files.</summary>
    public string? Root;
    /// <summary>LOAD @00466C50 stores the name (App+4); App::UpdateApp @0054E000 loads it between ticks.</summary>
    public string? PendingLoad;
    public bool QuitRequested;
    /// <summary>SAVE with a My Worlds folder: App::UpdateApp writes the world between ticks, before a quit or load.</summary>
    public bool PendingSave;
    /// <summary>PSWD command (App::SetPassword @00550B00): written into the world's folder by the next save.</summary>
    public string? Password;
    /// <summary>App::myWorldTickInterval's start value: 50 ms, 20 ticks a second.</summary>
    public const int DefaultTickInterval = 50;
    /// <summary>BUZZ: App::myWorldTickInterval, milliseconds.</summary>
    public int TickInterval = DefaultTickInterval;

    const string PasswordFile = "password";

    /// <summary>Written by a save when PSWD was given since the load ("" removes it).</summary>
    public void WritePassword(string folder)
    {
        string file = Path.Combine(folder, PasswordFile);
        if (Password == "") File.Delete(file);
        else if (Password != null) File.WriteAllText(file, Password);
    }

    /// <summary>World::WorldCount @00522170 / WorldName @005223A0: the folders of My Worlds without Startup, in the
    /// order NTFS lists them.</summary>
    public string[] Names() => Root == null || !Directory.Exists(Root) ? [] : Directory.GetDirectories(Root)
        .Select(d => Path.GetFileName(d)).Where(n => n is not ("Startup" or "startup"))
        .Order(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>MakeFilenameSafe @00548220.</summary>
    public static string SafeName(string s)
    {
        var chars = s.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            if (chars[i] is '"' or '*' or '/' or ':' or '<' or '>' or '?' or '\\' or '|') chars[i] = '_';
        return new string(chars).Trim(' ', '.');
    }

    /// <summary>The folder of one world, or null for a name that is not a plain folder name. DS uses the name as given;
    /// refusing the others keeps WRLD and DELW inside Root.</summary>
    public string? Folder(string name) =>
        Root == null || name.Length == 0 || name != SafeName(name) ? null : Path.Combine(Root, name);

    public void Create(string name) { if (Folder(name) is { } f) Directory.CreateDirectory(f); }

    public void Delete(string name) { if (Folder(name) is { } f && Directory.Exists(f)) Directory.Delete(f, true); }

    public string PasswordOf(string name) =>
        Folder(name) is { } f && File.Exists(Path.Combine(f, PasswordFile)) ? File.ReadAllText(Path.Combine(f, PasswordFile)) : "";
}
