using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

/// <summary>
/// The terrarium as the CAOS VM's host: the agent list, RAND, and the world commands the shipped
/// scripts use, bound to the terrarium's own model.
/// </summary>
public sealed class C2ECaos : ICaosHost
{
    public readonly C2EWorld W;
    public readonly CaosVm Vm;
    public readonly CaosWorld World;
    /// <summary>DBG: TACK / PLAY (SetSingleStepAgent @00478EE0); PLAY clears it.</summary>
    public ICaosAgent? SingleStepAgent;
    /// <summary>The game's folder (catalogue, sprites, PRAY, My Worlds): the engine's, made by
    /// <see cref="C2EWorld.UseGameFiles"/>.</summary>
    public GameFiles Files => W.GameFolder!;

    /// <summary>The GAME variables a new world starts with, World::Init @0051D940 (int or float as pushed there).
    /// A loaded world's saved map replaces them.</summary>
    static void InitGameVars(CaosWorld w)
    {
        foreach (var (name, v) in new (string, int)[] { ("engine_debug_keys", 1), ("engine_full_screen_toggle", 1),
                     ("engine_dumb_creatures", 0), ("engine_zlib_compression", 6), ("engine_multiple_birth_maximum", 1),
                     ("engine_synchronous_learning", 0) })
            w.Game[name] = CaosVar.Of(v);
        foreach (var (name, v) in new (string, float)[] { ("engine_multiple_birth_first_chance", 0f),
                     ("engine_multiple_birth_subsequent_chance", 0f), ("engine_multiple_birth_identical_chance", 0.5f),
                     ("engine_distance_before_port_line_warns", 600f), ("engine_distance_before_port_line_snaps", 800f) })
            w.Game[name] = CaosVar.Of(v);
    }

    /// <param name="installDir">The "Docking Station" folder: caos.syntax, Bootstrap, Images.</param>
    public C2ECaos(C2EWorld w, string installDir)
    {
        W = w;
        w.UseGameFiles(installDir);
        Vm = new CaosVm(CaosSyntax.Load(Path.Combine(installDir, "caos.syntax")));
        World = new CaosWorld(Vm, this) { BootstrapDir = InstallDirs.For(installDir)[InstallDirs.BootstrapDir] };
        World.AutoKillOnError = () => (W.EorWolf(15, 0) & 8) != 0;     // and 15, eor 0: a read
        if (Files.GameName != null) World.GameName = Files.GameName;
        if (Files.HasNetBabel) World.ModuleList = "netbabel 148";
        World.Catalogue = Files.Catalogue;
        World.Vm.Compiler.Catalogue = World.Catalogue;
        Vm.TranslateError = x => x is EngineError e ? new CaosRunError(e.Code, e.Message, e.Args) : null;
        C2EBindings.Register(Vm, this);
        InitGameVars(World);
        // the DS world switcher's script (Startup world, which we don't run) sets this for the whole session
        World.Eame["engine_clone_upon_import"] = CaosVar.Of(1);
        World.BuiltInMessage = msg => w.Carrying.ScriptPickup(A(msg.To), msg.From == null ? null : A(msg.From), msg.Message, Value(msg.P1), Value(msg.P2));
        World.UiMessage = msg => w.UiButtons(A(msg.To), msg.From == null ? null : A(msg.From), msg.Message, Value(msg.P1));
        // a creature script's message to a native agent (no .cos): the C# handler
        World.NativeMessage = msg =>
        {
            var to = A(msg.To);
            if (msg.Message == 12 && to.Kind == Kind.Fruit && to.Scripted) w.CountBite(to);   // a queued eat message reaching a food's script
            // the pointer (a native agent here) runs its CAOS scripts too: a PointerAgent is a SimpleAgent
            if (to.Scripted || to.Kind == Kind.Creature || to.Id == C2EWorld.HandId) return false;
            static int I(CaosVar v) => v.Type == CaosType.Int ? v.Int : 0;
            w.Deliver(to.Id, msg.Message, msg.From == null ? 0 : A(msg.From).Id, I(msg.P1), I(msg.P2));
            return true;
        };
    }

