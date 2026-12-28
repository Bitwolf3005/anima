
namespace Anima.Dashboard;

/// <summary>Names from the game's English catalogues (ChemicalNames, Brain, Docking Station),
/// each array read in file order.</summary>
sealed class Names
{
    public string[] Chemicals = new string[256];
    public string[] Drives = new string[20];
    public string[] Categories = new string[40];
    public string[] Actions = Array.Empty<string>();          // by script offset
    readonly Dictionary<string, string> _lobeNames = new();   // token -> "attention"
    readonly Dictionary<string, string> _lobeNeuronArray = new();
    readonly Dictionary<string, List<string>> _arrays = new();

    public Names(string? catalogueDir)
    {
        if (catalogueDir != null)
            foreach (string f in new[] { "ChemicalNames.catalogue", "Brain.catalogue", "Docking Station.catalogue" })
            {
                string p = Path.Combine(catalogueDir, f);
                if (File.Exists(p)) CatalogueFile.ReadFile(p, _arrays);
            }
        var chems = Get("chemical_names");
        for (int i = 0; i < 256; i++) Chemicals[i] = i < chems.Count && chems[i].Length > 0 ? chems[i] : $"chemical {i}";
        var drives = Get("Creature Drives");
        for (int i = 0; i < 20; i++) Drives[i] = i < drives.Count ? drives[i] : $"drive {i}";
        var cats = Get("Agent Categories");
        for (int i = 0; i < 40; i++) Categories[i] = i < cats.Count ? cats[i] : $"category {i}";
        Actions = Get("Creature Actions").ToArray();
        var quads = Get("Brain Lobe Quads");
        var lobes = Get("Brain Lobes");
        var neuronArrays = Get("Brain Lobe Neuron Names");
        for (int i = 0; i < quads.Count; i++)
        {
            if (i < lobes.Count) _lobeNames[quads[i]] = lobes[i];
            if (i < neuronArrays.Count) _lobeNeuronArray[quads[i]] = neuronArrays[i];
        }
        // the catalogue says "sitn", the genomes' lobe is "situ"
        if (_lobeNames.TryGetValue("sitn", out var sitn)) _lobeNames["situ"] = sitn;
        if (_lobeNeuronArray.TryGetValue("sitn", out var sitnN)) _lobeNeuronArray["situ"] = sitnN;
    }

    List<string> Get(string name) => _arrays.TryGetValue(name, out var a) ? a : new List<string>();

    public string LobeName(string token) => _lobeNames.TryGetValue(token, out var n) ? n : token;

    /// <summary>The action of decision (or verb) neuron <paramref name="n"/>: the neuron's script
    /// offset (Action Script To Neuron Mappings) named by "Creature Actions".</summary>
    public string ActionOfNeuron(int n)
    {
        var map = Anima.C2E.Life.Faculties.MotorFaculty.ScriptMappings;
        if (n < 0 || n >= map.Length) return $"action {n}";
        int offset = map[n];
        return offset < Actions.Length ? Actions[offset] : $"script {offset}";
    }

    public string ActionOfScript(int offset) => offset >= 0 && offset < Actions.Length ? Actions[offset] : $"script {offset}";

    /// <summary>A name for each neuron of a lobe, where the catalogue has one.</summary>
    public string[] NeuronNames(string token, int count)
    {
        var names = new string[count];
        _lobeNeuronArray.TryGetValue(token, out string? array);
        for (int i = 0; i < count; i++)
            names[i] = array switch
            {
                "Creature Actions" => ActionOfNeuron(i),
                "Creature Drives" => i < 20 ? Drives[i] : "",
                "Agent Categories" => i < 40 ? Categories[i] : "",
                null => "",
                _ => i < Get(array).Count ? Get(array)[i] : "",
            };
        return names;
    }

    /// <summary>Stimulus numbers, named from the captions in norn.bondi.48.gno (the Genetics
    /// Kit exe's list, from 36 on, is one off against the genome).</summary>
    public static readonly Dictionary<int, string> Stimuli = new()
    {
        [0] = "disappointment", [1] = "pointer pats me", [2] = "creature pats me",
        [3] = "pointer slaps me", [4] = "creature slaps me", [7] = "I bump into a wall",
        [9] = "unrecognised word", [10] = "heard user speak", [11] = "heard creature speak",
        [12] = "quiescent", [13] = "activated 1", [14] = "activated 2", [15] = "deactivated",
        [16] = "approaching", [17] = "retreated", [18] = "got it", [19] = "dropped it",
        [20] = "stated need", [21] = "resting", [22] = "sleeping", [23] = "travelling",
        [24] = "been pushed", [25] = "been hit", [26] = "ate it",
        [29] = "laid an egg (involuntary 1)", [30] = "sneezed (involuntary 2)", [31] = "coughed (involuntary 3)",
        [32] = "shivered (involuntary 4)", [33] = "slept (involuntary 5)",
        [39] = "impact after a fall", [44] = "I hit someone", [45] = "I mated",
        [46] = "tickled by the opposite sex", [47] = "tickled by the same sex",
        [49] = "need to enter", [50] = "need to exit", [51] = "need to go up", [52] = "need to go down",
        [67] = "found company", [70] = "I'm home", [75] = "need to wait",
        [77] = "ate a plant", [78] = "ate fruit", [79] = "ate food", [80] = "ate an animal",
        [81] = "ate detritus", [82] = "ate something manky", [83] = "touched a bad plant",
        [84] = "touched a good plant", [85] = "played with a bug", [86] = "played with a critter",
        [88] = "played with a bad animal", [89] = "pressed a button", [90] = "activated machinery",
        [91] = "got machinery", [93] = "got an egg", [94] = "travelled in a lift",
        [95] = "went through a meta-door", [96] = "went through an internal door", [97] = "played with a toy",
    };
}
