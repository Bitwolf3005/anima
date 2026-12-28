namespace Anima.Terrarium;

/// <summary>
/// <c>terrarium dsread SAVE... [--json DIR]</c>: reads each C2E save, writes it back and compares the
/// decompressed archive byte for byte. With --json, writes the Nth save's tree to DIR/N.json
/// and the import's state document (<see cref="SaveExport.State"/>) to DIR/N.state.json.
/// <c>dsread SAVE --write OUT</c> writes the first save back to OUT as a whole save file, for DS to load.
/// <c>dsread SAVE --build DSDIR</c> loads the save into a world, builds the world header and map records back from it
/// (<see cref="SaveBuild"/>) and lists the fields that differ from the save's.
/// <c>dsread A --refs B</c> compares the targets of the creatures' float refs in two saves.
/// </summary>
sealed class SaveCheck() : Command("saveread", "the DS save reader and writer")
{
    /// <summary>The model of the archive's float numbering against the save's own numbers: receptors and emitters for the
    /// same locus must point at the same field in every creature (and organ loci at their own organ).</summary>
    static IEnumerable<string> FloatRefs(SaveFile save)
    {
        var seen = new Dictionary<(string, int, int, int), (string, int)>();
        foreach (var o in save.Objects.Where(o => (string)o["_class"]! == "Organ"))
        {
            var refs = ((List<object?>)o["emitters"]!).Cast<SaveFile.Rec>().Select(r => ("emitter", r))
                .Concat(((List<object?>)o["receptor_groups"]!).SelectMany(g => (List<object?>)g!)
                    .Select(x => ("receptor", ((SaveFile.Ref)x!).Target!)));
            foreach (var (kind, r) in refs)
            {
                int organ = (int)r["organ"]!, tissue = (int)r["tissue"]!, locus = (int)r["locus"]!;
                var p = (SaveFile.FloatPtr)r["locus_ref"]!;
                if (p.Owner == null) { yield return $"{kind} {organ} {tissue} {locus}: null"; continue; }
                if (organ == 2 && p.Owner != o && p.Key != "invalid_locus") yield return $"{kind} organ locus {locus} points outside its organ ({p.Key})";
                if (organ == 3)     // Organ::GetLocusAddress: the rate of reaction `tissue`, or the invalid locus
                {
                    var reactions = (List<object?>)o["reactions"]!;
                    if (tissue >= 0 && tissue < reactions.Count ? p.Key != "rate" || !ReferenceEquals(p.Owner, reactions[tissue]) : p.Key != "invalid_locus")
                        yield return $"{kind} reaction {tissue} of {reactions.Count}: points at {p.Key}";
                    continue;
                }
                var key = (kind, organ, tissue, locus);
                var target = (p.Key, p.Index);
                if (!seen.TryAdd(key, target) && seen[key] != target)
                    yield return $"{kind} locus {organ} {tissue} {locus}: {target} here, {seen[key]} before";
            }
        }
    }

