namespace Anima.Terrarium;

/// <summary>One terrarium command: its name, its one-line summary and its code. Program.cs lists them.</summary>
abstract class Command(string name, string summary)
{
    public string Name => name;
    public string Summary => summary;

    public abstract int Run(string[] args);

    /// <summary>A new option list for this command; its --help shows the name and summary.</summary>
    protected virtual CommandOptions Options() => new($"terrarium {Name}", Summary);
}
