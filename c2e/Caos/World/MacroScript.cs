namespace Anima.C2E.Caos;

/// <summary>A compiled script (MacroScript): classifier, the engine's bytecode and its source.</summary>
public sealed record MacroScript(int Family, int Genus, int Species, int Event, byte[] Code, string Source = "")
{
    /// <summary>MacroScript+0x24: machines running it (Lock @00504D60 / Unlock @00504D70); IsLocked @00504D80 is &gt; 0.</summary>
    public int LockCount { get; set; }
    public bool IsLocked => LockCount > 0;
    /// <summary>DebugInfo's (bytecode address, source position) pairs: only the C2E save and its error reports use them.</summary>
    public IReadOnlyList<(int Address, int Source)> AddressMap { get; set; } = [];
}
