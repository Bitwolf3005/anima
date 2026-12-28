using System.Globalization;
using System.Text.Json;
using Anima.C2E.Caos;
using Anima.C2E.Life.Faculties;

namespace Anima.C2E.Game;

/// <summary>
/// A terrarium world from a C2E world save, through the document of <see cref="SaveExport"/>, on the map
/// it builds from the same save (its rooms hold the save's CA values, so each agent's saved
/// emission into its room is kept). Agents keep their DS UNIDs as ids; DS's pointer becomes the terrarium's hand.
/// What the terrarium can't hold yet is counted in <see cref="Result.Skipped"/>.
/// </summary>
public static class SaveImport
{
    /// <summary>The world the per-agent checks and the DS bootstrap start from: the map of the real C2E world save
    /// <c>ds-start</c> (user's baseline world, DS copy), only the hand in it.</summary>
    public static C2EWorld StartWorld(uint seed, string? game = null)
    {
        string path = Path.Combine(InstallDirs.For(GameInstall.InstallDir(game))[InstallDirs.Worlds], "ds-start", SaveFileName);
        return C2ELayer.Use(C2EWorld.FromMap(seed, SaveExport.Map(SaveFile.Load(path), path)));
    }

    public sealed record Result(C2EWorld World, SortedDictionary<string, int> Skipped);

    /// <summary>The engine's name for the save file in a world's folder.</summary>
    public const string SaveFileName = "SpaceAndAllThatIsOutThere";

    /// <summary><paramref name="savePath"/> is a C2E save or a world folder holding one.
    /// <paramref name="before"/>
    /// runs ahead of event 128; <paramref name="worldDir"/> is the new-folder check's.</summary>
    public static Result Load(string savePath, string installDir, uint seed = 1,
        Action<C2EWorld>? before = null, string? worldDir = null)
    {
        if (Directory.Exists(savePath)) savePath = Path.Combine(savePath, SaveFileName);
        var save = SaveFile.Load(savePath);
        string json = SaveExport.State(save, savePath).ToJsonString();     // the two documents, built in memory
        var map = SaveExport.Map(save, savePath);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.GetProperty("format").GetString() != "ds-save-export" || root.GetProperty("version").GetInt32() != 1)
            throw new InvalidDataException($"{savePath}: not a ds-save-export version 1");
        var skipped = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Skip(string what, int n = 1) { if (n > 0) skipped[what] = skipped.GetValueOrDefault(what) + n; }
        foreach (var c in root.GetProperty("cant_hold").EnumerateObject()) Skip("export: " + c.Name, c.Value.GetInt32());

        var w = C2ELayer.Use(C2EWorld.FromMap(seed, map));
        w.UseBodyArt(installDir);                                              // before any creature
        foreach (var e in w.Agents.Where(a => a.Kind == Kind.Emitter && !a.Garbage).ToList()) w.Kill(e);   // a map's own CA sources
        var caos = w.Caos = new C2ECaos(w, installDir);
        var cw = caos.World;
        cw.Eame["engine_no_auxiliary_bootstrap_1"] = CaosVar.Of(1);     // as Bootstrap.Install: an undocked DS world
        string genetics = root.GetProperty("genetics").GetString() ?? "";

        var world = root.GetProperty("world");
        uint tick = world.GetProperty("tick").GetUInt32();
        w.Tick = tick; cw.Tick = (int)tick;
        // the map's x5b24 is the CA the next update takes; ours is (CaPhase0 + Tick / 2) % 20
        w.CaPhase0 = (int)((w.CaPhase0 + 20 - tick / 2 % 20) % 20);
        if (world.GetProperty("paused").GetInt32() != 0) Skip("world paused");
        // name (+0x7B2C): not saved; World::Load sets it to the name it loaded the world under. World::Read: unique id (+0x7B4C), the calendar (+0x7AA8..+0x7AB4; World::Load's refresh from
        // the GAME variables then overwrites what they set)
        w.WorldName = world.GetProperty("name").GetString() ?? "";
        w.WorldUid = world.GetProperty("uid").GetString() ?? "";
        // World+0x7BB4: files PRAY IMPO moved to Porch/ (MoveFileToPorch)
        w.PorchFiles.Clear();
        if (root.TryGetProperty("porch_files", out var porch))
            foreach (var p in porch.EnumerateArray()) w.PorchFiles.Add(p.GetString() ?? "");
        w.Calendar.Seasons = world.GetProperty("seasons").GetInt32();
        w.Calendar.DaysPerSeason = world.GetProperty("days_per_season").GetInt32();
        w.Calendar.DayMinutes = world.GetProperty("day_minutes").GetInt32();
        w.Calendar.DaysPerYear = world.GetProperty("days_per_year").GetInt32();
        // the main camera (VISI, META, CMRX...); the saved view area is view position + display size. Then
        // World::Read's tail @0051EBF0: SetMetaRoom(current metaroom, the camera's world position, no centring)
        int trackUnid = 0;
        if (root.TryGetProperty("main_camera", out var cam))
        {
            w.Cameras.Main = CameraFrom(cam, out trackUnid);
            if (cam.TryGetProperty("metaroom", out var mr))
            {
                w.CurrentMetaroom = mr.GetInt32();
                if (w.Map.MetaRoomLocation(w.CurrentMetaroom, out int bx, out int by, out int bw, out int bh))
                    w.Cameras.Main.SetBackground(bx, by, bx + bw - 1, by + bh - 1);
                w.Cameras.SetMetaRoom(w.CurrentMetaroom, w.Cameras.Main.X, w.Cameras.Main.Y, false);
            }
            else Skip("main camera: no current metaroom in the export (re-export)");
            if (!cam.TryGetProperty("pan", out _)) Skip("main camera: no pan/TRCK state in the export (re-export)");
        }
        // remote cameras (camera parts): (camera, tracked UNID) resolved with the main camera's; export id → part
        var remoteTracks = new List<(MainCamera c, int unid)>();
        var remoteById = new Dictionary<int, (long agent, int part)>();
        var vmCameras = new List<(CaosMachine m, int id)>();

        // the scriptorium as the engine holds it (its own bytecode, which anima/c2e/Caos runs)
        cw.Scriptorium.Clear();
        // "ds": what only the C2E save keeps (a SaveFile loaded here, not part of the exported document), kept for writing it back
        var maps = default(JsonElement);
        if (root.TryGetProperty("ds", out var saveKept))
        {
            maps = saveKept.GetProperty("script_maps");
            w.SaveKept = saveKept.GetProperty("header").GetRawText();
        }
        int slot = 0;
        foreach (var s in root.GetProperty("scriptorium").EnumerateArray())
        {
            var c = s.GetProperty("c");
            var script = new MacroScript(c[0].GetInt32(), c[1].GetInt32(), c[2].GetInt32(), c[3].GetInt32(),
                Convert.FromHexString(s.GetProperty("code").GetString()!), s.GetProperty("source").GetString() ?? "");
            if (maps.ValueKind == JsonValueKind.Array)
                script.AddressMap = maps[slot++].EnumerateArray().Select(p => (p[0].GetInt32(), p[1].GetInt32())).ToList();
            cw.Scriptorium.Add(script);
        }

