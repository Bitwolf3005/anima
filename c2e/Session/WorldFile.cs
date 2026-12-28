using System.Text;
using Anima.C2E.Life.Faculties;

namespace Anima.C2E.Session;

/// <summary>
/// The terrarium's save file: the world (tick, random generators, rooms and their automata,
/// agents, bodies and their running scripts, pending messages), each creature through
/// <see cref="CreatureSerializer"/> (its genome inside) and the history store. Loading gives a
/// world that runs on exactly as the saved one would have.
/// </summary>
public static class WorldFile
{
    const uint Magic = 0x4D525254;                                 // "TRRM"
    const int Version = 80;                             // only this version loads; older versions are no longer read

    public static byte[] Save(C2EWorld w)
    {
        var ms = new MemoryStream();
        using (var o = new BinaryWriter(ms, Encoding.UTF8, true))
        {
            o.Write(Magic); o.Write(Version);
            o.Write(w.Tick); o.Write(w.Idum); o.Write(w.NextId); o.Write(w.PointerUnid); o.Write(w.Pointer.Holding); o.Write(w.SelectedCreature); o.Write(w.LimbBuffer); o.Write(w.Pointer.MouseX); o.Write(w.Pointer.MouseY); o.Write(w.Pointer.HotX); o.Write(w.Pointer.HotY); o.Write(w.Pointer.Hover); o.Write(w.WorldPaused); o.Write(w.Wolf); o.Write(w.Floaters.NextSeq); o.Write(w.FloorY); o.Write(w.Width);
            o.Write(w.MinX); o.Write(w.MinY); o.Write(w.StartX); o.Write(w.StartY);
            (w.MapEditor.Builder ?? throw new InvalidOperationException("the world has no map")).Write(o);
            o.Write(w.SaveKept);
            o.Write(w.Engine.Idum);
            o.Write(w.CrtHoldRand); o.Write(w.Pointer.ScanInput); o.Write(w.Pointer.Name); o.Write(w.Pointer.MouseClicks);
            foreach (float f in w.Engine.InvalidVariables) o.Write(f);
            o.Write(w.Engine.Quirks.Bits);
            o.Write(w.Cameras.Main != null); w.Cameras.Main?.Write(o);
            o.Write(w.FruitEaten); o.Write(w.FoodEaten); o.Write(w.FruitGrown); o.Write(w.SeedsEaten);
            o.Write(w.EggsLaid); o.Write(w.Hatched);
            foreach (long n in w.ScriptsStarted) o.Write(n);
            o.Write(w.NextUpdatePhase);

            o.Write(w.Rooms.Count);
            foreach (var r in w.Rooms)
            {
                o.Write(r.Name); o.Write(r.X0); o.Write(r.X1); o.Write(r.Y0); o.Write(r.Y1); o.Write(r.Type);
                o.Write(r.Light); o.Write(r.Heat);
                foreach (float f in r.Ca) o.Write(f);
                foreach (float f in r.CaPrev) o.Write(f);
                foreach (float f in r.CaPrev2) o.Write(f);
                foreach (float f in r.Emission) o.Write(f);     // the smell walks' sums (a DS map)
                o.Write(r.CaInput);
            }
            int links = w.MapLinks.Count();
            o.Write(links);
            foreach (var d in w.CaDoors.Take(links)) { o.Write(d.A); o.Write(d.B); o.Write(d.Length); }
            o.Write(w.CaDoors.Count);
            foreach (var d in w.CaDoors) { o.Write(d.Perm); o.Write(d.WA); o.Write(d.WB); }
            foreach (var r in w.Rooms)
            {
                o.Write(r.Links.Length); foreach (int li in r.Links) o.Write(li);
                o.Write(r.Perimeter); o.Write(r.WSum);
            }
            foreach (int c in w.Smells.Categories) o.Write(c);

            o.Write(w.Agents.Count);
            foreach (var a in w.Agents)
            {
                o.Write(a.Id); o.Write((byte)a.Kind); o.Write(a.Family); o.Write(a.Genus); o.Write(a.Species);
                o.Write(a.Category); o.Write(a.X); o.Write(a.Y); o.Write(a.W); o.Write(a.H); o.Write(a.Vx);
                o.Write(a.Vy); o.Write(a.Accg); o.Write(a.Aero); o.Write(a.Elas); o.Write(a.Fric); o.Write(a.AeroN); o.Write(a.ElasN); o.Write(a.FricN); o.Write(a.Imsk); o.Write(a.Perm); o.Write(a.Moving);
                o.Write(a.Bhvr); o.Write(a.Attr); o.Write(a.Carrier); o.Write(a.Garbage); o.Write(a.Dying); o.Write(a.Paused); o.Write(a.InvalidPosition); o.Write(a.HatchEgg); o.Write(a.UpdateCount); o.Write(a.Ca);
                o.Write(a.CaRate); o.Write(a.CaState); o.Write(a.EmitCa); o.Write(a.EmitRoom); o.Write(a.EmitRate); o.Write(a.Timer); o.Write(a.Parent);
                o.Write(a.Floating); o.Write(a.FloatX); o.Write(a.FloatY); o.Write(a.FloatSeq); o.Write(a.LastW); o.Write(a.LastH);
                o.Write(a.SoundName); o.Write(a.SoundLoop); o.Write(a.VoiceName);
                if (a.Kind == Kind.Creature)
                {
                    var b = w.Bodies[a.Id];
                    o.Write(b.Held); o.Write(b.Facing); o.Write(b.WalkDir); o.Write(b.AtWall); o.Write(b.HoldingHands); o.Write(b.AnimHold);
                    o.Write(b.Timer); o.Write(b.Anim); o.Write(b.NextStage); o.Write(b.Builds); o.Write(b.PregnancyStage); o.Write(b.BeingTracked); o.Write(b.TintStage);
                    byte[] cr = CreatureSerializer.Save(w.Creatures[a.Id]);
                    o.Write(cr.Length); o.Write(cr);
                    o.Write(b.Skel != null);
                    if (b.Skel != null) { o.Write(b.SkelStage); b.Skel.Write(o); }
                }
                else if (a.Kind == Kind.Egg)
                {
                    o.Write(a.Pose); o.Write(a.EggSex);
                    o.Write(a.Egg?.Moniker ?? ""); o.Write(a.Egg?.Genome?.Length ?? -1);
                    if (a.Egg?.Genome != null) o.Write(a.Egg.Genome);
                }
            }

            o.Write(w.Messages.Count);
            foreach (var m in w.Messages) { o.Write(m.To); o.Write(m.Msg); o.Write(m.From); o.Write(m.P1); o.Write(m.P2); }

            o.Write(w.Caos != null);                   // the CAOS VM: scripted agents and their scripts
            w.Caos?.Save(o);

            o.Write(w.Histories.Count);
            foreach (var (mon, events) in w.Histories)
            {
                o.Write(mon);
                o.Write(events.Count);
                foreach (var e in events) { o.Write((int)e.Type); o.Write(e.Mon1); o.Write(e.Mon2); }
            }
            o.Write(w.HistoryGeneticData.Count);
            foreach (var (mon, g) in w.HistoryGeneticData)
            {
                o.Write(mon); o.Write(g.Genus); o.Write(g.Mutations); o.Write(g.Crossovers);
            }
            foreach (var (mon, _) in w.Histories)        // the rest of each CreatureHistory/LifeEvent, same order
            {
                var h = w.HistoryStore.GetCreatureHistory(mon);
                o.Write(h.Name); o.Write(h.S34); o.Write(h.Gender); o.Write(h.Variant); o.Write(h.X44); o.Write(h.WarpVeteran);
                o.Write(h.Events.Count);
                foreach (var e in h.Events)
                {
                    o.Write(e.Wtik); o.Write(e.Tage); o.Write(e.Rtim); o.Write(e.Cage); o.Write(e.Utxt); o.Write(e.Foto);
                    o.Write(e.Wnam); o.Write(e.Wuid); o.Write(e.Netu); o.Write(e.S88); o.Write(e.X84);
                }
            }
            o.Write(w.WorldName); o.Write(w.WorldUid);
            o.Write(w.Calendar.Seasons); o.Write(w.Calendar.DaysPerSeason); o.Write(w.Calendar.DayMinutes); o.Write(w.Calendar.DaysPerYear);
            o.Write(w.CurrentMetaroom); o.Write(w.Cameras.MetaroomDefault.Count);
            foreach (var (id, p) in w.Cameras.MetaroomDefault.OrderBy(e => e.Key)) { o.Write(id); o.Write(p.X); o.Write(p.Y); }
            o.Write(w.Cameras.RemoteList.Count);
            foreach (var (ag, part) in w.Cameras.RemoteList) { o.Write(ag); o.Write(part); }
            // ports (Port/InputPort/OutputPort::Write 004A7770/004AAB20/004AD980): per agent, inputs then outputs; an output's
            // listeners are written as (owner, input index) in connection order, the inputs' source follows from them
            var withPorts = w.Agents.Where(a => a.Ports != null).ToList();
            o.Write(withPorts.Count);
            foreach (var a in withPorts)
            {
                o.Write(a.Id);
                o.Write(a.Ports!.Inputs.Count);
                foreach (var p in a.Ports.Inputs)
                {
                    o.Write(p != null);
                    if (p == null) continue;
                    o.Write(p.Owner); o.Write(p.Name); o.Write(p.Description); o.Write(p.X); o.Write(p.Y); o.Write(p.Message); o.Write(p.Countdown);
                }
                o.Write(a.Ports.Outputs.Count);
                foreach (var p in a.Ports.Outputs)
                {
                    o.Write(p != null);
                    if (p == null) continue;
                    o.Write(p.Owner); o.Write(p.Name); o.Write(p.Description); o.Write(p.X); o.Write(p.Y);
                    o.Write(p.Listeners.Count);
                    foreach (var l in p.Listeners)
                    {
                        var la = w.Agents.First(x => x.Ports != null && x.Ports.Inputs.Contains(l));
                        o.Write(la.Id); o.Write(la.Ports!.Inputs.IndexOf(l));
                    }
                }
            }
            o.Write(w.InstalledFolders.Count);
            foreach (string folder in w.InstalledFolders) o.Write(folder);
            foreach (int choice in w.NoAuxBootstrap) o.Write(choice);
            foreach (var tracks in new[] { w.MetaTrack, w.RoomTrack })
            {
                o.Write(tracks.Count);
                foreach (var (id, track) in tracks) { o.Write(id); o.Write(track); }
            }
            // v71: MIRA (agent and parts), then HAIR and WEAR
            var mirrored = w.Agents.Where(a => a.Mirrored || a.Parts.Values.Any(p => p.Mirrored)).ToList();
            o.Write(mirrored.Count);
            foreach (var a in mirrored)
            {
                var parts = a.Parts.Where(p => p.Value.Mirrored).Select(p => p.Key).ToList();
                o.Write(a.Id); o.Write(a.Mirrored); o.Write(parts.Count);
                foreach (int p in parts) o.Write(p);
            }
            var dressed = w.Bodies.Where(b => b.Value.Skel?.Dressed ?? false).OrderBy(b => b.Key).ToList();
            o.Write(dressed.Count);
            foreach (var (id, b) in dressed) { o.Write(id); b.Skel!.WriteDress(o); }
            // v72: cloned (tinted) part images
            var tinted = w.Agents.Where(a => a.Caos != null)
                .SelectMany(a => a.Caos!.A.Parts.Where(p => p.Value.Tint != null).Select(p => (a.Id, Part: p.Key, p.Value.Tint, p.Value.CountMade))).ToList();
            o.Write(tinted.Count);
            foreach (var (id, part, tint, made) in tinted)
            {
                o.Write(id); o.Write(part);
                foreach (short v in tint!) o.Write(v);
                o.Write(made);
            }
            // v74: clones loaded from a C2E save
            var clones = w.Agents.Where(a => a.Caos != null)
                .SelectMany(a => a.Caos!.A.Parts.Where(p => p.Value.Cloned != null || p.Value.CloneBase != 0).Select(p => (a.Id, p.Key, p.Value))).ToList();
            o.Write(clones.Count);
            foreach (var (id, part, p) in clones)
            {
                o.Write(id); o.Write(part); o.Write(p.CloneBase); o.Write(p.CloneRgb565); o.Write(p.Cloned?.Length ?? -1);
                foreach (var (cw, ch, pixels) in p.Cloned ?? []) { o.Write(cw); o.Write(ch); o.Write(pixels.Length); o.Write(pixels); }
            }
            // v75: ALPH
            var alphas = w.Agents.Where(a => a.Caos != null)
                .SelectMany(a => a.Caos!.A.Parts.Where(p => p.Value.Alpha != null).Select(p => (a.Id, p.Key, p.Value))).ToList();
            o.Write(alphas.Count);
            foreach (var (id, part, p) in alphas) { o.Write(id); o.Write(part); o.Write(p.AlphaOn); o.Write(p.Alpha!.Value); }
            // v76: the highlight box
            var boxes = w.Agents.Where(a => a.Highlighted || a.HighlightDrawn || (a.HighlightRed | a.HighlightGreen | a.HighlightBlue) != 0).ToList();
            o.Write(boxes.Count);
            foreach (var a in boxes)
            {
                o.Write(a.Id); o.Write(a.Highlighted); o.Write(a.HighlightDrawn);
                o.Write(a.HighlightRed); o.Write(a.HighlightGreen); o.Write(a.HighlightBlue);
            }
            // v77: what the body part sprites hold
            var skels = w.Bodies.Where(b => b.Value.Skel != null).OrderBy(b => b.Key).ToList();
            o.Write(skels.Count);
            foreach (var (id, b) in skels) { o.Write(id); b.Skel!.WriteViews(o); }
            // v79: what CAOS changes in a map (RATE, BKDS, ADDB) and the CA cycle's phase
            o.Write(w.CaPhase0);
            foreach (var (gain, loss, diff, sqrt) in w.CaRates) { o.Write(gain); o.Write(loss); o.Write(diff); o.Write(sqrt); }
            o.Write(w.MetaroomBackground.Count);
            foreach (var (id, name) in w.MetaroomBackground.OrderBy(e => e.Key)) { o.Write(id); o.Write(name); }
            o.Write(w.MapEditor.BackgroundSets.Count);
            foreach (var (id, set) in w.MapEditor.BackgroundSets.OrderBy(e => e.Key))
            {
                o.Write(id); o.Write(set.Count);
                foreach (string name in set) o.Write(name);
            }
        }
        return ms.ToArray();
    }

