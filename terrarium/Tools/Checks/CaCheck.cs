namespace Anima.Terrarium;

/// <summary>
/// <c>terrarium ca --map T0 --against T1 [--calls K] [-v]</c>: loads the
/// map built from a C2E save at T0 (<c>SaveExport.Map</c>, the whole map), runs only
/// <see cref="Automata.UpdateMapCa"/> as many times as the engine did between the two saves,
/// in the saved CA order, and compares every room's 20 CA values with the export of the save at T1.
/// K defaults to the one of (T1 - T0) / 2 rounded down or up that also takes the saved CA index from
/// T0's to T1's. PASS when every value is bit for bit the same. <c>--emit ROOM:CA:RATE</c> (repeatable)
/// adds an emitter's smell walk (Map::AlterCAEmission) in DS room ROOM first, as a new agent does that
/// started emitting between the saves and did not move; on a CA that isn't navigable (light 1, heat 2)
/// it instead adds RATE to the room's input twice before each update of that CA. Smells (navigable CAs) compare the saved
/// emission sum E (Room +d4), not 1 - 1/(E + 1).
/// </summary>
sealed class CaCheck() : Command("ca", "the map's CA values")
{
    /// <summary>The map of a C2E save (a world folder or the save file).</summary>
    static SavedMap MapText(string path)
    {
        if (Directory.Exists(path)) path = Path.Combine(path, SaveImport.SaveFileName);
        return SaveExport.Map(SaveFile.Load(path), path);
    }

    public override int Run(string[] args)
    {
        string? t0 = null, t1 = null;
        int calls = -1, firstAdds = 2;
        bool verbose = false, env = false; int vmax = 3;
        var emits = new List<(int Room, int Ca, float Rate)>();
        var firstAt = new Dictionary<(int Room, int Ca), int>();
        var follow = new List<int>();
        string? followLog = null;
        var opts = Options()
            .Value("--map", "T0.json", "the map at the start", v => t0 = v)
            .Value("--against", "T1.json", "the map to compare with", v => t1 = v)
            .Int("--calls", "CA updates to run", v => calls = v)
            .Flag("-v", "show differing rooms", () => verbose = true)
            .Flag("-vv", "show all differing rooms", () => { verbose = true; vmax = 1000; })
            .Flag("--env", "add the save's own light/heat emitters", () => env = true)
            .Int("--first-adds", "adds before the first update", v => firstAdds = v)
            .Value("--first", "ROOM:CA:N", "N adds before the first update for that room's emitters", v =>
            {
                var q = v.Split(':');
                firstAt[(int.Parse(q[0]), int.Parse(q[1]))] = int.Parse(q[2]);
            })
            .Value("--follow", "CA", "which way to follow that CA from every room", v => follow.Add(int.Parse(v)))
            .Value("--follow-log", "FILE", "a live trace of the CA following calls to check", v => followLog = v)
            .Value("--emit", "ROOM:CA:RATE", "an emitter", v =>
            {
                var p = v.Split(':');
                emits.Add((int.Parse(p[0]), int.Parse(p[1]), float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture)));
            });
        if (opts.Parse(args) is int code) return code;
        if (t0 == null || t1 == null) { Console.Error.WriteLine("ca needs --map and --against (terrarium ca --help)"); return 2; }
        var w = C2EWorld.FromMap(1, MapText(t0));
        var end = C2EWorld.FromMap(1, MapText(t1));
        long tick0 = Tick(t0), tick1 = Tick(t1);
        if (calls < 0)
        {
            long dt = tick1 - tick0;
            calls = (int)(dt / 2);
            if ((w.CaPhase0 + calls) % 20 != end.CaPhase0) calls = (int)((dt + 1) / 2);
            if ((w.CaPhase0 + calls) % 20 != end.CaPhase0)
            { Console.WriteLine($"FAIL: ticks {tick0}..{tick1} and CA index {w.CaPhase0} -> {end.CaPhase0} don't fit"); return 1; }
        }
        // --env: the save's own light/heat emitters, as sources that were already there at T0. Its smell
        // emitters are left out: T0's saved field already holds their walk.
        if (env)
        {
            string sp = Directory.Exists(t0) ? Path.Combine(t0, SaveImport.SaveFileName) : t0;
            using var st = System.Text.Json.JsonDocument.Parse(SaveExport.State(SaveFile.Load(sp), sp).ToJsonString());
            foreach (var a in st.RootElement.GetProperty("agents").EnumerateArray())
            {   // the meso's light and heat sources: simple agents holding a CA and its rate (smells are in T0's field)
                int ca = a.GetProperty("ca").GetInt32();
                float rate = a.GetProperty("ca_rate").GetSingle();
                if (ca < 0 || rate == 0 || Automata.IsNavigable(ca)) continue;
                double cx = a.GetProperty("x").GetDouble() + a.GetProperty("w").GetDouble() / 2,
                       cy = a.GetProperty("y").GetDouble() + a.GetProperty("h").GetDouble() / 2;
                if (w.Map.RoomAt(cx, cy) is Room r) emits.Add((r.MapId, ca, rate));
                if (verbose) Console.WriteLine($"  save emitter ca {ca} at {cx:0.##},{cy:0.##}: room {w.Map.RoomAt(cx, cy)?.MapId ?? -1}");
            }
        }
        var inputs = new List<(Room Room, int Ca, float Rate, int First)>();
        foreach (var (room, ca, rate) in emits)
        {
            var r0 = w.Rooms.FirstOrDefault(r => r.MapId == room);
            if (r0 == null) { Console.WriteLine($"FAIL: no room {room} in the map"); return 1; }
            if (Automata.IsNavigable(ca)) w.Automata.AlterCaEmission(r0.Id, ca, rate);
            else inputs.Add((r0, ca, rate, firstAt.GetValueOrDefault((room, ca), firstAdds)));
        }
        for (int j = 0; j < calls; j++)
        {
            int ca = (w.CaPhase0 + j) % 20;
            // A light/heat emitter adds its rate to the room's input on both ticks its CA is the
            // map's index (Agent::HandleCA → Map::IncreaseCAInput). On the first update T0's saved
            // input may already hold an add, or a source made in the save's tick adds nothing
            // that tick (HandleCA's first call only sets it up): --first-adds N for all, --first
            // ROOM:CA:N for one room (default 2).
            foreach (var (r, c, rate, first) in inputs)
                if (c == ca)
                    for (int t = 0; t < (j == 0 ? first : 2); t++) r.CaInput += rate;
            w.Automata.UpdateMapCa(ca);
        }