        // agents first, so that every reference resolves; the DS pointer is our hand
        var agents = root.GetProperty("agents").EnumerateArray().ToList();
        var idOf = new Dictionary<int, long>();
        long maxId = C2EWorld.HandId;
        foreach (var j in agents)
        {
            int unid = j.GetProperty("unid").GetInt32();
            var c = Cls(j);
            if (c is [2, 1, 1])
            {
                idOf[unid] = C2EWorld.HandId; w.PointerUnid = unid;
                // PointerAgent::Read @004AD200: the hotspot (+CC0) and the hover state (+CE6)
                if (j.GetProperty("raw").TryGetProperty("pointer", out var pt))
                {
                    if (pt.TryGetProperty("hotspot", out var hs)) (w.Pointer.HotX, w.Pointer.HotY) = (hs[0].GetSingle(), hs[1].GetSingle());
                    if (pt.TryGetProperty("u16_ce6", out var hv)) w.Pointer.Hover = hv.GetInt32();
                    if (pt.TryGetProperty("ce4", out var sc)) w.Pointer.ScanInput = sc.GetInt32() != 0;   // +CE4 (PURE)
                    if (pt.TryGetProperty("u8_cc9", out var mc)) w.Pointer.MouseClicks = mc.GetByte();          // +CC9 (MOUS)
                    if (pt.TryGetProperty("name", out var pn)) w.Pointer.Name = pn.GetString() ?? "hand";   // +CE8 (HAND)
                }
                continue;
            }
            if (unid == C2EWorld.HandId) throw new InvalidDataException($"agent {unid} has the hand's id");
            idOf[unid] = unid;
            maxId = Math.Max(maxId, unid);
        }
        // AgentManager::Read @004A1D40 restores ourBaseUniqueID; CreateUniqueAgentID increments it before use (older
        // exports without it: one past the highest UNID)
        w.NextId = root.TryGetProperty("base_unique_id", out var bu) ? bu.GetInt64() + 1 : maxId + 1;
        if (w.NextId >= 0x80000000L) w.NextId = 1;
        // AgentManager::Read @004A1D40 reads ourCategoryIdsForSmellIds (static @0060F748, 20 ints) after the agent list;
        // the creatures loaded below copy it into their motor faculty (AddCreature)
        if (root.TryGetProperty("smell_categories", out var smells))
            w.Smells.Set(smells.EnumerateArray().Select(e => e.GetInt32()).ToArray());
        // World::Read @0051EBF0: +0x7ABC (WPAU) as a 4-byte word, then the selected creature
        if (world.TryGetProperty("paused", out var pz)) w.WorldPaused = (pz.GetInt64() & 0xFF) != 0;   // the byte (MOV byte, CL)
        // World::Read @0051EBF0 reads the selected creature (World+0x7AC0) as a plain handle: no event 120 on load
        if (world.TryGetProperty("selected_creature", out var sel) && sel.GetInt32() is int su and not 0
            && idOf.TryGetValue(su, out long sid)) w.SelectedCreature = sid;
        ICaosAgent? Ref(JsonElement v)
        {
            int u = v.ValueKind == JsonValueKind.Object ? v.GetProperty("a").GetInt32() : v.GetInt32();
            return u != 0 && idOf.TryGetValue(u, out long id) ? caos.Of(id) : null;
        }
        CaosVar Var(JsonElement v)
        {
            if (v.TryGetProperty("i", out var i)) return CaosVar.Of(i.GetInt32());
            if (v.TryGetProperty("f", out var f)) return CaosVar.Of(f.GetSingle());
            if (v.TryGetProperty("s", out var s)) return CaosVar.Of(s.GetString() ?? "");
            return CaosVar.Of(Ref(v));
        }

        // A creature: built fresh from its own genome (slot 0) with its UNID; its saved state (age, chemicals, brain)
        // waits for step 6. An unborn one (between an egg's NEWC and BORN, found by the egg whose VM holds it) stays
        // off the map with an invalid position (Agent+0xC4C, C2EWorld.Park) and dreams (the hatch script ran
        // `drea 1`).
        w.NextUpdatePhase = 0;                                              // a fresh engine: its static starts at 0
        var withState = new List<Anima.C2E.Life.Creature>();             // creatures given their saved state, in save order
        void ImportCreature(JsonElement j, int unid, int[] c)
        {
            string mon = j.GetProperty("genomes")[0].GetString() ?? "";
            var egg = agents.FirstOrDefault(e => Cls(e) is [3, 4, _] && e.GetProperty("vms").EnumerateArray().Any(v =>
                v.GetProperty("va").EnumerateObject().Any(p => p.Value.TryGetProperty("a", out var r) && r.GetInt32() == unid)));
            ImportCreatureAgent(w, j, unid, c, genetics, idOf, egg.ValueKind == JsonValueKind.Object, s => Skip(s), withState);
        }