    /// <summary><c>dsread A --refs B</c>: do the creatures' float refs (matched by UNID) name the same targets?
    /// Compares a built save with DS's re-save of it, which numbers the refs from its own pointers.</summary>
    static int Refs(SaveFile first, SaveFile second)
    {
        var ids = new Dictionary<SaveFile.Rec, long>(ReferenceEqualityComparer.Instance);
        Dictionary<long, SaveFile.Rec> Agents(SaveFile s)
        {
            var list = ((List<object?>)((SaveFile.Rec)s.World["agent_manager"]!)["agents"]!).Cast<List<object?>>()
                .Where(e => e[1] != null).ToDictionary(e => (long)(int)e[0]!, e => ((SaveFile.Ref)e[1]!).Target!);
            foreach (var (id, r) in list) ids[r] = id;
            return list;
        }
        var a = Agents(first);
        var b = Agents(second);
        static int Count(object? v) => v switch
        {
            SaveFile.FloatPtr p => p.Owner == null ? 0 : 1,
            SaveFile.Rec r => r.Values.Sum(Count),
            SaveFile.Ref { IsNew: true, Target: { } t } => Count(t),
            List<object?> l => l.Sum(Count),
            _ => 0,
        };
        int creatures = 0, refs = 0, wrong = 0;
        var others = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (unid, record) in a.Where(x => (string)x.Value["_class"]! == "SkeletalCreature"))
        {
            creatures++;
            refs += Count(record);
            if (!b.TryGetValue(unid, out var other)) { Console.WriteLine($"creature {unid} missing"); wrong++; continue; }
            foreach (var (field, found) in SaveDiff.Diff(record, other, "creature", r => ids.TryGetValue(r, out long id) ? id : null))
                if (field.EndsWith("_ref") || field.Contains("_refs")) { wrong++; Console.WriteLine($"{unid} {field}: {found.Count}, e.g. {found.Example}"); }
                else others.Add(field.EndsWith(".count") ? $"{field}={unid}:{found.Count}x({found.Example})" : field);
        }
        Console.WriteLine("other differing fields: " + string.Join(" ", others));
        Console.WriteLine($"{creatures} creatures, {refs} float refs, {wrong} differing fields");
        return wrong == 0 && refs > 0 ? 0 : 1;
    }

    public override int Run(string[] args)
    {
        var paths = new List<string>();
        string? dir = null, writeTo = null, buildDir = null, refsTo = null, diffTo = null;
        bool blank = false;
        var o = Options()
            .Args("SAVE...", "round trip each save (with --write/--build/--refs/--mapdiff: the one save)", paths)
            .Value("--json", "DIR", "write each save's JSON, state and map there", v => dir = v)
            .Value("--write", "OUT", "write the save to OUT, then round trip OUT", v => writeTo = v)
            .Value("--build", "DSDIR", "build the save from a terrarium world for DS", v => buildDir = v)
            .Flag("--blank", "with --build: build creatures' faculties without the template", () => blank = true)
            .Value("--refs", "SAVE", "compare float refs with another save", v => refsTo = v)
            .Value("--mapdiff", "SAVE", "the map fields that differ from another save", v => diffTo = v);
        if (o.Parse(args) is int code) return code;
        if (writeTo != null)
        {
            SaveFile.Load(paths[0]).Save(writeTo);
            paths = [writeTo];
        }
        if (buildDir != null)
        {
            BlankRecords.BlankFacultiesCheck = blank;
            return Build(paths[0], buildDir);
        }
        if (refsTo != null) return Refs(SaveFile.Load(paths[0]), SaveFile.Load(refsTo));
        if (diffTo != null)
        {   // the fields of the map record that differ between two saves
            var differ = SaveDiff.Diff(SaveFile.Load(paths[0]).World["map"], SaveFile.Load(diffTo).World["map"]);
            foreach (var (field, (count, example)) in differ) Console.WriteLine($"{field} ×{count}: {example}");
            Console.WriteLine($"mapdiff: {differ.Count} fields differ");
            return differ.Count == 0 ? 0 : 1;
        }
        int failed = 0;
        for (int n = 0; n < paths.Count; n++)
        {
            try
            {
                var save = SaveFile.Load(paths[n]);
                var original = SaveFile.Unpack(File.ReadAllBytes(paths[n])).Item2;
                var written = save.Serialize();
                var bad = FloatRefs(save).ToList();
                int at = original.AsSpan().CommonPrefixLength(written);
                bool same = at == original.Length && written.Length == original.Length && bad.Count == 0;
                if (!same) failed++;
                Console.WriteLine($"{(same ? "OK  " : "DIFF")} {save.Objects.Count} objects, {original.Length} bytes" +
                                  (same ? "" : $", written {written.Length}, first difference at 0x{at:x}") +
                                  (bad.Count == 0 ? "" : $", {bad.Count} float refs wrong: " + string.Join("; ", bad.Take(3))) + $"  {paths[n]}");
                if (dir == null) continue;
                File.WriteAllText(System.IO.Path.Combine(dir, $"{n}.json"), save.ToJson().ToJsonString());
                File.WriteAllText(System.IO.Path.Combine(dir, $"{n}.state.json"), SaveExport.State(save, paths[n]).ToJsonString());
            }
            catch (Exception e)
            {
                failed++;
                Console.WriteLine($"FAIL {e.Message}  {paths[n]}");
            }
        }
        Console.WriteLine($"{paths.Count - failed}/{paths.Count} saves round trip");
        return failed == 0 ? 0 : 1;
    }

    /// <summary><c>caos ... --ds-check</c>: builds a whole C2E save from a world that has run (<see cref="WorldSave.World"/>,
    /// with the save it was loaded from as the template), writes it, reads the bytes back and loads it again.</summary>
    public static int Built(C2EWorld w, string path, string? keep = null)
    {
        if (Directory.Exists(path)) path = System.IO.Path.Combine(path, SaveImport.SaveFileName);
        var template = SaveFile.Load(path);
        var scripts = new SaveScripts();
        var state = WorldFile.Save(w);
        var save = WorldSave.World(w, template, scripts);
        var failed = new List<string>();
        if (!state.AsSpan().SequenceEqual(WorldFile.Save(w))) failed.Add("building the save changed the world");
        var empty = scripts.Unfilled.ToList();
        if (empty.Count > 0)
        {
            Console.WriteLine("FAIL shared records pointed at but never filled: " + string.Join(", ", empty));
            return 1;
        }
        var written = save.Serialize();
        if (keep != null) save.Save(keep);
        var back = SaveFile.Parse(save.Header, written, "built save");
        if (!written.AsSpan().SequenceEqual(back.Serialize())) failed.Add("the read-back tree writes different bytes");

        var live = w.Agents.Where(a => !a.Garbage).ToList();
        var census = back.Census();
        int records = "SimpleAgent CompoundAgent Vehicle PointerAgent SkeletalCreature".Split(' ').Sum(c => census.GetValueOrDefault(c));
        if (records != live.Count) failed.Add($"{records} agent records for {live.Count} live agents");
        var manager = (SaveFile.Rec)back.World["agent_manager"]!;
        var before = ((List<object?>)((SaveFile.Rec)template.World["agent_manager"]!)["agents"]!)
            .OfType<List<object?>>().Select(e => (long)(int)e[0]!).ToHashSet();
        var now = ((List<object?>)manager["agents"]!).Cast<List<object?>>().Select(e => (long)(int)e[0]!).ToHashSet();
        long top = (int)manager["base_unique_id"]!;
        if (now.Max() > top) failed.Add($"base_unique_id {top} below UNID {now.Max()}");

        // and the terrarium loads what it wrote
        // the load reads genomes from Genetics beside the save: the source world's, and what eggs and creatures
        // made since the load carry
        // --ds-out: they go beside the kept save, for loading it in DS
        if (keep != null) SaveBuild.WriteGenomes(w, Directory.CreateDirectory(keep + ".genetics").FullName);
        var temp = Directory.CreateTempSubdirectory("save-check").FullName;
        try
        {
            var genetics = Directory.CreateDirectory(System.IO.Path.Combine(temp, "Genetics")).FullName;
            var source = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!, "Genetics");
            if (Directory.Exists(source))
                foreach (var f in Directory.GetFiles(source)) File.Copy(f, System.IO.Path.Combine(genetics, System.IO.Path.GetFileName(f)));
            SaveBuild.WriteGenomes(w, genetics);
            var file = System.IO.Path.Combine(temp, SaveImport.SaveFileName);
            save.Save(file);
            // build again from what was loaded, ahead of event 128, and compare the two builds
            SaveFile? again = null;
            var loaded = SaveImport.Load(file,w.GameFolder!.InstallDir,
                before: world => again = WorldSave.World(world, back, new SaveScripts())).World;
            RoundTrip(back, again!);
            static string Kinds(IEnumerable<Agent> agents) => string.Join(";", agents.Where(a => !a.Garbage)
                .Select(a => $"{a.Family} {a.Genus} {a.Species}").Order(StringComparer.Ordinal));
            if (Kinds(loaded.Agents) != Kinds(live)) failed.Add($"loads back as {loaded.Agents.Count(a => !a.Garbage)} agents, not the same classifiers");
        }
        finally { Directory.Delete(temp, true); }

        var made = live.Where(a => a.Caos != null && !before.Contains(a.Kind == Kind.Hand ? w.PointerUnid : a.Id)).ToList();
        Console.WriteLine($"ds-check: tick {w.Tick}, {written.Length} bytes, {live.Count} agents ({made.Count} made: " +
                          $"{made.Count(a => a.Caos!.A.Simple)} simple, {made.Count(a => !a.Caos!.A.Simple)} compound; " +
                          $"{before.Count(u => !now.Contains(u))} gone; {live.Count(a => a.Ports != null)} with ports)");
        foreach (var f in failed) Console.WriteLine($"FAIL {f}");
        Console.WriteLine(failed.Count == 0 ? "PASS" : "FAIL");
        return failed.Count == 0 ? 0 : 1;
    }

    /// <summary>Prints the fields that differ between a built save and the one built after loading it.</summary>
    static void RoundTrip(SaveFile first, SaveFile second)
    {
        var ids = new Dictionary<SaveFile.Rec, long>(ReferenceEqualityComparer.Instance);
        Dictionary<long, SaveFile.Rec> Agents(SaveFile s)
        {
            var list = ((List<object?>)((SaveFile.Rec)s.World["agent_manager"]!)["agents"]!).Cast<List<object?>>()
                .ToDictionary(e => (long)(int)e[0]!, e => ((SaveFile.Ref)e[1]!).Target!);
            foreach (var (id, r) in list) ids[r] = id;
            return list;
        }
        var a = Agents(first);
        var b = Agents(second);
        var differ = new SortedDictionary<string, (int Count, string Example)>(StringComparer.Ordinal);
        void Compare(object? x, object? y, string root)
        {
            foreach (var (field, found) in SaveDiff.Diff(x, y, root, r => ids.TryGetValue(r, out long id) ? id : null))
            {
                var (n, ex) = differ.GetValueOrDefault(field);
                differ[field] = (n + found.Count, ex ?? found.Example);
            }
        }
        foreach (var key in first.World.Keys.Where(k => k != "agent_manager" && !k.StartsWith('_')))
            Compare(first.World[key], second.World.GetValueOrDefault(key), key);
        foreach (var (unid, record) in a)
            if (b.TryGetValue(unid, out var other)) Compare(record, other, (string)record["_class"]!);
            else Console.WriteLine($"  round trip: agent {unid} gone after the load");
        foreach (var (field, (count, example)) in differ) Console.WriteLine($"  round trip {field}: {count}, e.g. {example}");
        Console.WriteLine($"round trip: {a.Count} agents compared, {differ.Count} fields differ");
    }

    static int Build(string path, string installDir)
    {
        var save = SaveFile.Load(path);
        // build from the world as read, before World::Load's event 128 (whose scripts lock themselves)
        SaveFile.Rec? map = null, header = null;
        var manager = (SaveFile.Rec)save.World["agent_manager"]!;
        var byUnid = ((List<object?>)manager["agents"]!).OfType<List<object?>>().Where(e => e[1] != null)
            .ToDictionary(e => (long)(int)e[0]!, e => (SaveFile.Ref)e[1]!);
        // agent references are to the loaded save's records; the built fields are then copied into them
        var records = new Dictionary<SaveFile.Rec, SaveFile.Rec>(ReferenceEqualityComparer.Instance);
        // creature records are laid over a second reading of the save, and compared with a third
        var patched = SaveFile.Load(path);
        var pristine = SaveFile.Load(path);
        static Dictionary<long, SaveFile.Ref> Agents(SaveFile s) => ((List<object?>)((SaveFile.Rec)s.World["agent_manager"]!)["agents"]!)
            .OfType<List<object?>>().Where(e => e[1] != null).ToDictionary(e => (long)(int)e[0]!, e => (SaveFile.Ref)e[1]!);
        var under = Agents(patched);
        var plain = Agents(pristine);
        var creatures = new SortedDictionary<string, (int Count, string Example)>(StringComparer.Ordinal);
        int compared = 0;
        // without it the load restores no skeletons, and every skeletal field would compare as copied (the load
        // takes the folder's body art)
        if (BodySprites.For(installDir) == null) throw new InvalidDataException($"no body sprites under {installDir}");
        SaveImport.Load(path,installDir, before: world =>
        {
            foreach (var a in world.Agents.Where(a => !a.Garbage && a.Kind == Kind.Creature))
            {
                if (a.Caos is not { } sa || !under.TryGetValue(sa.Unid, out var re)) continue;
                var record = re.Target!;
                CreatureSave.Creature(world, a.Id, record,
                    id => plain.GetValueOrDefault(id == C2EWorld.HandId ? world.PointerUnid : id));
                // the whole records, so that pointers to their own floats pair up; the agent part is compared below
                foreach (var (field, found) in SaveDiff.Diff(plain[sa.Unid].Target!, record, "creature").Where(x => !x.Key.StartsWith("creature.agent")))
                {
                    var (n, ex) = creatures.GetValueOrDefault(field);
                    creatures[field] = (n + found.Count, ex ?? found.Example);
                }
                compared++;
            }
            SaveFile.Ref? Agent(long id) => byUnid.GetValueOrDefault(id == C2EWorld.HandId ? world.PointerUnid : id);
            var scripts = new SaveScripts();
            map = WorldSave.Map(world);
            header = WorldSave.Header(world, Agent, scripts);
            foreach (var a in world.Agents.Where(a => !a.Garbage))
                if (a.Caos is { } sa && Agent(sa.Unid) is { Target: { } record })
                    records[record.TryGetValue("agent", out var inner) ? (SaveFile.Rec)inner! : record] =
                        WorldSave.Agent(world, a, Agent, scripts);
        });
        var camera = (SaveFile.Rec)save.World["main_camera"]!;
        var built = (SaveFile.Rec)header!["main_camera"]!;
        // a load installs the scripts afresh, so the slots ZAP emptied close up (DS does the same)
        ((List<object?>)((SaveFile.Rec)save.World["scriptorium"]!)["scripts"]!).RemoveAll(s => s == null);
        var differ = SaveDiff.Diff(save.World["map"], map);
        foreach (var (key, value) in header)
            foreach (var (field, found) in SaveDiff.Diff(save.World[key], value, key)) differ[field] = found;
        // the agents. DS keeps a stopped machine's leftovers and its free pool; we write them empty, so those are
        // left out of the comparison (both sides)
        var original = save.Serialize();
        var census = save.Census();
        foreach (var (record, built1) in records)
        {
            var machines = (List<object?>)record["rooms_ac8"]!;
            foreach (var m in machines.OfType<SaveFile.Ref>().Select(r => r.Target!))
            {
                var va = ((List<object?>)m["va"]!).Cast<SaveFile.Var>().Select(v => (object?)(v.Flag != 0 ? new SaveFile.Var(0, 0) : v));
                m["va"] = va.ToList();
                if ((int)m["state"]! != 0) continue;
                m["instr"] = 0;
                m["va"] = Enumerable.Repeat<object?>(new SaveFile.Var(0, 0), 100).ToList();
            }
            record["rooms_af8"] = new List<object?>();
            var old = new SaveFile.Rec();
            foreach (var k in built1.Keys) old[k] = record[k];
            foreach (var (field, (count, example)) in SaveDiff.Diff(old, built1, "agent"))
            {
                var (n, ex) = differ.GetValueOrDefault(field);
                differ[field] = (n + count, ex ?? example);
            }
        }
        foreach (var (field, (count, example)) in differ) Console.WriteLine($"  {field}: {count}, e.g. save/built {example}");
        Console.WriteLine($"{records.Count} of {byUnid.Count} agent records compared");
        save.World["map"] = map;
        foreach (var (key, value) in header) save.World[key] = value;
        foreach (var (record, built1) in records)
            foreach (var (k, v) in built1) record[k] = v;
        foreach (var (field, (count, example)) in creatures) Console.WriteLine($"  {field}: {count}, e.g. save/built {example}");
        Console.WriteLine($"{compared} creature records compared, {creatures.Count} fields differ");
        var written = save.Serialize();
        bool same = original.AsSpan().SequenceEqual(written);
        var after = save.Census();
        foreach (var k in census.Keys.Union(after.Keys))
            if (census.GetValueOrDefault(k) != after.GetValueOrDefault(k))
                Console.WriteLine($"  objects {k}: {census.GetValueOrDefault(k)} in the save, {after.GetValueOrDefault(k)} built");
        Console.WriteLine($"{differ.Count} fields differ; archive {(same ? "identical" : $"differs ({written.Length} bytes against {original.Length})")}");
        return same ? 0 : 1;
    }
}
