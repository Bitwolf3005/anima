using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.World;

/// <summary>GAME variables as the engine reads them, and the moniker friendly names. The
/// <see cref="ICreatureHost"/> calls stay on the world and forward here.</summary>
public sealed class GameVars(C2EWorld w)
{
    /// <summary>DS Genome.catalogue: "Moniker Friendly Names 1" (norn) to "4" (geat), else the
    /// default "Moniker Friendly Names" (zz_ds_grendel_upgrade.catalogue overrides 2 with the
    /// same 13). TryGenerateUniqueMoniker asks with the genome's genus (0 norn) and adds one.</summary>
    static readonly string[][] Names =
    {
        new[] { "moon", "star", "tide", "rain", "snow", "soil", "tree", "hill", "leaf", "clay", "twig", "dawn", "dusk",
                "time", "life", "rest", "love", "hope", "year", "dove", "rose", "bird", "fish", "kiwi", "fern", "wind",
                "aqua", "haze", "lake", "vale", "moor", "rune", "milk" },
        new[] { "silt", "dust", "bone", "hail", "cave", "rock", "fire", "mist", "bile", "musk", "dark", "murk", "acid" },
        new[] { "iron", "gold", "coal", "sand", "opal", "paua", "ruby", "jade", "neon" },
        new[] { "geat" },
    };
    public string[] FriendlyNames(int genus) =>
        genus >= 0 && genus < Names.Length ? Names[genus] : new[] { "xxxx" };

    /// <summary>The engine reading GAME <paramref name="name"/>: World::GetGameVar @005204B0 is the map's operator[]
    /// (a missing variable is created as integer 0, visible to GAMN and saved), then CAOSVar::Get @00503230 (vtable
    /// +0x10) copies the raw value word whatever type is asked for (AcceptSperm @00441AC0's four reads, checked in the
    /// disasm): a float variable read as an integer gives its bits and the other way round. A string or agent
    /// variable's word is DS's heap pointer, not reproducible: approx as 0 for NULL, else 1 (no DS script does this).
    /// The stale-byte branch before each Get only fires on VAnn slots, never on a game variable.</summary>
    public int Word(string name)
    {
        var v = w.Settings!.Get(name);
        return v.Kind switch
        {
            ValueKind.Int => v.Int,
            ValueKind.Float => BitConverter.SingleToInt32Bits(v.Float),
            ValueKind.Agent => v.Agent == null ? 0 : 1,
            _ => 1,
        };
    }

    /// <summary>GAME variables as the engine reads them (<see cref="Word"/>); without a CAOS world, DS's
    /// bootstrap values (!DS_game variables.cos).</summary>
    public int Integer(string name) => w.Settings != null ? Word(name) : name switch
    {
        Conception.MaximumVar => 6,
        "breeding_limit" => C2EWorld.BreedingLimit,
        "extra_eggs_allowed" => C2EWorld.ExtraEggsAllowed,
        _ => 0,
    };
    public float Float(string name) => w.Settings != null ? BitConverter.Int32BitsToSingle(Word(name)) : name switch
    {
        Conception.FirstChanceVar => 0.04f,
        Conception.SubsequentChanceVar => 0.01f,
        Conception.IdenticalChanceVar => 0.5f,
        _ => 0f,
    };
}