        var made = new List<(JsonElement J, Agent A)>();
        var madeCreatures = new List<(JsonElement J, Agent A)>();
        foreach (var j in agents)
        {
            int unid = j.GetProperty("unid").GetInt32();
            var c = Cls(j);
            if (c[0] == 4) { ImportCreature(j, unid, c); madeCreatures.Add((j, w.Get(unid)!)); continue; }
            Agent a;
            if (idOf[unid] == C2EWorld.HandId)
            {
                a = w.Get(C2EWorld.HandId)!;
                (a.X, a.Y) = (j.GetProperty("x").GetDouble(), j.GetProperty("y").GetDouble());
                // the hand keeps its own model; its CAOS side gets part 0's image range (the pose the PUPT vector is
                // indexed by) and the pick-up points
                var hs = caos.Of(a);
                if (j.GetProperty("parts").EnumerateArray().FirstOrDefault(p => p.GetProperty("n").GetInt32() == 0) is { ValueKind: JsonValueKind.Object } hp)
                {
                    hs.A.Parts[0] = new ImagePart(Path.GetFileNameWithoutExtension(hp.GetProperty("sprite").GetString() ?? ""),
                                                hp.GetProperty("first").GetInt32(), hp.GetProperty("count").GetInt32())
                    { Base = hp.GetProperty("base").GetInt32(), Image = hp.GetProperty("image").GetInt32() };
                    hs.A.Parts[0].RestoreAnim(hp.GetProperty("anim").EnumerateArray().Select(x => (byte)x.GetInt32()).ToArray(),
                                            hp.GetProperty("anim_index").GetInt32(), hp.GetProperty("frame_rate").GetInt32(),
                                            hp.GetProperty("frame_counter").GetInt32());
                }
                ImportPoints(hs, j);
                ReadHighlight(a, j);     // a norn can attend to the hand
                continue;
            }
            a = new Agent { Id = unid, Kind = C2EWorld.KindFor(c[0], c[1], c[2]), Family = c[0], Genus = c[1], Species = c[2],
                            // +CB0 (CATO) wins when >= 0 (GetCategoryIdOfAgent @00444150); older exports lack it
                            Category = j.TryGetProperty("cato", out var cato) && cato.GetInt32() >= 0
                                ? cato.GetInt32() : C2EWorld.CategoryFor(c[0], c[1]), Scripted = true,
                            X = j.GetProperty("x").GetDouble(), Y = j.GetProperty("y").GetDouble(),
                            W = j.GetProperty("w").GetDouble(), H = j.GetProperty("h").GetDouble(),
                            Attr = j.GetProperty("attr").GetInt32(), Bhvr = j.GetProperty("bhvr").GetInt32(),
                            Perm = j.GetProperty("perm").GetInt32(),
                            Ca = j.GetProperty("ca").GetInt32(), CaRate = j.GetProperty("ca_rate").GetSingle(),
                            EmitCa = j.GetProperty("emit_ca").GetInt32(), EmitRate = j.GetProperty("emit_rate").GetSingle(),
                            EmitRoom = EmitRoomOf(w, j) };   // +c3c: set only while emitting
            ReadPhysics(a, j);
            var vel = j.GetProperty("raw").GetProperty("vec_bb8");              // +BB8: VELX VELY
            (a.Vx, a.Vy) = (vel[0].GetSingle(), vel[1].GetSingle());
            a.Moving = j.GetProperty("raw").GetProperty("c10").GetInt32() == 0 && (a.Vx != 0 || a.Vy != 0 || a.Accg != 0);
            a.CaState = j.GetProperty("raw").GetProperty("c48").GetInt32();     // +C48, HandleCA's state (Agent::Read)
            a.Wall = j.GetProperty("raw").GetProperty("c14").GetInt32();      // +C14: WALL
            a.UpdateCount = j.GetProperty("raw").GetProperty("a90").GetInt32();  // +A90: Agent::Update count
            ReadLastSize(a, j);
            ReadCoreBox(a, j);
            ReadHighlight(a, j);
            ReadPresence(a, j);
            uint idum = w.Idum; w.Add(a); w.Idum = idum;
            a.Plane = j.GetProperty("plane").GetInt32();
            a.NormalPlane = j.TryGetProperty("normal_plane", out var np) && np.ValueKind == JsonValueKind.Number ? np.GetInt32() : a.Plane;
            a.Dying = j.GetProperty("dying").GetInt32() != 0;   // +B7D (Agent::Read): KILL OWNR, killed after its next turn
            if (j.GetProperty("raw").TryGetProperty("live_a8c", out var live)) a.Paused = live.GetInt32() == 0;   // +A8C (Agent::Read): PAUS
            if (a.Kind == Kind.Egg)
            {   // the genome in slot 1 (the egg's child); OV01 is the sex the egg layer chose
                var g = j.GetProperty("genomes");
                string mon = g.GetArrayLength() > 1 ? g[1].GetString() ?? "" : "";
                if (mon.Length > 0)
                    a.Egg = new ChildSlot { Moniker = mon, Genome = File.ReadAllBytes(Path.Combine(genetics, mon + ".gen")) };
            }
            else if (j.GetProperty("genomes").EnumerateArray().Any(g => (g.GetString() ?? "").Length > 0)) Skip("genome slots (not an egg)");
            made.Add((j, a));
        }

