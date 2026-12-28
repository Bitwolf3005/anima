namespace Anima.C2E.Map;

/// <summary>The navigable CAs (the smells), Map::GetNavigableCAIndices @0051B0C0 / IsCANavigable @0051B4F0: catalogue
/// "Navigable CA Indices" plus "Super Navigable CA Indices" (no DS catalogue has that tag, so the super set is empty).
/// The map's own table; <see cref="Automata"/> runs the CAs.</summary>
public static class NavigableCa
{
    static readonly bool[] Table = Enumerable.Range(0, 20).Select(k => k is 6 or 7 or 8 or (>= 10 and <= 18)).ToArray();
    public static bool Is(int ca) => ca >= 0 && ca < 20 && Table[ca];
}