    public ScriptedAgent Of(Agent a)
    {
        if (a.Caos is { } have) return have;
        var sa = a.Caos = new ScriptedAgent(a, World) { Host = this };
        sa.PauseWorld = () => W.GameTicking = false;
        sa.ShowOnCamera = () =>
        {   // DisplayHandlers::CameraHelper on the agent's centre (vtable +0x44): centred, no transition
            int x = (int)MathF.Round((float)a.CentreX), y = (int)MathF.Round((float)a.CentreY);
            if (W.Map.MetaRoomIdAt(x, y, out _)) W.Cameras.CameraTo(null, x, y, 0, true);
        };
        if (W.Creatures.TryGetValue(a.Id, out var c))
        {
            sa.ItSource = () => W.It(c) is var it && it != 0 ? Of(it) : null;
            // profile.txt / mate_compare: starts by the brain and by message alike (DS's m34s counts both)
            if (W.Bodies.TryGetValue(a.Id, out var b))
                sa.Scripts.Started = ev =>
                {
                    if (ev < b.Starts.Length) b.Starts[ev]++;
                    W.ScriptsStarted[ev & 127]++;
                    if (TraceStarts) Console.Error.WriteLine($"[start] tick {W.Tick} creature {a.Id} event {ev}");
                };
        }
        return sa;
    }
    /// <summary>Debug (env TERR_TRACE_STARTS=1): print each creature script start to stderr.</summary>
    /// <summary>MSVC strftime for RTIF. Names and %c %x %X are the C locale's (the engine sets LC_TIME to the game
    /// language: same names in English). An unknown code, like an empty result, gives "".</summary>
    internal static string Strftime(string format, DateTime t)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var s = new System.Text.StringBuilder();
        for (int i = 0; i < format.Length; i++)
        {
            if (format[i] != '%') { s.Append(format[i]); continue; }
            bool alt = ++i < format.Length && format[i] == '#';   // # drops leading zeros
            if (alt) i++;
            if (i >= format.Length) return "";
            string N(int v, int width) => v.ToString(inv).PadLeft(alt ? 1 : width, '0');
            string D(string f) => t.ToString(f, inv);
            int wday = (int)t.DayOfWeek, yday = t.DayOfYear - 1;
            string? part = format[i] switch
            {
                'a' => D("ddd"), 'A' => D("dddd"), 'b' => D("MMM"), 'B' => D("MMMM"),
                'c' => D(alt ? "dddd, MMMM dd, yyyy HH':'mm':'ss" : "MM'/'dd'/'yy HH':'mm':'ss"),
                'x' => D(alt ? "dddd, MMMM dd, yyyy" : "MM'/'dd'/'yy"), 'X' => D("HH':'mm':'ss"),
                'd' => N(t.Day, 2), 'H' => N(t.Hour, 2), 'I' => N((t.Hour + 11) % 12 + 1, 2), 'j' => N(t.DayOfYear, 3),
                'm' => N(t.Month, 2), 'M' => N(t.Minute, 2), 'S' => N(t.Second, 2), 'p' => t.Hour < 12 ? "AM" : "PM",
                'U' => N((yday + 7 - wday) / 7, 2), 'W' => N((yday + 7 - (wday + 6) % 7) / 7, 2), 'w' => N(wday, 1),
                'y' => N(t.Year % 100, 2), 'Y' => N(t.Year, 4), '%' => "%",
                'z' or 'Z' => t.IsDaylightSavingTime() ? TimeZoneInfo.Local.DaylightName : TimeZoneInfo.Local.StandardName,
                _ => null,
            };
            if (part == null) return "";
            s.Append(part);
        }
        return s.ToString();
    }

    static readonly bool TraceStarts = Environment.GetEnvironmentVariable("TERR_TRACE_STARTS") == "1";
    public ScriptedAgent? Of(long id) => W.Get(id) is Agent a ? Of(a) : null;
    public static Agent A(ICaosAgent a) => ((ScriptedAgent)a).A;

    /// <summary>An engine value as a CAOS variable (an agent gets its CAOS side).</summary>
    internal CaosVar Var(EngineValue v) => v.Kind switch
    {
        ValueKind.Int => CaosVar.Of(v.Int),
        ValueKind.Float => CaosVar.Of(v.Float),
        ValueKind.String => CaosVar.Of(v.String),
        _ => CaosVar.Of(v.Agent == null ? null : Of(v.Agent.AsAgent())),
    };
    /// <summary>A CAOS variable as an engine value (NULL or a dead agent: a null agent).</summary>
    internal static EngineValue Value(CaosVar c) => c.Type switch
    {
        CaosType.Int => EngineValue.Of(c.Int),
        CaosType.Float => EngineValue.Of(c.Float),
        CaosType.String => EngineValue.Of(c.String),
        _ => EngineValue.Of((c.Agent as ScriptedAgent)?.A),
    };

    /// <summary>AgentManager::FindByFGS @004A1540, in its order. For `0 g s` / `f 0 s` with g or s set it walks
    /// ourAgentList, which is newest first (create, Read and AddCreatureToUpdateList push_front; the terrarium's
    /// list is oldest first, so from the end). Otherwise it walks the multimap ourFGSMap from the lower to the upper
    /// bound: sorted by Classifier::operator&lt; @004A4710 (unsigned family, genus, species), equal keys in insertion
    /// order (oldest first: create order, a loaded world's file order). ENUM/ESEE/ETCH push the result on the handle
    /// stack and NEXT pops from the back, so scripts see it reversed (live: ENUM 0 0 0 gave 1 2 35 before 1 2 11).</summary>
    public IEnumerable<ICaosAgent> FindByFgs(int family, int genus, int species)
    {
        // a creature whose NEWC is still building is in neither ourAgentList nor ourFGSMap (AddCreatureToUpdateList)
        bool Match(Agent a) => !a.Garbage && !W.NewcBuilding.Contains(a.Id) && (family == 0 || a.Family == family) && (genus == 0 || a.Genus == genus)
                               && (species == 0 || a.Species == species);
        if (family == 0 && (genus != 0 || species != 0) || genus == 0 && species != 0)
        {
            for (int i = W.Agents.Count - 1; i >= 0; i--)
                if (Match(W.Agents[i])) yield return Of(W.Agents[i]);
            yield break;
        }
        foreach (var a in W.Agents.Where(Match).OrderBy(a => (uint)a.Family).ThenBy(a => (uint)a.Genus)
                                  .ThenBy(a => (uint)a.Species).ToList())
            yield return Of(a);
    }

    public int Rand(int a, int b) => W.Rand(a, b);

    /// <summary>The message number → event number of Agent::HandleMessage (World.cs Deliver).</summary>
    public static int EventOf(int msg) => msg switch { 0 => 1, 1 => 2, 2 => 0, _ => msg };

    /// <summary>A creature's message to a scripted agent: delivered at once, as the engine's queue would at
    /// the end of this tick's message phase. Pickup and drop (4, 5) stay with the terrarium.</summary>
    public void Deliver(Agent to, int msg, Agent? from, int p1 = 0, int p2 = 0)
    {
        World.WriteMessage(Of(to), from == null ? null : Of(from), msg, CaosVar.Of(p1), CaosVar.Of(p2), 0);
        World.HandleMessages();
    }

    /// <summary>Install a bootstrap .cos (events and install script) as the engine does.</summary>
    public bool Install(string cosPath, System.Text.StringBuilder? log = null) =>
        CosInstaller.Inject(World, cosPath, log: log);

    /// <summary>The VM's part of a world file: every agent with a CAOS side (in list order), then the CAOS world.</summary>
    public void Save(BinaryWriter o)
    {
        var list = W.Agents.Where(a => a.Caos != null && !a.Garbage).ToList();
        o.Write(list.Count);
        foreach (var a in list) { o.Write(a.Id); a.Caos!.Save(o); }
        World.Save(o);
    }

    /// <summary>Read <see cref="Save"/> into a loaded world (its agents already in place).</summary>
    public static C2ECaos Load(BinaryReader i, C2EWorld w, string installDir)
    {
        var c = w.Caos = new C2ECaos(w, installDir);
        ICaosAgent? Find(int id) => c.Of(id);
        for (int n = i.ReadInt32(); n > 0; n--)
        {
            long id = i.ReadInt64();
            c.Of(w.Get(id) ?? throw new InvalidDataException($"CAOS state for missing agent {id}")).Load(i, Find);
        }
        c.World.Load(i, Find);
        return c;
    }

    /// <summary>Every run error so far (agent, script, message), for the log.</summary>
    public IEnumerable<string> Errors() =>
        W.Agents.Where(a => a.Caos != null).SelectMany(a => a.Caos!.Scripts.Errors.Select(e =>
            $"{a.Family} {a.Genus} {a.Species} ({a.Id}) scrp {e.Script?.Event}: {e.Error.Detail}"));
}