        // Agent::Read's CAOS-side fields, creatures included (their OVs, NAME vars and RNGE +C50 were dropped before s46)
        ScriptedAgent AgentFields(JsonElement j, Agent a)
        {
            var sa = caos.Of(a);
            foreach (var ov in j.GetProperty("ov").EnumerateObject()) sa.OV[int.Parse(ov.Name)].Set(Var(ov.Value));
            foreach (var n in j.GetProperty("names").EnumerateObject()) sa.Names[n.Name] = Var(n.Value);
            sa.A.Range = j.GetProperty("rnge").GetSingle();
            sa.A.Simple = j.GetProperty("cls").GetString() == "SimpleAgent";
            if (j.GetProperty("raw").TryGetProperty("c54", out var c54)) sa.A.PixelPerfect = c54.GetInt32() != 0;   // Agent+C54 (TRAN), Agent::Read
            sa.A.ImportClick(j);
            return sa;
        }
        // Agent::Read's timer and machines, for every agent (creatures included)
        void Machines(JsonElement j, Agent a, ScriptedAgent sa) =>
            RestoreMachines(cw, j, a, sa, Ref, Var, s => Skip(s), vmCameras, false);
        if (root.TryGetProperty("ds", out var dsAgents) && dsAgents.TryGetProperty("agents", out var keptAgents))
            foreach (var k in keptAgents.EnumerateObject())
                if (idOf.TryGetValue(int.Parse(k.Name), out long kid) && w.Get(kid) is { } kept) caos.Of(kept).SaveKept = k.Value.GetRawText();
        if (root.TryGetProperty("ds", out var savePorts) && savePorts.TryGetProperty("ports", out var ports))
            ImportPorts(w, idOf, ports);
        foreach (var (j, a) in madeCreatures) AgentFields(j, a);
        foreach (var (j, a) in made)
        {
            var sa = AgentFields(j, a);
            sa.A.FloatWith = Ref(j.GetProperty("float_with")) is ScriptedAgent fw ? fw.A.Id : 0;
            // +0xB6C (2 = floating) and the float position +0xBD4 (the export's null is Agent::Init's -9876); +0xC4C
            var araw = j.GetProperty("raw");
            a.Floating = araw.GetProperty("b6c").GetInt32() == 2;
            if (j.GetProperty("floating") is { ValueKind: JsonValueKind.Array } fp) (a.FloatX, a.FloatY) = (fp[0].GetSingle(), fp[1].GetSingle());
            if (araw.GetProperty("c4c").GetInt32() != 0) a.InvalidPosition = true;
            long carrier = j.GetProperty("carried?_b74").GetInt32() is int cu and not 0 && idOf.TryGetValue(cu, out long cid) ? cid : 0;
            a.Carrier = carrier;
            if (j.TryGetProperty("cabin", out var cab) && cab.ValueKind == JsonValueKind.Object)
            {
                var box = cab.GetProperty("box");
                var v = sa.A.Vehicle = new Cabin { Left = box[0].GetSingle(), Top = box[1].GetSingle(), Right = box[2].GetSingle(),
                                                 Bottom = box[3].GetSingle(), Plane = cab.GetProperty("plane").GetInt32(),
                                                 Capacity = cab.GetProperty("capacity").GetInt32(), Cabv = cab.GetProperty("cabv").GetInt32() };
                foreach (var p in cab.GetProperty("passengers").EnumerateArray())
                    if (idOf.TryGetValue(p.GetInt32(), out long pid)) v.Passengers.Add(pid); else Skip("passenger not imported");
            }
            foreach (var p in j.GetProperty("parts").EnumerateArray())
            {
                int n = p.GetProperty("n").GetInt32();
                var rel = p.GetProperty("rel");
                string sprite = Path.GetFileNameWithoutExtension(p.GetProperty("sprite").GetString() ?? "");
                var part = new ImagePart(sprite, p.GetProperty("first").GetInt32(), p.GetProperty("count").GetInt32(),
                                         rel[0].GetDouble(), rel[1].GetDouble())
                {
                    Base = p.GetProperty("base").GetInt32(), Image = p.GetProperty("image").GetInt32(),
                    Plane = n == 0 ? 0 : p.GetProperty("rel_plane").GetInt32(),
                };
                ImportClone(part, sa.SaveKept, n);
                // EntityImage +0x244/+0x248 (ALPH), exported only when on
                if (p.TryGetProperty("raw", out var pra) && pra.TryGetProperty("alpha", out var al)) (part.AlphaOn, part.Alpha) = (true, al.GetInt32());
                // CompoundPart+4 (TRAN; PAT: BUTT's option), exported only when off
                if (p.TryGetProperty("raw", out var praw) && praw.TryGetProperty("pixel_perfect", out var ppx)) part.PixelPerfect = ppx.GetInt32() != 0;
                if (p.TryGetProperty("raw", out var prh) && prh.TryGetProperty("hidden", out var hid)) part.Hidden = hid.GetInt32() != 0;   // SHOW 0 (+1ec)
                if (p.TryGetProperty("button", out var b) && b.ValueKind == JsonValueKind.Object)
                {
                    part.ButtonMessage = b.GetProperty("message").GetInt32();
                    var px = b.GetProperty("pixel");
                    part.ButtonPixel = px.ValueKind == JsonValueKind.True || px.ValueKind == JsonValueKind.Number && px.GetInt32() != 0;
                    // UIButton::Read @004B5410: the own (+0x30) and hover (+0x40) animations; +0x4C (hovering) starts at 0
                    static byte[] Bytes(JsonElement b, string k) => b.TryGetProperty(k, out var e) && e.ValueKind == JsonValueKind.Array
                        ? e.EnumerateArray().Select(x => (byte)x.GetInt32()).ToArray() : [];
                    part.HoverAnim = Bytes(b, "hover_anim");
                    part.ButtonAnim = Bytes(b, "anim");
                }
                if (p.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.Object)
                {   // UITextPart::Read @004B6290: attributes, text, font, lines, pages, page as saved; the raw text
                    // (+0x58) re-parsed only for its CharStyles, the saved +0x28 kept. UIText's (PAT: TEXT) cursor/focus not kept.
                    var tp = part.Text = new TextPart
                    {
                        Format = t.GetProperty("attributes").EnumerateArray().Select(x => unchecked((int)x.GetInt64())).ToArray(),
                        Text = t.GetProperty("text").GetString() ?? "", Font = t.GetProperty("font").GetString() ?? "",
                        CurrentPage = unchecked((int)t.GetProperty("page").GetInt64()),
                    };
                    if (t.TryGetProperty("raw_text", out var rt)) tp.RawText = rt.GetString() ?? "";
                    if (t.TryGetProperty("lines", out var tl))
                        foreach (var l in tl.EnumerateArray())
                            tp.Lines.Add(new(unchecked((int)l[0].GetInt64()), unchecked((int)l[1].GetInt64()), unchecked((int)l[2].GetInt64())));
                    if (t.TryGetProperty("pages", out var tg))
                        foreach (var g in tg.EnumerateArray()) tp.Pages.Add(new(unchecked((int)g[0].GetInt64()), unchecked((int)g[1].GetInt64())));
                    if (t.TryGetProperty("message", out var tmsg))
                    {   // UIText::Read: entry flag and focus (RestoreFocusState @0055F8D0) kept for FCUS, the cursor index, the message (+0xB4, Enter).
                        tp.Entry = true;
                        tp.Message = unchecked((int)tmsg.GetInt64());
                        tp.Focused = t.TryGetProperty("focus", out var fc) && fc.GetInt64() != 0;
                        if (t.TryGetProperty("cursor", out var cpos)) tp.Cursor = unchecked((int)cpos.GetInt64());   // +0xB0
                    }
                }
                var anim = p.GetProperty("anim").EnumerateArray().Select(x => (byte)x.GetInt32()).ToArray();
                part.RestoreAnim(anim, p.GetProperty("anim_index").GetInt32(), p.GetProperty("frame_rate").GetInt32(),
                                 p.GetProperty("frame_counter").GetInt32());
                if (p.TryGetProperty("camera", out var pc) && pc.ValueKind == JsonValueKind.Object)
                {
                    var c = part.Camera = CameraFrom(pc, out int tu);
                    c.Remote = true;
                    if (w.Cameras.Main != null) (c.ScreenW, c.ScreenH) = (w.Cameras.Main.ScreenW, w.Cameras.Main.ScreenH);   // the window's
                    (c.SurfaceW, c.SurfaceH) = (pc.GetProperty("surface")[0].GetInt32(), pc.GetProperty("surface")[1].GetInt32());
                    (c.ScaleX, c.ScaleY) = (pc.GetProperty("scale")[0].GetSingle(), pc.GetProperty("scale")[1].GetSingle());
                    if (pc.TryGetProperty("sprite_rect", out var sr))
                        for (int k = 0; k < 4; k++) c.SpriteRect[k] = sr[k].GetInt32();
                    // the background: the metaroom at its own view position (RemoteCamera::GetMetaRoom)
                    if (w.Map.MetaRoomIdAt(c.X, c.Y, out int rm) && w.Map.MetaRoomLocation(rm, out int bx, out int by, out int bw, out int bh))
                        c.SetBackground(bx, by, bx + bw - 1, by + bh - 1);
                    if (tu != 0) remoteTracks.Add((c, tu));
                    remoteById[pc.GetProperty("id").GetInt32()] = (a.Id, n);
                }
                sa.A.Parts[n] = part;
            }
            if (sa.A.Parts.TryGetValue(0, out var p0)) a.Pose = p0.Pose;
            ImportPoints(sa, j);
            Machines(j, a, sa);
        }
        foreach (var (j, a) in madeCreatures) Machines(j, a, caos.Of(a));

        foreach (var (m, id) in vmCameras)
            if (remoteById.TryGetValue(id, out var ap)) (m.CamAgent, m.CamPart) = (caos.Of(ap.agent), ap.part);
            else Skip("VM SCAM camera not found");
        // MainCamera::Read @0057ECC0 restores the remote camera list in its saved order (the main camera
        // carries the list, so loaded cameras must be put on it), so loaded cameras are Render()ed like new ones
        if (root.TryGetProperty("main_camera", out var mcam) && mcam.TryGetProperty("remote", out var rl))
            foreach (var rid in rl.EnumerateArray())
                if (remoteById.TryGetValue(rid.GetInt32(), out var ap)) w.Cameras.RemoteList.Add((ap.agent, ap.part));
                else Skip("remote camera list entry not found");

