using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterDebug()
    {
        vm.Int("DEAD", m => CT(m).Life.State == Anima.C2E.Life.LifeState.Dead? 1 : 0);
        // DEAD command @0045BFA0: LifeFaculty::SetWhetherDead(true)
        vm.Command("DEAD", m => CT(m).SetWhetherDead(true));
        // DREA @0045C480: life state 3 (dreaming)
        vm.Int("DREA", m => CT(m).Life.State == Anima.C2E.Life.LifeState.Dreaming ? 1 : 0);
        // FADE / STPC: fade out or stop TARG's controlled sound (invalid TARG = run error 7)
        vm.Command("FADE", m => w.Sounds.StopControlledSound(T(m), true));
        vm.Command("STPC", m => w.Sounds.StopControlledSound(T(m), false));
        vm.Int("CODE", m => Running(m)?.Event ?? -1);
        vm.Int("CODF", m => Running(m)?.Family ?? -1);
        vm.Int("CODG", m => Running(m)?.Genus ?? -1);
        vm.Int("CODS", m => Running(m)?.Species ?? -1);
        // DBG: ASRT @004604E0: a false condition is run error 0x66 (the script stops)
        // DBG: CPRO @00460390: every agent's profile (time, turns) and the profile tick count back to 0
        vm.Command("DBG: CPRO", m =>
        {
            foreach (var a in w.Agents) { a.ProfTime = 0; a.ProfCalls = 0; }
            w.ProfilerTicks = 0;
        });
        // DBG: PROF @0045F710: the profile of every agent summed per classifier (map order), written to the output stream: "Profile
        // ticks: N Average PACE: P", a blank line, the column names, one row per classifier (f g s, " (name)" from the "Agent Help"
        // tag if the classifier has one, turns, turns per tick, seconds per turn, seconds per tick) and the total of the last
        // column. No output stream is run error 0x5E. Times are this machine's; the footer is this host's.
        vm.Command("DBG: PROF", m =>
        {
            var o = m.Output ?? throw new CaosRunError(0x5E, "DBG: PROF without an output stream");
            var cat = m.World.Catalogue ?? new Dictionary<string, List<string>>();
            string T(string tag, int i) => cat.TryGetValue(tag, out var l) && i < l.Count ? l[i] : "";
            double ticks = w.ProfilerTicks, freq = System.Diagnostics.Stopwatch.Frequency;
            o.Append(T("agent_profiler", 0)).Append(": ").Append(w.ProfilerTicks).Append(' ')
             .Append(T("agent_profiler", 1)).Append(": ").Append(PF(0 / ticks)).Append(' ').Append('\n');
            // ErrorMessageFooter @00480B10: OS, display, then "date - user - version"; this host's own values
            o.Append(Environment.OSVersion.VersionString).Append("\nterrarium\n")
             .Append(DateTime.Now.ToString("ddd MMM d HH:mm:ss yyyy", System.Globalization.CultureInfo.InvariantCulture))
             .Append(" - ").Append(Environment.UserName).Append(" - terrarium\n\n");
            o.Append(string.Join(", ", Enumerable.Range(0, 5).Select(i => T("agent_profiler_columns", i)))).Append('\n');
            double total = 0;
            foreach (var g in w.Agents.Where(a => !a.Garbage).GroupBy(a => (a.Family, a.Genus, a.Species)).OrderBy(g => g.Key))
            {
                long time = g.Sum(a => a.ProfTime); int calls = g.Sum(a => a.ProfCalls);
                string name = "";
                foreach (var key in new[] { $"Agent Help {g.Key.Family} {g.Key.Genus} {g.Key.Species}", $"Agent Help {g.Key.Family} {g.Key.Genus} 0", $"Agent Help {g.Key.Family} 0 0" })
                    if (cat.TryGetValue(key, out var l)) { name = l.Count > 0 ? $" ({l[0]})" : ""; break; }
                double each = time / freq / calls, all = time / freq / ticks;
                o.Append($"{g.Key.Family} {g.Key.Genus} {g.Key.Species}{name}, {calls}, {PF(calls / ticks)}, {PF(each)}, {PF(all)}\n");
                total += all;
            }
            o.Append('\n').Append(T("agent_profiler", 2)).Append(": ").Append(PF(total)).Append(' ').Append('\n');
        });
        vm.Command("DBG: ASRT",m => { if (!m.Evaluate()) throw new CaosRunError(0x66, "DBG: ASRT failed"); });
        // DBG: PAWS/PLAY/TOCK/TACK/FLSH/OUTS/OUTV/POLL/WTIK (DebugHandlers @0045E460..00460500); PAWS integer @0045E4A0 = !GetGameTicking
        vm.Command("DBG: PAWS", _ => w.GameTicking = false);
        vm.Command("DBG: PLAY", _ => { w.GameTicking = true; w.SingleStepAgent = null; });
        vm.Int("PAWS", _ => w.GameTicking ? 0 : 1);
        vm.Command("DBG: TOCK", _ => { });     // posts a window message (single-step); no window here
        vm.Command("DBG: FLSH", _ => { });     // InputManager::SysFlushEventBuffer: no queued OS input here
        vm.Command("DBG: TACK", m => w.SingleStepAgent = m.FetchAgent());
        vm.Agent("TACK", _ => w.SingleStepAgent);
        vm.Command("DBG: OUTS", m => w.DebugLog.Add(m.FetchString()));
        vm.Command("DBG: OUTV", m => w.DebugLog.Add(m.FetchNumeric(out int i, out float f) ? i.ToString(System.Globalization.CultureInfo.InvariantCulture) : PF(f)));
        vm.Command("DBG: POLL", m =>
        {
            var o = m.Output ?? throw new CaosRunError(0x5E, "DBG: POLL without an output stream");
            foreach (var l in w.DebugLog) o.Append(l).Append('\n');
            w.DebugLog.Clear();
        });
        vm.Command("DBG: WTIK", m => { int v = m.FetchInt(); w.Tick = (uint)v; m.World.Tick = v; });   // World+0x7AB8
        // MEMX @00460810: writes GlobalMemoryStatus as "load,totalPhys,availPhys,totalPageFile,availPageFile,totalVirtual,availVirtual"
        // (0x5E without an output stream). A 32-bit process sees the physical and virtual figures capped (DS on Win10:
        // 81,2147483647,2147483647,4294967295,4294967295,2147352576,1699016704); machine dependent, so only the shape is checked.
        vm.Command("MEMX", m =>
        {
            var o = m.Output ?? throw new CaosRunError(0x5E, "MEMX without an output stream");
            var gc = GC.GetGCMemoryInfo();
            long total = gc.TotalAvailableMemoryBytes, avail = Math.Max(0, total - gc.MemoryLoadBytes);
            long load = total > 0 ? Math.Min(100, gc.MemoryLoadBytes * 100 / total) : 0;
            long used = Environment.WorkingSet;
            o.Append(load).Append(',').Append(Math.Min(total, int.MaxValue)).Append(',').Append(Math.Min(avail, int.MaxValue))
             .Append(',').Append(uint.MaxValue).Append(',').Append(uint.MaxValue).Append(',')
             .Append(2147352576L).Append(',').Append(Math.Max(0, 2147352576L - used));
        });
        // MANN @004C0500 / HELP @004C1020 / APRO @004C12B0: CAOSDescription's help text into the output stream (0x5E without one)
        vm.Command("MANN", m => { string a = m.FetchString(); (m.Output ?? throw new CaosRunError(0x5E, "MANN without an output stream")).Append(vm.Syntax.Help.Mann(a)); });
        vm.Command("HELP", m => (m.Output ?? throw new CaosRunError(0x5E, "HELP without an output stream")).Append(vm.Syntax.Help.HelpList()));
        // DBG: HTML (StreamHelpAsHTML @004C14F0) writes DS's CAOS documentation as an HTML page. Not supported: the
        // command reads its sort-order argument and prints a warning instead (to the output stream if there is one).
        vm.Command("DBG: HTML", m => { m.FetchInt(); const string warn = "DBG: HTML is not supported; use MANN, HELP or APRO.";
            if (m.Output is { } o) o.Append(warn).Append('\n'); else Console.Error.WriteLine(warn); });
        vm.Command("APRO", m => { string a = m.FetchString(); (m.Output ?? throw new CaosRunError(0x5E, "APRO without an output stream")).Append(vm.Syntax.Help.Apro(a)); });
        // HEAP @0045ED40: 0 = GetCustomHeapSize (DS has no custom heap here: -1), 1 = agent count, 2 = creature count, else -1
        vm.Int("HEAP", m => m.FetchInt() switch
        {
            1 => w.Agents.Count(a => !a.Garbage),
            2 => w.Agents.Count(a => !a.Garbage && a.Kind == Kind.Creature),
            _ => -1,
        });
        // CODP @0045EC20: source position (DebugInfo::MapAddressToSource @00503D00: the last (address, source) pair at or
        // before the code position) of TARG's top script; -1 when it runs none
        vm.Int("CODP", m =>
        {
            if (m.Target is not ScriptedAgent sa || sa.Scripts.Top is not { Script: { } script } top) return -1;
            int src = 0;
            foreach (var (at, s) in script.AddressMap) { if (at > top.Ip) break; src = s; }
            return src;
        });
        vm.String("DBG#", m =>
        {
            var t = m.Target;
            int n = m.FetchInt();
            if (t is not ScriptedAgent sa) return "0";   // DS reads the top machine of any TARG; only scripted agents have one here
            var x = sa.Scripts.Top;
            return n switch
            {
                -1 => x.Inst ? "1" : "0",
                -2 => x.Lock ? "1" : "0",
                -3 => StreamAgent(x.Owner),
                -4 => StreamAgent(x.Targ),
                -5 => StreamVar(x.From),
                -6 => StreamAgent(x.It),
                -7 => x.Part.ToString(System.Globalization.CultureInfo.InvariantCulture),
                -8 => StreamVar(x.P1),
                -9 => StreamVar(x.P2),
                >= 0 and <= 99 => StreamVar(x.VA[n]),
                _ => BadDbg(n),
            };
        });
        vm.String("DBGA", m =>
        {
            var t = m.Target;
            int n = m.FetchInt();
            if (n == -1) return (t as ScriptedAgent)?.Scripts.TimerCount.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "0";   // Agent+0xB5C, the TICK counter
            return n is >= 0 and <= 99 ? StreamVar(t.OV[n]) : BadDbg(n);
        });

        // NEWC family gene_agent gene_slot sex variant (Command_NEWC @004579D0): a creature from the gene agent's slot
        // (taken out of it), TARG set to it. Slot <= 0 or an empty slot moniker: run error 0x5B. AgentManager::
        // CreateSkeletalCreature @0049DBC0 draws RandQD1 for sex 0 (1..2), then for variant 0 (1..8), before the
        // ctor. The command blocks while SkeletalCreature::FormBodyParts builds the body a step a VM pass
        // (C2EWorld.NewcBuildCalls, the first from the ctor); once built (+0x137C) AddCreatureToUpdateList, event 10
        // (vtable +0xC0 ExecuteScriptForEvent, FROM/P1/P2 0) and UnBlock. The creature waits off the map with an
        // invalid position (C2EWorld.Park, as DS) until the hatch script's MVSF. Only an egg's slot 1 is held (Agent.Egg).
        vm.Command("NEWC", m =>
        {
            if (!m.IsBlocked)
            {
                int family = m.FetchInt();
                var ga = C2ECaos.A(m.FetchAgent() ?? throw new CaosRunError(CaosRunError.NullAgentHandle, "NEWC: no gene agent"));
                int slot = m.FetchInt(), sex = m.FetchInt(), variant = m.FetchInt();
                var g = slot == 1 ? ga.Egg : null;
                if (slot <= 0 || string.IsNullOrEmpty(g?.Moniker)) throw new CaosRunError(0x5B, $"NEWC: no genome in slot {slot} of {ga.Id}");
                if (g!.Genome == null) throw new CaosRunError(0x5B, $"NEWC: slot {slot} of {ga.Id} has no genome file");
                // the ctor takes them as signed chars
                sex = (sbyte)sex; variant = (sbyte)variant;
                if (sex == 0) sex = w.Rand(1, 2);
                if (variant == 0) variant = w.Rand(1, 8);
                ga.Egg = null;
                var c = w.AddCreature(g.Genome, sex, ga.CentreX, "", g.Moniker, born: false, family: (byte)family, variant: variant, newc: true);
                w.NewcBuilding.Add(c.State.Self);
                m.Targ = h.Of(c.State.Self);
                m.Push(1);                                                                                            // the ctor's gene expression made build call 1
                m.Block();
                return;
            }
            int calls = m.Pop();
            if (calls < C2EWorld.NewcBuildCalls)                                  // FormBodyParts @004280E0: one more
            {
                if (calls + 1 == C2EWorld.NewcBuildCalls) w.NewcDrawPlane(C2ECaos.A(m.Targ!));   // the call that builds the parts
                m.Push(calls + 1);
                return;
            }
            w.NewcBuildDone(C2ECaos.A(m.Targ!));
            if (m.Targ is ScriptedAgent nc) nc.Scripts.Execute(10, CaosVar.Of(0), CaosVar.Of(0), CaosVar.Of(0));
            m.UnBlock();
        });
    }

    // CODE @0045EB60 (CODF/CODG/CODS @0045E920/9E0/AA0): the event (family, genus, species) of the script on TARG's
    // top VM, -1 if it runs none. An unscripted (native) agent here runs none.
    MacroScript? Running(CaosMachine m) => m.Target is ScriptedAgent sa ? sa.Scripts.Top.Script : null;
    // C++ ostream << double (%g, six significant digits, exponent of at least three digits)
    static string PF(double d)
    {
        if (double.IsNaN(d)) return "nan";
        if (double.IsInfinity(d)) return d > 0 ? "inf" : "-inf";
        if (d == 0) return "0";
        string e = d.ToString("E5", System.Globalization.CultureInfo.InvariantCulture);   // d.ddddde+xxx
        int x = int.Parse(e[(e.IndexOf('E') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        if (x < -4 || x >= 6)
        {
            string mant = e[..e.IndexOf('E')];
            if (mant.Contains('.')) mant = mant.TrimEnd('0').TrimEnd('.');
            return $"{mant}e{(x < 0 ? '-' : '+')}{Math.Abs(x):000}";
        }
        string f = d.ToString("F" + Math.Max(0, 5 - x), System.Globalization.CultureInfo.InvariantCulture);
        return f.Contains('.') ? f.TrimEnd('0').TrimEnd('.') : f;
    }
    // DBG# @0045ED80 / DBGA @0045F3F0: a value of TARG's top machine / of TARG's OVxx, as the C++ streams print it
    string StreamAgent(ICaosAgent? a) => a is { Alive: true } ? ((uint)a.Unid).ToString(System.Globalization.CultureInfo.InvariantCulture) : "NULL";
    string StreamVar(CaosVar v) => v.Type switch
    {
        Caos.CaosType.Int => v.Int.ToString(System.Globalization.CultureInfo.InvariantCulture),
        Caos.CaosType.Float => PF(v.Float),
        Caos.CaosType.String => v.String,
        _ => StreamAgent(v.Agent),
    };
    string BadDbg(int n) => "Invalid parameter to DBG#/DBGA " + n.ToString(System.Globalization.CultureInfo.InvariantCulture);   // catalogue "caos" tag, entry 0x3F
}
