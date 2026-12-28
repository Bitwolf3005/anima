namespace Anima.C2E.Creatures;

/// <summary>
/// Names of the creature scripts (scrp 4 events) for reports and views. The scripts themselves run
/// from DS's .cos on each creature's CAOS VM.
/// </summary>
public static class Scripts
{
    public static string Name(int ev) => ev switch
    {
        16 => "quiescent", 17 => "activate 1", 18 => "activate 2", 19 => "deactivate",
        20 => "approach", 21 => "retreat", 22 => "get", 23 => "drop", 24 => "express need",
        25 => "rest", 26 => "travel west", 27 => "travel east", 28 => "eat", 29 => "hit",
        64 => "flinch", 66 => "sneeze", 67 => "cough", 68 => "shiver", 69 => "sleep",
        70 => "dream", 71 => "drown", 65 => "lay egg", 72 => "die",
        32 => "watch", 33 => "kiss", 34 => "mate", 45 => "hit",
        _ => $"script {ev}",
    };

    /// <summary>The retreat script's three ANIMs and their WAITs, by va00 (DS creatureDecisions.cos 4 0 0 21):
    /// 1 scared, 2 in pain, 3 crowded. ANIM's 255 is the repeat ('R'). Used by the skeleton probe.</summary>
    public static readonly (int why, string anim, int wait)[] RetreatAnims =
    {
        (1, "053054055056R", 80), (2, "052051050049R", 40), (3, "049050051052R", 40),
    };
}