        var other = end.Rooms.ToDictionary(r => r.MapId);
        int bad = 0, nonzero = 0, histBad = 0, histNonzero = 0;
        var perCa = new (int Bad, float MaxDiff, int MaxUlp)[20];
        foreach (var r in w.Rooms)
        {
            if (!other.TryGetValue(r.MapId, out var o)) { Console.WriteLine($"FAIL: room {r.MapId} missing at T1"); return 1; }
            for (int c = 0; c < 20; c++)
            {
                bool smell = Automata.IsNavigable(c);
                float a = smell ? r.Emission[c] : r.Ca[c], b = smell ? o.Emission[c] : o.Ca[c];
                if (b != 0f) nonzero++;
                if (BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b)) continue;
                bad++;
                int ulp = Math.Abs(BitConverter.SingleToInt32Bits(a) - BitConverter.SingleToInt32Bits(b));
                var p = perCa[c];
                perCa[c] = (p.Bad + 1, Math.Max(p.MaxDiff, Math.Abs(a - b)), Math.Max(p.MaxUlp, ulp));
                if (verbose && p.Bad < vmax) Console.WriteLine($"  room {r.MapId} CA {c}: ours {a:R}, DS {b:R} ({ulp} ulp)");
            }
            for (int c = 0; c < 20; c++)     // Room +0x124/+0x174, shifted by each update of the channel
                foreach (var (ha, hb, n) in new[] { (r.CaPrev[c], o.CaPrev[c], "+124"), (r.CaPrev2[c], o.CaPrev2[c], "+174") })
                {
                    if (hb != 0f) histNonzero++;
                    if (BitConverter.SingleToInt32Bits(ha) == BitConverter.SingleToInt32Bits(hb)) continue;
                    histBad++;
                    if (verbose && histBad <= vmax) Console.WriteLine($"  room {r.MapId} CA {c} history {n}: ours {ha:R}, DS {hb:R}");
                }
        }
        Console.WriteLine($"{w.Rooms.Count} rooms, ticks {tick0}..{tick1}, {calls} updates from CA {w.CaPhase0}; " +
                          $"{nonzero} nonzero values at T1");
        for (int c = 0; c < 20; c++)
            if (perCa[c].Bad > 0)
                Console.WriteLine($"  CA {c,2}: {perCa[c].Bad} rooms differ, max {perCa[c].MaxDiff:G4} ({perCa[c].MaxUlp} ulp)");
        foreach (int fc in follow)            // Map::WhichDirectionToFollowCA from every room on T1's field
        {
            var dirs = end.Rooms.Select(r => (r, d: end.Map.FollowCa(r, fc, true))).ToList();
            Console.WriteLine($"follow CA {fc}: " + string.Join(", ", dirs.GroupBy(x => x.d).OrderBy(g => g.Key).Select(g => $"dir {g.Key} x{g.Count()}")));
            foreach (var (r, d) in dirs.Where(x => x.d is >= 1 and <= 6))
                Console.WriteLine($"  room {r.MapId} -> dir {d}");
        }
        Console.WriteLine(histBad == 0 ? $"PASS: CA history (+124/+174) bit for bit ({histNonzero} nonzero)" : $"FAIL: {histBad} CA history values differ");
        bad += histBad;
        Console.WriteLine(bad == 0 ? "PASS: every CA value bit for bit" : $"FAIL: {bad} values differ");
        if (followLog != null)              // trace lines: room ca toward dir ret
        {
            int n = 0, wrong = 0;
            foreach (var line in File.ReadLines(followLog))
            {
                var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (f.Length < 4) continue;
                int room = int.Parse(f[0]), ca = int.Parse(f[1]), want = int.Parse(f[3]);
                var r = end.Rooms.FirstOrDefault(x => x.MapId == room);
                int got = r == null ? -1 : end.Map.FollowCa(r, ca, f[2] != "0");
                n++;
                if (got != want && wrong++ < 10) Console.WriteLine($"  room {room} CA {ca} toward {f[2]}: ours {got}, DS {want}");
            }
            Console.WriteLine(wrong == 0 ? $"PASS: {n} FollowCa calls match DS" : $"FAIL: {wrong} of {n} FollowCa calls differ");
            if (wrong > 0) return 1;
        }
        return bad == 0 ? 0 : 1;
    }

    static long Tick(string path) => MapText(path).WorldTick;
}