        // Creature::OwnRead ends with SensoryFaculty::ResolveFriendAndFoe @00446A90: the saved friend handles are valid,
        // so each such slot's last-seen age becomes the creature's age (and lost ones are looked up by moniker)
        foreach (var cr in withState) cr.ResolveFriendAndFoe();
        cw.Game.Clear();      // the save's map replaces World::Init's
        foreach (var g in root.GetProperty("game_vars").EnumerateObject()) cw.Game[g.Name] = Var(g.Value);
        // the HistoryStore, every field: each record's events, genus (raw; HIST GNUS adds 1),
        // mutations, crossovers, gender, variant, name, warp veteran. Written straight into the store, so no script 127
        // runs for them (as on a DS load). Exports from before s51 have only type/mon1/mon2/tage/wtik and gend.
        if (root.TryGetProperty("histories", out var hists))
        {
            // AddCreature (Construct) made records for the loaded creatures; the save's store replaces them
            w.HistoryStore.Clear();
            foreach (var hp in hists.EnumerateObject())
            {
                var h = hp.Value;
                var evs = w.Histories[hp.Name] = new();
                var hi = w.HistoryStore.Infos[hp.Name] = new HistoryStore.HistoryInfo();
                foreach (var e in h.GetProperty("events").EnumerateArray())
                {
                    evs.Add(((LifeEventType)e[0].GetInt32(), e[1].GetString()!, e[2].GetString()!));
                    var li = new HistoryStore.LifeEventInfo { Wtik = e[4].GetUInt32(), Tage = e[3].GetInt32() };
                    if (e.GetArrayLength() >= 14)
                    {
                        li.Rtim = e[5].GetInt32(); li.Cage = e[6].GetInt32();
                        li.Utxt = e[7].GetString()!; li.Foto = e[8].GetString()!; li.Wnam = e[9].GetString()!;
                        li.Wuid = e[10].GetString()!; li.Netu = e[11].GetString()!; li.X84 = e[12].GetInt32() != 0;
                        li.S88 = e[13].GetString()!;
                    }
                    hi.Events.Add(li);
                }
                w.HistoryGeneticData[hp.Name] = (h.GetProperty("gnus").GetInt32(), h.GetProperty("mute").GetInt32(), h.GetProperty("cros").GetInt32());
                hi.Gender = h.GetProperty("gend").GetInt32();
                if (h.TryGetProperty("vari", out var vari))
                {
                    hi.Variant = vari.GetInt32(); hi.Name = h.GetProperty("name").GetString()!;
                    hi.WarpVeteran = h.GetProperty("wvet").GetInt32() != 0; hi.X44 = h.GetProperty("x44").GetInt32() != 0;
                    hi.S34 = h.GetProperty("s34").GetString()!;
                }
            }
        }
        // MessageQueue: the delayed list (time = the tick due), then the immediate FIFO. An export made before they
        // were named that way ("queued"/"pending", the wrong way round) has its messages skipped.
        foreach (var list in root.GetProperty("messages").EnumerateObject())
        {
            if (list.Name is not ("delayed" or "immediate")) { Skip("message (old export)", list.Value.GetArrayLength()); continue; }
            foreach (var m in list.Value.EnumerateArray())
                if (Ref(m.GetProperty("to")) is ICaosScripted to)
                    cw.RestoreMessage(to, Var(m.GetProperty("from_")).Agent, m.GetProperty("message").GetInt32(),
                        Var(m.GetProperty("p1")), Var(m.GetProperty("p2")),
                        list.Name == "delayed" ? m.GetProperty("time").GetInt32() : null);
                else Skip("message: receiver not imported");
        }
        // The update list after a load: AgentManager::Write @004A1C10 walks ourAgentList front to back,
        // AgentManager::Read @004A1D40 inserts each agent at the front, so a loaded world updates in reverse file
        // order (the oldest first in a C2E save). Ours updates from the end of Agents, so Agents takes the file order;
        // an agent the file doesn't list (none expected) goes last, i.e. updates first.
        if (root.TryGetProperty("list_order", out var lo))
        {
            var pos = new Dictionary<long, int>();
            foreach (var u in lo.EnumerateArray()) if (idOf.TryGetValue(u.GetInt32(), out long id)) pos.TryAdd(id, pos.Count);
            var sorted = w.Agents.Select((a, i) => (a, i)).OrderBy(t => pos.TryGetValue(t.a.Id, out int p) ? p : int.MaxValue)
                .ThenBy(t => t.i).Select(t => t.a).ToList();
            w.Agents.Clear();
            w.Agents.AddRange(sorted);
        }
        // Agent::Read @004923F0 adds a floating agent to the camera's list as it is read (approx: the list order, not
        // the archive's object order); then the tracked agent (Camera::Read)
        foreach (var a in w.Agents) if (a.Floating) a.FloatSeq = ++w.Floaters.NextSeq;
        if (w.Cameras.Main != null && trackUnid != 0)
        {
            if (idOf.TryGetValue(trackUnid, out long tid)) w.Cameras.Main.Track = tid;
            else Skip("main camera: tracked agent not imported");
        }
        foreach (var (c, u) in remoteTracks)
            if (idOf.TryGetValue(u, out long tid)) c.Track = tid; else Skip("remote camera: tracked agent not imported");
        w.Automata.ClearSmellField();               // Room::Read @00518660 zeroes the smells, Agent::Read resets navigable emitters
        if (world.TryGetProperty("installed_folders", out var folders))   // World::Read's new-folder check
        {
            foreach (var f in folders.EnumerateArray()) w.InstalledFolders.Add(f.GetString()!);
            var choice = world.GetProperty("no_aux_bootstrap");
            for (int n = 0; n < 2; n++) w.NoAuxBootstrap[n] = choice[n].ValueKind == JsonValueKind.Number ? choice[n].GetInt32() : -1;
            foreach (var r in Bootstrap.CheckNewFolders(w, installDir, worldDir))
                if (r.Status.StartsWith("stopped")) Skip($"new folder {r.Folder}/{r.File} {r.Status}");
        }
        w.RefreshFromGameVariables();      // World::Load @005207A0, after the read
        before?.Invoke(w);
        w.WorldLoaded();
        return new Result(w, skipped);
    }

    /// <summary>A DS room id (Room.MapId) as the terrarium's room index. An agent outside every room keeps a stale
    /// +c3c (a heap pointer in ds-start: the 3 5/6/7 smells above the ship, the off-map creature): no room.</summary>
    /// <summary>A Camera from the export (main or remote; Camera::Read @0057BB90): view area, position, display cap, then
    /// the pan and TRCK state when present; the tracked agent's UNID comes back to be resolved later.</summary>
    static MainCamera CameraFrom(JsonElement cam, out int trackUnid)
    {
        int[] Ints(string k) => cam.GetProperty(k).EnumerateArray().Select(v => v.GetInt32()).ToArray();
        var disp = cam.TryGetProperty("display", out var d) ? new[] { d[0].GetInt32(), d[1].GetInt32() } : new[] { -1, -1 };
        var c = MainCamera.FromSave(Ints("view_area"), Ints("view_position"), disp[0], disp[1]);
        trackUnid = 0;
        if (!cam.TryGetProperty("pan", out _)) return c;
        var p = Ints("pan");
        (c.PanStepX, c.PanStepY, c.PanLeftX, c.PanLeftY, c.PanMovedX, c.PanMovedY) = (p[0], p[1], p[2], p[3], p[4], p[5]);
        var t = Ints("track_args");
        (c.TrackXPct, c.TrackYPct, c.TrackStyle, c.TrackTransition) = (t[0], t[1], t[2], t[3]);
        (c.TrackCheckX, c.TrackCheckY, c.TrackMetaroom, c.TrackInRect) = (t[4], t[5], t[6], t[7] != 0);
        trackUnid = cam.GetProperty("track").GetInt32();
        return c;
    }

    static int RoomIndex(C2EWorld w, int mapRoom) => w.Rooms.FirstOrDefault(r => r.MapId == mapRoom)?.Id ?? -1;

    /// <summary>PUPT (+0xB38) and PUHL (+0xB28) per pose, (-1, -1) unset (SaveExport "pupt"/"puhl"; older exports
    /// have none). The saved floats are whole numbers (PUPT/PUHL take integers).</summary>
    /// <summary>Agent +c3c, the room its navigable walk went into, only while +c44 (that walk's CA is navigable) is set:
    /// ours keeps +c44 as <c>EmitRoom >= 0</c>.</summary>
    /// <summary>Agent+0xC58/+0xC5C (Agent::Read: the 6th and 7th words of raw.c80_c5c, float bits): last tick's size.</summary>
    /// <summary>ACCG and the AERO/ELAS/FRIC integers, then the saved factors as stored (+BF8 fric, +BFC elas, +C00 aero:
    /// Agent::Read reads them, it doesn't recompute; the ctor's FRIC 100 default is 0.0, a CAOS FRIC 100 is 1.49e-8).</summary>
    /// <summary>Part <paramref name="n"/>'s ClonedEntityImage bitmaps from the agent's kept records (SaveFile.ClonedImage):
    /// a compound's "parts" entity, or a simple agent's "image". A text part's "cloned_image" is not its entity.</summary>
    static void ImportClone(ImagePart part, string saveKept, int n)
    {
        if (!saveKept.Contains("\"ClonedEntityImage\"")) return;
        using var doc = JsonDocument.Parse(saveKept);
        var kept = doc.RootElement;
        JsonElement image;
        if (kept.TryGetProperty("parts", out var ps) && ps.TryGetProperty(n.ToString(CultureInfo.InvariantCulture), out var p))
            image = p.GetProperty("entity").GetProperty("$o");
        else if (n != 0 || !kept.TryGetProperty("image", out image)) return;
        if (image.GetProperty("_class").GetString() != "ClonedEntityImage") return;
        part.CloneBase = image.GetProperty("clone_base").GetInt32();
        part.CloneRgb565 = (image.GetProperty("flags").GetInt32() & 1) != 0;
        part.Cloned = image.GetProperty("frames").EnumerateArray()
            .Select(f => (f.GetProperty("w").GetInt32(), f.GetProperty("h").GetInt32(), f.GetProperty("pixels").GetProperty("$b").GetBytesFromBase64()))
            .ToArray();
    }

    static void ReadPhysics(Agent a, JsonElement j)
    {
        a.SetPhysics(j.GetProperty("accg").GetSingle(), j.GetProperty("aero").GetInt32(),
                     j.GetProperty("elas").GetInt32(), j.GetProperty("fric").GetInt32());
        if (j.TryGetProperty("imsk", out var imsk)) a.Imsk = imsk.GetInt32();          // +A98 (IMSK)
        if (!j.TryGetProperty("raw", out var raw) || !raw.TryGetProperty("bf8", out var bf8)) return;
        static double F(JsonElement e) => BitConverter.UInt32BitsToSingle((uint)e.GetInt64());
        (a.Fric, a.Elas, a.Aero) = (F(bf8), F(raw.GetProperty("bfc")), F(raw.GetProperty("c00")));
    }

    /// <summary>+0xC80 (c80_c5c[0]) and the highlight box's flag and colour, +18..+24 (x18).</summary>
    static void ReadHighlight(Agent a, JsonElement j)
    {
        if (!j.TryGetProperty("raw", out var raw)) return;
        if (raw.TryGetProperty("c80_c5c", out var c80) && c80.GetArrayLength() > 0) a.HighlightDrawn = c80[0].GetInt64() != 0;
        if (!raw.TryGetProperty("x18", out var hl) || hl.GetArrayLength() != 4) return;
        a.Highlighted = hl[0].GetInt64() != 0;
        (a.HighlightRed, a.HighlightGreen, a.HighlightBlue) =
            (unchecked((int)hl[1].GetInt64()), unchecked((int)hl[2].GetInt64()), unchecked((int)hl[3].GetInt64()));
    }

    /// <summary>Agent::Read's core fields: the box (+C70..+C7C), the core size (+C68/+C6C, float bits in c83_c6c[2..3]) and
    /// DCOR's flag (low byte of +BC0). Call after the agent's W and H are set (their setters write the core size).</summary>
    static void ReadCoreBox(Agent a, JsonElement j)
    {
        var raw = j.GetProperty("raw");
        if (!raw.TryGetProperty("box_c70", out var box) || box.GetArrayLength() < 4 || !raw.TryGetProperty("c83_c6c", out var c)) return;
        a.SetCoreBox(box[0].GetSingle(), box[1].GetSingle(), box[2].GetSingle(), box[3].GetSingle());
        a.CoreW = BitConverter.Int32BitsToSingle(unchecked((int)c[2].GetInt64()));
        a.CoreH = BitConverter.Int32BitsToSingle(unchecked((int)c[3].GetInt64()));
        if (raw.TryGetProperty("bc0", out var bc0)) a.ShowCore = (bc0.GetInt64() & 0xFF) != 0;
    }

    static void ReadLastSize(Agent a, JsonElement j)
    {
        if (!j.GetProperty("raw").TryGetProperty("c80_c5c", out var v) || v.GetArrayLength() < 7) return;
        // +0x29C the controlled sound's name (four characters, low byte first; 0 none) and +0x2A0 its loop flag
        uint name = unchecked((uint)v[3].GetInt64());
        a.SoundName = name == 0 ? "" : System.Text.Encoding.Latin1.GetString(BitConverter.GetBytes(name)).TrimEnd('\0');
        a.SoundLoop = v[4].GetInt64() != 0;
        a.Mirrored = v[1].GetInt64() != 0;      // +0xC81, MIRA; the parts' flips aren't saved
        a.LastW = BitConverter.Int32BitsToSingle(unchecked((int)v[5].GetInt64()));
        a.LastH = BitConverter.Int32BitsToSingle(unchecked((int)v[6].GetInt64()));
    }

    /// <summary>Agent::Read's Presence block (raw.presence, hex of the archive bytes; exports before s109 have none).
    /// A block equal to a fresh Presence's is left unmaterialised (Agent.Rot is lazy).</summary>
    static void ReadPresence(Agent a, JsonElement j)
    {
        if (!j.GetProperty("raw").TryGetProperty("presence", out var hex)) return;
        var bytes = Convert.FromHexString(hex.GetString()!);
        using var fresh = new MemoryStream();
        using (var bw = new BinaryWriter(fresh, System.Text.Encoding.Default, true)) new Presence(a).Write(bw);
        if (fresh.ToArray().AsSpan().SequenceEqual(bytes)) return;
        using var br = new BinaryReader(new MemoryStream(bytes));
        a.Rot.Read(br, 0x16);
    }

    static int EmitRoomOf(C2EWorld w, JsonElement j) =>
        j.GetProperty("raw").GetProperty("c44").GetInt32() == 0 ? -1 : RoomIndex(w, j.GetProperty("emit_room").GetInt32());

    static void ImportPoints(ScriptedAgent sa, JsonElement j)
    {
        foreach (var (key, d) in new[] { ("pupt", sa.A.PickupPoints), ("puhl", sa.A.HandlePoints) })
        {
            d.Clear();
            if (!j.TryGetProperty(key, out var v)) continue;
            int k = 0;
            foreach (var p in v.EnumerateArray()) d[k++] = ((int)p[0].GetSingle(), (int)p[1].GetSingle());
        }
    }

    /// <summary>The PortBundles from <c>ds.ports</c> (SaveExport.Ports). An output's listener list is in connection order and
    /// gives its inputs their source.</summary>
    static void ImportPorts(C2EWorld w, Dictionary<int, long> idOf, JsonElement ports)
    {
        var links = new List<(OutputPort Out, int Unid, int Index)>();
        var inputs = new Dictionary<(int, int), InputPort>();
        foreach (var k in ports.EnumerateObject())
        {
            int unid = int.Parse(k.Name, CultureInfo.InvariantCulture);
            if (!idOf.TryGetValue(unid, out long id) || w.Get(id) is not { } a) continue;
            var pb = a.Ports = new PortBundle();
            foreach (var j in k.Value.GetProperty("in").EnumerateArray())
            {
                if (j.ValueKind == JsonValueKind.Null) { pb.Inputs.Add(null); continue; }
                var p = new InputPort
                {
                    Owner = id, Name = j[0].GetString()!, Description = j[1].GetString()!, X = j[2].GetSingle(), Y = j[3].GetSingle(),
                    Message = j[4].GetInt32(), Countdown = j[5].GetInt32(),
                };
                inputs[(unid, pb.Inputs.Count)] = p;
                pb.Inputs.Add(p);
            }
            foreach (var j in k.Value.GetProperty("out").EnumerateArray())
            {
                if (j.ValueKind == JsonValueKind.Null) { pb.Outputs.Add(null); continue; }
                var p = new OutputPort { Owner = id, Name = j[0].GetString()!, Description = j[1].GetString()!, X = j[2].GetSingle(), Y = j[3].GetSingle() };
                pb.Outputs.Add(p);
                foreach (var l in j[4].EnumerateArray())
                    if (l.ValueKind != JsonValueKind.Null) links.Add((p, l[0].GetInt32(), l[1].GetInt32()));
            }
        }
        foreach (var (o, unid, index) in links)
            if (inputs.TryGetValue((unid, index), out var i)) i.Connect(o);
    }

    /// <summary>Agent::Read's timer and the whole machine stack, bottom to top (CALL and collisions push machines), for a world
    /// save's agent or a CREA chunk's creature (PRAY IMPO). <paramref name="lenient"/>: a machine whose script this world
    /// doesn't have is left stopped instead of failing the load.</summary>
    internal static void RestoreMachines(CaosWorld cw, JsonElement j, Agent a, ScriptedAgent sa, Func<JsonElement, ICaosAgent?> Ref,
        Func<JsonElement, CaosVar> Var, Action<string> Skip, List<(CaosMachine m, int id)> vmCameras, bool lenient)
    {
        sa.Scripts.TimerPeriod = j.GetProperty("timer_period").GetInt32();
        sa.Scripts.TimerCount = j.GetProperty("timer_count").GetInt32();

        var vms = j.GetProperty("vms");
        for (int depth = 0; depth < vms.GetArrayLength(); depth++)
        {
            var machine = depth == 0 ? sa.Scripts.Top : sa.Scripts.PushForLoad();
            var vm = vms[depth];
            var state = (CaosMachine.RunState)vm.GetProperty("state").GetInt32();
            if (state == CaosMachine.RunState.Stopped) continue;
            var sc = vm.GetProperty("script");
            var script = cw.Scriptorium.Find(sc[0].GetInt32(), sc[1].GetInt32(), sc[2].GetInt32(), sc[3].GetInt32());
            if (script == null)
            {
                if (lenient) { Skip("VM in a script this world lacks"); continue; }
                throw new InvalidDataException($"agent {a.Id}: VM in a script not in the scriptorium");
            }
            int opcode = 0;
            if (state == CaosMachine.RunState.Blocked)
            {
                string cmd = vm.GetProperty("blocked_on").GetString() ?? "";
                opcode = cw.Vm.Syntax.Find(CaosSyntax.Commands, cmd)?.Id
                         ?? throw new InvalidDataException($"agent {a.Id}: blocked on unknown command {cmd}");
            }
            var va = vm.GetProperty("va").EnumerateObject().ToDictionary(x => int.Parse(x.Name), x => Var(x.Value));
            var raw = vm.GetProperty("raw");
            if (vm.GetProperty("strings").GetArrayLength() > 0) Skip("VM string list");
            machine.Restore(script, state, vm.GetProperty("ip").GetInt32(), vm.GetProperty("instr").GetInt32(), opcode,
                vm.GetProperty("stack").EnumerateArray().Select(x => x.GetInt32()),
                vm.GetProperty("enum").EnumerateArray().Select(Ref),
                raw.GetProperty("flag_5c").GetInt32() != 0,
                Ref(vm.GetProperty("targ")), Ref(vm.GetProperty("ownr")), Ref(vm.GetProperty("it")),
                Var(vm.GetProperty("from_")), Var(vm.GetProperty("p1")), Var(vm.GetProperty("p2")),
                raw.GetProperty("x84").GetInt32(), va);
            if (vm.TryGetProperty("camera", out var vc) && vc.GetInt32() != 0) vmCameras.Add((machine, vc.GetInt32()));
        }
    }

    static int[] Cls(JsonElement j) => j.GetProperty("c").EnumerateArray().Select(x => x.GetInt32()).ToArray();

    // The creature of an agent document (a world save's, or a CREA chunk's through SaveExport.CreatureAgent, PRAY IMPO).
    internal static void ImportCreatureAgent(C2EWorld w, JsonElement j, int unid, int[] c, string genetics, Dictionary<int, long> idOf,
        bool unborn, Action<string> Skip, List<Anima.C2E.Life.Creature> withState)
        {
            string mon = j.GetProperty("genomes")[0].GetString() ?? "";
            long next = w.NextId; uint idum = w.Idum;
            w.NextId = unid;                                                // AddCreature takes NextId
            var cr = w.AddCreature(File.ReadAllBytes(Path.Combine(genetics, mon + ".gen")), c[2],      // species = sex
                                   j.GetProperty("x").GetDouble() + j.GetProperty("w").GetDouble() / 2, "", mon, born: false);
            w.NextId = next; w.Idum = idum;
            var ag = w.Get(unid)!;                                          // the save's ATTR/BHVR (DS: 198 for a norn)
            ag.Attr = j.GetProperty("attr").GetInt32(); ag.Bhvr = j.GetProperty("bhvr").GetInt32();
            ag.UpdateCount = j.GetProperty("raw").GetProperty("a90").GetInt32();      // +A90; +E30 from AddCreature, load order
            ReadLastSize(ag, j);
            ReadHighlight(ag, j);
            ReadPresence(ag, j);
            // Agent::Read: +C4C (AddCreature parks a creature; a born one has a valid position) and +B78, the held agent
            ag.InvalidPosition = j.GetProperty("raw").GetProperty("c4c").GetInt32() != 0;
            if (w.Bodies.TryGetValue(unid, out var holder) && idOf.TryGetValue(j.GetProperty("carrier?_b78").GetInt32(), out long heldId))
                holder.Held = heldId;
            // the agent's physics as for any agent (DS norn: ACCG 5, PERM 100 from the hatch script's game vars), its
            // velocity and whether it is falling (+C10 = 0: HandleMovementWhenAutonomous moves it)
            ag.Perm = j.GetProperty("perm").GetInt32();
            ReadPhysics(ag, j);
            var cvel = j.GetProperty("raw").GetProperty("vec_bb8");
            (ag.Vx, ag.Vy) = (cvel[0].GetSingle(), cvel[1].GetSingle());
            ag.Moving = j.GetProperty("raw").GetProperty("c10").GetInt32() == 0;
            // its emission as saved (the hatch script's emit 11+gnus 0.5; ClearSmellField then resets a navigable one)
            ag.LoadEmission(j.GetProperty("ca").GetInt32(), j.GetProperty("ca_rate").GetSingle(), j.GetProperty("raw").GetProperty("c48").GetInt32());
            (ag.EmitCa, ag.EmitRate, ag.EmitRoom) = (j.GetProperty("emit_ca").GetInt32(), j.GetProperty("emit_rate").GetSingle(), EmitRoomOf(w, j));   // +C10 (Agent::Read after ACCG; +C48 is the CA state)
            ag.Wall = j.GetProperty("raw").GetProperty("c14").GetInt32();
            // step 6: the saved state (export version with "creature.faculties"); else it stays fresh from its genome
            if (j.TryGetProperty("creature", out var cj) && cj.TryGetProperty("faculties", out _))
            {
                foreach (var n in CreatureImport.Apply(cr, cj, u => u != 0 && idOf.TryGetValue(u, out long id) ? id : 0))
                    Skip("creature: " + n);
                withState.Add(cr);
                var a = w.Get(unid)!;
                a.X = j.GetProperty("x").GetDouble(); a.Y = j.GetProperty("y").GetDouble();
                a.W = j.GetProperty("w").GetDouble(); a.H = j.GetProperty("h").GetDouble();
                ReadCoreBox(a, j);
                var sk = cj.GetProperty("skeletal");
                int dir = sk.GetProperty("direction").GetInt32();
                if (w.Bodies.TryGetValue(unid, out var body))
                {
                    if (dir >= 2) body.Facing = dir == 2 ? 1 : -1;
                    if (sk.TryGetProperty("pregnancy_stage", out var ps)) body.PregnancyStage = ps.GetInt32();   // Body +0x350
                    else Skip("creature pregnancy stage (old export)");
                    if (cj.TryGetProperty("own", out var own) && own.TryGetProperty("being_tracked", out var bt))
                        body.BeingTracked = bt.GetInt32() != 0;                                                     // Creature +0xCF4
                    var data = w.BodyArt?.Body(cr, cr.Life.Stage);   // an unborn one too (SetupDefaults)
                    if (data != null)
                    {   // the walk's skeleton as saved, so SkeletonWalk doesn't place a fresh one (pose 12)
                        string Str(string k)
                        {
                            var b = Convert.FromHexString(sk.GetProperty(k).GetString() ?? "");
                            int n = Array.IndexOf(b, (byte)0); return System.Text.Encoding.Latin1.GetString(b, 0, n < 0 ? b.Length : n);
                        }
                        (float, float) V(string k) { var v = sk.GetProperty(k); return (v[0].GetSingle(), v[1].GetSingle()); }
                        body.Skel = new Skeleton(data, cr.Poses, cr.Gaits);
                        body.Skel.Built(w.LimbBuffer, false);   // RemakeSkeletonAfterSerialisation from SkeletalCreature::Read, file order
                        body.Skel.Restore(dir, sk.GetProperty("down_leg").GetInt32() != 0, V("down_foot"), Str("current_pose"), Str("target_pose"),
                                          Str("animation"), sk.GetProperty("animation_pos").GetInt32(), V("committed_up_foot2"),
                                          sk.GetProperty("committed_top").GetSingle());
                        body.SkelStage = cr.Life.Stage;
                        body.TintStage = cr.Life.Stage;          // CreateSkeleton's ReadAppearanceGenes after the load
                        var hs = body.Skel;
                        hs.Expression = cr.State.FacialExpression; hs.Eyes = cr.State.EyeState;
                        if (sk.TryGetProperty("head", out var hd))
                        {   // the head part as saved (BodyPart::Write: mirror +0x260, count +0x364); its image (+0x14) and view
                            // (+0x250) are redone after the load: RemakeSkeletonAfterSerialisation → CreateSkeleton → ReloadSkeleton
                            // → SetCurrentPoseString (live, case `face`: the saved image 9 reads 57 = expression 1, eyes 0)
                            hs.HeadMirror = hd.GetProperty("mirror").GetInt32() != 0;
                            hs.HeadImageCount = hd.GetProperty("image_count").GetInt32();
                            if (hd.TryGetProperty("hair", out var hair)) hs.Hair = hair.GetInt32();
                        }
                        else Skip("creature head mirror flag (old export)");
                        if (sk.TryGetProperty("clothes", out var clothes))
                            foreach (var c3 in clothes.EnumerateArray()) hs.Wear(c3[0].GetInt32(), c3[2].GetInt32(), c3[1].GetInt32());
                        // BodyPart::Read @00422C80 renames the head with age 0 (SetBodyPartFileName); the part's saved genus/variant
                        // are taken as the stage-0 look (every creature is built at stage 0: eggs, NEWC)
                        hs.HeadStem = cr.Life.Stage == 0 ? data.HeadStem : w.BodyArt!.Body(cr, 0)?.HeadStem ?? data.HeadStem;
                        hs.HeadPoseString();
                        // DS skips SetCurrentPoseString while World::Read runs (World +0x7C30), so the parts keep the
                        // saved views (a DIRN no step has taken) until the next pose step
                        if (sk.TryGetProperty("views", out var views))
                            foreach (var v in views.EnumerateArray()) hs.HoldView(v[0].GetInt32(), v[1].GetInt32(), v[2].GetInt32());
                        if (sk.TryGetProperty("head", out var hv)) hs.HoldHeadView(hv.GetProperty("view").GetInt32());
                    }
                    else Skip("creature skeleton (no body data: placed fresh)");
                }
            }
            else Skip("creature state (fresh from its genome; re-export for step 6)");
            if (unborn)
            {
                w.Get(unid)!.InvalidPosition = true;
                cr.SetWhetherDreaming(true);
            }
        }

}