    /// <param name="installDir">The install folder (caos.syntax, Bootstrap, Images) for a world with a CAOS VM;
    /// default <see cref="GameInstall.Default"/>'s.</param>
    public static C2EWorld Load(byte[] data, string? installDir = null)
    {
        using var i = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
        if (i.ReadUInt32() != Magic) throw new InvalidDataException("not a terrarium save");
        int version = i.ReadInt32();
        if (version != Version) throw new InvalidDataException($"terrarium save version {version}, only {Version} is read");
        var w = C2ELayer.Use(new C2EWorld(0));          // a terrarium save is a DS world
        if (installDir != null) w.UseBodyArt(installDir);        // before the creatures' skeletons
        w.Tick = i.ReadUInt32(); w.Idum = i.ReadUInt32(); w.NextId = i.ReadInt64(); w.PointerUnid = i.ReadInt32(); w.Pointer.Holding = i.ReadInt64(); w.SelectedCreature = i.ReadInt64(); i.Read(w.LimbBuffer, 0, 64);
        w.Pointer.MouseX = i.ReadDouble(); w.Pointer.MouseY = i.ReadDouble(); w.Pointer.HotX = i.ReadSingle(); w.Pointer.HotY = i.ReadSingle(); w.Pointer.Hover = i.ReadInt32(); w.WorldPaused = i.ReadBoolean(); w.Wolf = i.ReadInt32(); w.Floaters.NextSeq = i.ReadInt64();
        w.FloorY = i.ReadDouble(); w.Width = i.ReadDouble();
        double minX = i.ReadDouble(), minY = i.ReadDouble(), startX = i.ReadDouble(), startY = i.ReadDouble();
        // the rooms and doors (the CA values follow)
        w.MapEditor.Builder = MapBuilder.Read(i);
        w.MapEditor.Sync();
        w.SaveKept = i.ReadString();
        (w.MinX, w.MinY, w.StartX, w.StartY) = (minX, minY, startX, startY);
        w.Engine.Idum = i.ReadUInt32();
        w.CrtHoldRand = i.ReadUInt32(); w.Pointer.ScanInput = i.ReadBoolean(); w.Pointer.Name = i.ReadString(); w.Pointer.MouseClicks = i.ReadByte();
        for (int k = 0; k < w.Engine.InvalidVariables.Length; k++) w.Engine.InvalidVariables[k] = i.ReadSingle();
        w.Engine.Quirks.Bits = i.ReadUInt64();
        if (i.ReadBoolean()) w.Cameras.Main = MainCamera.Read(i);
        w.FruitEaten = i.ReadInt64(); w.FoodEaten = i.ReadInt64(); w.FruitGrown = i.ReadInt64();
        w.SeedsEaten = i.ReadInt64();
        w.EggsLaid = i.ReadInt64(); w.Hatched = i.ReadInt64();
        for (int k = 0; k < w.ScriptsStarted.Length; k++) w.ScriptsStarted[k] = i.ReadInt64();
        w.NextUpdatePhase = i.ReadInt32();

        int rooms = i.ReadInt32();
        for (int k = 0; k < rooms; k++)
        {
            // the room's shape comes from the map (the saved name, box and type are skipped); take the saved values
            var m = w.Rooms[k];
            i.ReadString(); i.ReadDouble(); i.ReadDouble(); i.ReadDouble(); i.ReadDouble(); i.ReadInt32();
            (m.Light, m.Heat) = (i.ReadSingle(), i.ReadSingle());
            for (int j = 0; j < 20; j++) m.Ca[j] = i.ReadSingle();
            for (int j = 0; j < 20; j++) m.CaPrev[j] = i.ReadSingle();
            for (int j = 0; j < 20; j++) m.CaPrev2[j] = i.ReadSingle();
            for (int j = 0; j < 20; j++) m.Emission[j] = i.ReadSingle();
            m.CaInput = i.ReadSingle();
        }
        // CA link and door perms and each room's links: LINK changes them
        // 78: LINK makes and removes links, so the save lists its own; the weights, perimeters and smell table too
        var saved = Enumerable.Range(0, i.ReadInt32())
            .Select(_ => (CaDoor)new Link { A = i.ReadInt32(), B = i.ReadInt32(), Length = i.ReadSingle() }).ToList();
        int had = w.MapLinks.Count();
        // the map's own links (the builder's objects) when the save lists the same ones, else the saved list as it is
        if (had == saved.Count && Enumerable.Range(0, had).All(k => (w.CaDoors[k].A, w.CaDoors[k].B) == (saved[k].A, saved[k].B)))
            for (int k = 0; k < had; k++) w.CaDoors[k].Length = saved[k].Length;
        else { w.CaDoors.RemoveRange(0, had); w.CaDoors.InsertRange(0, saved); }
        int doors = i.ReadInt32();
        if (doors != w.CaDoors.Count) throw new InvalidDataException($"save has {doors} CA doors, the map {w.CaDoors.Count}");
        foreach (var d in w.CaDoors)
        {
            d.Perm = i.ReadInt32();
            (d.WA, d.WB) = (i.ReadSingle(), i.ReadSingle());
        }
        foreach (var r in w.Rooms)                                       // the doors' saved perms are the room system's too
            r.MinPerm = r.Doors.Count == 0 ? 100 : r.Doors.Min(d => d.Perm);
        foreach (var r in w.Rooms)
        {
            r.Links = Enumerable.Range(0, i.ReadInt32()).Select(_ => i.ReadInt32()).ToArray();
            (r.Perimeter, r.WSum) = (i.ReadSingle(), i.ReadSingle());
        }
        w.Smells.Set(Enumerable.Range(0, 20).Select(_ => i.ReadInt32()).ToArray());

        int agents = i.ReadInt32();
        var loaded = new List<Creature>();
        for (int k = 0; k < agents; k++)
        {
            var a = new Agent
            {
                Id = i.ReadInt64(), Kind = (Kind)i.ReadByte(), Family = i.ReadInt32(), Genus = i.ReadInt32(),
                Species = i.ReadInt32(), Category = i.ReadInt32(), X = i.ReadDouble(), Y = i.ReadDouble(),
                W = i.ReadDouble(), H = i.ReadDouble(), Vx = i.ReadDouble(),
                Vy = i.ReadDouble(), Accg = i.ReadDouble(), Aero = i.ReadDouble(), Elas = i.ReadDouble(), Fric = i.ReadDouble(),
                AeroN = i.ReadInt32(), ElasN = i.ReadInt32(), FricN = i.ReadInt32(), Imsk = i.ReadInt32(),
                Perm = i.ReadInt32(), Moving = i.ReadBoolean(), Bhvr = i.ReadInt32(),
                Attr = i.ReadInt32(), Carrier = i.ReadInt64(), Garbage = i.ReadBoolean(), Dying = i.ReadBoolean(), Paused = i.ReadBoolean(), InvalidPosition = i.ReadBoolean(), HatchEgg = i.ReadInt64(), UpdateCount = i.ReadInt32(), Ca = i.ReadInt32(),
                CaRate = i.ReadSingle(), CaState = i.ReadInt32(), EmitCa = i.ReadInt32(), EmitRoom = i.ReadInt32(), EmitRate = i.ReadSingle(),
                Timer = i.ReadInt32(), Parent = i.ReadInt64(),
                Floating = i.ReadBoolean(), FloatX = i.ReadSingle(), FloatY = i.ReadSingle(), FloatSeq = i.ReadInt64(), LastW = i.ReadSingle(), LastH = i.ReadSingle(),
            };
            (a.SoundName, a.SoundLoop) = (i.ReadString(), i.ReadBoolean());
            a.VoiceName = i.ReadString();
            uint idum = w.Idum; w.Add(a); w.Idum = idum;   // planes aren't saved: the re-roll must not move RAND's stream
            if (a.Kind == Kind.Creature)
            {
                w.Bodies[a.Id] = new Body
                {
                    Id = a.Id, Held = i.ReadInt64(), Facing = i.ReadInt32(), WalkDir = i.ReadInt32(),
                    AtWall = i.ReadBoolean(), HoldingHands = i.ReadBoolean(), AnimHold = i.ReadBoolean(),
                    Timer = i.ReadInt32(), Anim = i.ReadString(), NextStage = i.ReadInt32(), Builds = i.ReadInt32(), PregnancyStage = i.ReadInt32(), BeingTracked = i.ReadBoolean(), TintStage = i.ReadInt32(),
                };
                byte[] cr = i.ReadBytes(i.ReadInt32());
                var c = CreatureSerializer.Load(cr, w.Engine, w);
                w.Creatures[a.Id] = c;
                if (i.ReadBoolean())
                {
                    var b = w.Bodies[a.Id];
                    int stage = i.ReadInt32();
                    var body = w.BodyArt?.Body(c, stage);
                    if (body == null) Skeleton.Skip(i);
                    else { b.Skel = new Skeleton(body, c.Poses, c.Gaits); b.SkelStage = stage; b.Skel.Read(i); }
                }
                loaded.Add(c);
            }
            else if (a.Kind == Kind.Egg)
            {
                a.Pose = i.ReadInt32(); a.EggSex = i.ReadInt32();
                string mon = i.ReadString();
                int n = i.ReadInt32();
                a.Egg = new ChildSlot { Moniker = mon, Genome = n < 0 ? null : i.ReadBytes(n) };
                if (mon.Length == 0 && n < 0) a.Egg = null;
            }
        }

        int msgs = i.ReadInt32();
        for (int k = 0; k < msgs; k++) w.Messages.Add((i.ReadInt64(), i.ReadInt32(), i.ReadInt64(), i.ReadInt32(), i.ReadInt32()));
        if (i.ReadBoolean()) { C2ECaos.Load(i, w, installDir ?? GameInstall.InstallDir()); w.RefreshFromGameVariables(); }

        int hist = i.ReadInt32();
        for (int k = 0; k < hist; k++)
        {
            string mon = i.ReadString();
            int n = i.ReadInt32();
            var l = new List<(LifeEventType, string, string)>(n);
            for (int j = 0; j < n; j++) l.Add(((LifeEventType)i.ReadInt32(), i.ReadString(), i.ReadString()));
            w.Histories[mon] = l;
        }
        int gen = i.ReadInt32();
        for (int k = 0; k < gen; k++) w.HistoryGeneticData[i.ReadString()] = (i.ReadInt32(), i.ReadInt32(), i.ReadInt32());
        foreach (var mon in w.Histories.Keys.ToList())
        {
            var h = w.HistoryStore.Infos[mon] = new HistoryStore.HistoryInfo
            {
                Name = i.ReadString(), S34 = i.ReadString(), Gender = i.ReadInt32(), Variant = i.ReadInt32(),
                X44 = i.ReadBoolean(), WarpVeteran = i.ReadBoolean(),
            };
            int ne = i.ReadInt32();
            for (int j = 0; j < ne; j++)
                h.Events.Add(new HistoryStore.LifeEventInfo
                {
                    Wtik = i.ReadUInt32(), Tage = i.ReadInt32(), Rtim = i.ReadInt32(), Cage = i.ReadInt32(), Utxt = i.ReadString(),
                    Foto = i.ReadString(), Wnam = i.ReadString(), Wuid = i.ReadString(), Netu = i.ReadString(),
                    S88 = i.ReadString(), X84 = i.ReadBoolean(),
                });
        }
        w.WorldName = i.ReadString(); w.WorldUid = i.ReadString();
        w.Calendar.Seasons = i.ReadInt32(); w.Calendar.DaysPerSeason = i.ReadInt32(); w.Calendar.DayMinutes = i.ReadInt32(); w.Calendar.DaysPerYear = i.ReadInt32();
        w.CurrentMetaroom = i.ReadInt32();
        for (int n = i.ReadInt32(), k = 0; k < n; k++) { int id = i.ReadInt32(); w.Cameras.MetaroomDefault[id] = (i.ReadInt32(), i.ReadInt32()); }
        for (int n = i.ReadInt32(), k = 0; k < n; k++) w.Cameras.RemoteList.Add((i.ReadInt64(), i.ReadInt32()));
        var byId = w.Agents.ToDictionary(a => a.Id);
        var links = new List<(OutputPort Out, long Agent, int Idx)>();
        for (int n = i.ReadInt32(), k = 0; k < n; k++)
        {
            var a = byId[i.ReadInt64()];
            var pb = a.Ports = new PortBundle();
            for (int c = i.ReadInt32(), j = 0; j < c; j++)
            {
                if (!i.ReadBoolean()) { pb.Inputs.Add(null); continue; }
                pb.Inputs.Add(new InputPort { Owner = i.ReadInt64(), Name = i.ReadString(), Description = i.ReadString(), X = i.ReadSingle(), Y = i.ReadSingle(), Message = i.ReadInt32(), Countdown = i.ReadInt32() });
            }
            for (int c = i.ReadInt32(), j = 0; j < c; j++)
            {
                if (!i.ReadBoolean()) { pb.Outputs.Add(null); continue; }
                var p = new OutputPort { Owner = i.ReadInt64(), Name = i.ReadString(), Description = i.ReadString(), X = i.ReadSingle(), Y = i.ReadSingle() };
                pb.Outputs.Add(p);
                for (int m = i.ReadInt32(), q = 0; q < m; q++) links.Add((p, i.ReadInt64(), i.ReadInt32()));
            }
        }
        foreach (var (o, ag, ix) in links) byId[ag].Ports!.Inputs[ix]!.Connect(o);
        for (int c = i.ReadInt32(), j = 0; j < c; j++) w.InstalledFolders.Add(i.ReadString());
        for (int n = 0; n < w.NoAuxBootstrap.Length; n++) w.NoAuxBootstrap[n] = i.ReadInt32();
        foreach (var tracks in new[] { w.MetaTrack, w.RoomTrack })
        {
            tracks.Clear();                                              // over what LoadMap read
            for (int c = i.ReadInt32(), j = 0; j < c; j++) tracks[i.ReadInt32()] = i.ReadString();
        }

        for (int c = i.ReadInt32(), j = 0; j < c; j++)
        {
            var a = byId[i.ReadInt64()];
            a.Mirrored = i.ReadBoolean();
            for (int n = i.ReadInt32(), k = 0; k < n; k++)
            {
                int part = i.ReadInt32();
                if (a.Parts.TryGetValue(part, out var p) == true) p.Mirrored = true;
            }
        }
        for (int c = i.ReadInt32(), j = 0; j < c; j++)
        {
            long id = i.ReadInt64();
            w.Bodies[id].Skel!.ReadDress(i);
        }
        for (int c = i.ReadInt32(), j = 0; j < c; j++)
        {
            var a = byId[i.ReadInt64()];
            int part = i.ReadInt32();
            var tint = new short[5];
            for (int k = 0; k < 5; k++) tint[k] = i.ReadInt16();
            int made = i.ReadInt32();
            if (a.Parts.TryGetValue(part, out var p) != true) continue;
            p!.Tint = tint;
            if (made > 0) p.CountMade = made;
        }
        for (int c = i.ReadInt32(), j = 0; j < c; j++)
        {
            var a = byId[i.ReadInt64()];
            int part = i.ReadInt32(), cloneBase = i.ReadInt32();
            bool rgb565 = i.ReadBoolean();
            int n = i.ReadInt32();
            var frames = n < 0 ? null : new (int W, int H, byte[] Pixels)[n];
            for (int k = 0; k < n; k++) frames![k] = (i.ReadInt32(), i.ReadInt32(), i.ReadBytes(i.ReadInt32()));
            if (a.Parts.TryGetValue(part, out var p) != true) continue;
            (p!.CloneBase, p.CloneRgb565, p.Cloned) = (cloneBase, rgb565, frames);
        }
        for (int c = i.ReadInt32(), j = 0; j < c; j++)
        {
            var a = byId[i.ReadInt64()];
            int part = i.ReadInt32();
            bool on = i.ReadBoolean();
            int alpha = i.ReadInt32();
            if (a.Parts.TryGetValue(part, out var p) == true) (p!.AlphaOn, p.Alpha) = (on, alpha);
        }
        for (int c = i.ReadInt32(), j = 0; j < c; j++)
        {
            var a = byId[i.ReadInt64()];
            (a.Highlighted, a.HighlightDrawn) = (i.ReadBoolean(), i.ReadBoolean());
            (a.HighlightRed, a.HighlightGreen, a.HighlightBlue) = (i.ReadInt32(), i.ReadInt32(), i.ReadInt32());
        }
        for (int c = i.ReadInt32(), j = 0; j < c; j++)
        {
            long id = i.ReadInt64();
            w.Bodies[id].Skel!.ReadViews(i);
        }
        w.CaPhase0 = i.ReadInt32();
        for (int k = 0; k < w.CaRates.Length; k++) w.CaRates[k] = (i.ReadSingle(), i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
        w.MetaroomBackground.Clear(); w.MapEditor.BackgroundSets.Clear();
        for (int c = i.ReadInt32(), j = 0; j < c; j++) w.MetaroomBackground[i.ReadInt32()] = i.ReadString();
        for (int c = i.ReadInt32(), j = 0; j < c; j++)
        {
            var set = w.MapEditor.BackgroundSets[i.ReadInt32()] = new SortedSet<string>(StringComparer.Ordinal);
            for (int n = i.ReadInt32(); n > 0; n--) set.Add(i.ReadString());
        }

        // No ResolveFriendAndFoe (Creature::OwnRead) here: the engine needs it because agent
        // handles aren't saved, but it also resets each found slot's age to the creature's
        // current one, so a reload would change the run. Our friend-or-foe slots keep the
        // agents' ids, which stay the same across a save.
        return w;
    }
}
