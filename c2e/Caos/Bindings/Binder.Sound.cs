using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterSound()
    {
        vm.Command("LOCI", m => { var r = Locus(m); float v = m.FetchFloat(); r.Value = v; });
        vm.Float("LOCI", m => Locus(m).Value);

        // --- stubs: sound, display, camera
        // BANG @0046A940: srand(ExceptionMetaDivide()); that is ExceptionTestDivide(7,0), an integer 7/0 (hardware divide fault,
        // a deliberate test of the engine's exception handling). The result is never used, so the port raises the divide-by-zero run error.
        vm.Command("BANG", m => throw new CaosRunError(CaosRunError.DivideByZero, "BANG: deliberate integer divide by zero (7/0)"));
        vm.Command("SNDE", m => { var (a, n) = SoundArgs(m); w.Sounds.SoundEffect(a, n, 0); });
        vm.Command("SNDC", m => { var (a, n) = SoundArgs(m); w.Sounds.ControlledSound(a, n, false); });
        vm.Command("SNDL", m => { var (a, n) = SoundArgs(m); w.Sounds.ControlledSound(a, n, true); });
        vm.Command("SNDQ", m =>
        {
            var a = T(m);
            string n = m.FetchString();
            int delay = m.FetchInt();
            CheckSound(n, ".wav");
            w.Sounds.SoundEffect(a, n, delay);
        });
        vm.Command("MIDI", m => { string n = m.FetchString(); if (n.Length != 0) CheckSound(n, ".mid"); });
        // RCLR / MCLR @004709B0 / @00470AE0: Map::SetRoomTrack / SetMetaRoomTrack with the track "none" (s_none; live DS) (run error 0x26 for no room)
        vm.Command("RCLR", m =>
        {
            int x = m.FetchInt(), y = m.FetchInt();
            w.MapEditor.SyncIfDirty();
            int id = w.Map.RoomIdAtMapId(x, y);
            if (id < 0) throw new CaosRunError(0x26, $"RCLR {x} {y}");
            w.RoomTrack[w.Rooms[id].MapId] = "none";
        });
        vm.Command("MCLR", m =>
        {
            int x = m.FetchInt(), y = m.FetchInt();
            w.MapEditor.SyncIfDirty();
            if (!w.Map.MetaRoomIdAt(x, y, out int id) || id < 0) throw new CaosRunError(0x26, $"MCLR {x} {y}");
            w.MetaTrack[id] = "none";
        });
        // VOIC @00450CE0: TARG's voice by genus/gender/age (Voice::ReadData cascade over the catalogue's voice tags)
        vm.Command("VOIC", m => { int g = m.FetchInt(), s = m.FetchInt(), a = m.FetchInt(); w.Voices.Set(T(m), g, s, a); });
        // _CD_ family @00471760: a CD player (CDRomDevice); no disc in the port: commands do nothing, FRQL/M/H read 0
        foreach (var sub in new[] { "INIT", "STOP", "EJCT", "SHUT" }) vm.Command("_CD_ " + sub, _ => { });
        vm.Command("_CD_ PLAY", m => { m.FetchInt(); m.FetchInt(); });
        vm.Command("_CD_ PAWS", m => { m.FetchInt(); });
        foreach (var sub in new[] { "FRQL", "FRQM", "FRQH" }) vm.Int("_CD_ " + sub, _ => 0);
        // ALPH @004627F0 (alpha, on): DrawAlphaBlended (vtable +0x94). A simple agent (@00494C10) its image, whatever PART
        // says; a compound, Vehicle or creature (@004A64D0) the PART's, -1 every part's. A creature has no parts: nothing.
        vm.Command("ALPH", m =>
        {
            int alpha = m.FetchInt(); bool on = m.FetchInt() != 0;
            var t = T(m);
            if (t.Kind == Kind.Creature || S(m) is not { } sa) return;
            IEnumerable<ImagePart> parts = sa.A.Simple ? sa.A.Parts.TryGetValue(0, out var s) ? [s] : []
                                         : m.Part == -1 ? sa.A.Parts.Values
                                         : sa.A.Parts.TryGetValue(m.Part, out var p) ? [p] : [];
            foreach (var x in parts) (x.AlphaOn, x.Alpha) = (on, alpha);
        });
        // SCAM @00459740: the param a compound agent → TARG's compound (sic), its part (ValidatePart, else run
        // error 0x14); a camera part (flag +0x1C & 0x20) → its RemoteCamera in +0x60, else 0. Param not compound → 0.
        vm.Command("SCAM", m =>
        {
            var a = m.FetchAgent();
            int part = m.FetchInt();
            (m.CamAgent, m.CamPart) = (null, 0);
            if (a == null || !IsCompound(C2ECaos.A(a))) return;
            // AgentHandle::GetCompoundAgentReference on TARG: its own exceptions, not run errors
            if (m.Targ == null) throw CaosRunError.Handle("AHE0010: Attempt to access NULL handle");
            if (!IsCompound(T(m))) throw CaosRunError.Handle("AHE0012: Attempt to access incorrect type (compound agent expected)");
            if (part < 0 || !S(m).A.Parts.TryGetValue(part, out var ip)) throw new CaosRunError(0x14, $"Part identifier {m.Part} is invalid", m.Part);   // PART, not the param (sic)
            if (ip.Camera != null) (m.CamAgent, m.CamPart) = (m.Target, part);
        });
        // FCUS @004595F0: TARG null → no focus; else a compound TARG (run error 10), ValidatePart (0x14), a text
        // entry part (flag +0x1C bit 8, else 0x50) → InputManager::SetTranslatedCharTarget @0055F830 (the old target's
        // LoseFocus, the new one's GainFocus: redraw and cursor only, not ported).
        vm.Command("FCUS", m =>
        {
            TextPart? t = null;
            if (m.Target != null)
            {
                if (!IsCompound(T(m))) throw new CaosRunError(10, "FCUS on a non-compound agent");
                if (!ValidPart(m)) throw new CaosRunError(0x14, $"Part identifier {m.Part} is invalid", m.Part);
                t = P(m).Text;
                if (t is not { Entry: true }) throw new CaosRunError(0x50, "FCUS: not a text entry part");
            }
            w.Focus.Set(t);
        });
        // TRCK @00461D80: +0x60 or the main camera; a valid agent → vtable +0x44 Track, else StopTracking
        vm.Command("TRCK", m =>
        {
            var a = m.FetchAgent();
            int xp = m.FetchInt(), yp = m.FetchInt(), style = m.FetchInt(), tr = m.FetchInt();
            var cam = Cam(m);
            if (a != null && C2ECaos.A(a) is { Garbage: false } ag) w.Cameras.Track(cam, ag, xp, yp, style, tr);
            else w.Cameras.StopTracking(cam);
        });
    }

    // SNDE/SNDQ/SNDC/SNDL @00470D10/@00470F20/@00471140/@00471350: invalid TARG = run error 7, then
    // SoundHandlers::CheckSoundFileExists @00470C10 (name + ".wav" in the Sounds directory, else run error 0x74); the
    // playing itself (a virtual on TARG) is heard only by a host with a SoundManager. SNDQ takes a delay; MIDI @004708c0 checks
    // name + ".mid" only when the name is not empty (empty = stop the MIDI player).
    void CheckSound(string name, string ext)
    {
        string file = name + ext;
        if (!File.Exists(Path.Combine(h.Files.Dirs[InstallDirs.Sounds], file)))
            throw new CaosRunError(0x74, $"Sound file '{file}' not found", file);
    }
    (Agent, string) SoundArgs(CaosMachine m)
    {
        var a = T(m);
        string n = m.FetchString();
        CheckSound(n, ".wav");
        return (a, n);
    }
}
