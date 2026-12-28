namespace Anima.C2E.Map;

/// <summary>AgentManager's smell (CA) to category table (the engine's global, saved in the world), one per world;
/// every creature's motor faculty holds a copy. CACL changes it.</summary>
public sealed class SmellClassifier(C2EWorld w)
{
    /// <summary>Smell (CA) to category as a bootstrapped Docking Station world has it (read from a DS save; the engine's
    /// own static init, InitCategorySmellMap @0049DA30, fills -1 and DS's CACLs set the rest). A save overrides it
    /// (SaveImport, AgentManager::Read @004A1D40); nothing resets it on load:
    /// protein = fruit, carbohydrate = seed, fat = food, ...</summary>
    public static readonly int[] Default =
        { -1, -1, -1, -1, -1, -1, 8, 3, 11, -1, 28, 29, 36, 37, 38, 30, 31, 32, 33, -1 };

    public readonly int[] Categories = (int[])Default.Clone();

    /// <summary>Sets the table and copies it into every creature's motor faculty.</summary>
    public void Set(IReadOnlyList<int> table)
    {
        for (int k = 0; k < Categories.Length; k++) Categories[k] = table[k];
        foreach (var c in w.Creatures.Values) Array.Copy(Categories, c.Motor.SmellCategories, 20);
    }

    /// <summary>CACL = AgentManager::UpdateSmellClassifierList @004A1470. False (run error 0x6F): no such CA, or
    /// another navigable CA already stands for the category.</summary>
    public bool SetCategory(int ca, int category)
    {
        if (ca < 0 || ca >= Categories.Length) return false;
        for (int k = 0; k < Categories.Length; k++)
            if (k != ca && Categories[k] == category && NavigableCa.Is(k)) return false;
        var t = (int[])Categories.Clone();
        t[ca] = category;
        Set(t);
        return true;
    }

    /// <summary>The category a smell stands for, -1 outside the table.</summary>
    public int CategoryOf(int smell) => smell >= 0 && smell < 20 ? Categories[smell] : -1;
}
