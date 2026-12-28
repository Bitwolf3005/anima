using System.Text;

namespace Anima.C2E.Caos;

/// <summary>An event script piece of a .cos file: its classifier and its text (lines joined by spaces).</summary>
public sealed record CosEventScript(int Family, int Genus, int Species, int Event, string Source);
