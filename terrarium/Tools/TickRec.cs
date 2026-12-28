// Our side of the tick recorder. Writes the same files as a recorder module loaded into DS itself, so one reader
// handles both engines:
//   tickrec.bin      "TKR1", every N ticks a sample {SMPL, tick, rng, n} + per creature the CREC record (ptr, cls, life, attn, decn,
//                    x, y, room, drives, chem, moniker). ptr = our creature id; x, y = CAOS posx/posy minus (32, 28.5) as DS's.
//   tickrec-eco.bin  "ECO1", every M samples: tick, n, {room, family, genus, species} for each non-creature agent.
//   tickrec-evt.bin  "EVT1", every tick: type 1 appear (first seen), 3 life-state change (a = old, b = new), 4 stage change.
// Not written: tickrec-act.bin (stimuli, mating attempts, history hooks) and the rng field (ours has no LCG call count; 0).
// Only born creatures are recorded (DS also lists egg-state creatures at x,y = -9890).
using System.Text;
using Anima.C2E.Life.Faculties;

namespace Anima.Terrarium;

public sealed class TickRec : IDisposable
{
    readonly C2EWorld w;
    readonly int every, ecoEvery;
    readonly BinaryWriter smp, eco, evt;
    int nSamples;
    readonly Dictionary<long, (int State, int Stage)> seen = new();

    public TickRec(C2EWorld w, string dir, int every, int ecoEvery)
    {
        this.w = w; this.every = every; this.ecoEvery = ecoEvery;
        smp = Open(Path.Combine(dir, "tickrec.bin"), "TKR1");
        evt = Open(Path.Combine(dir, "tickrec-evt.bin"), "EVT1");
        eco = ecoEvery > 0 ? Open(Path.Combine(dir, "tickrec-eco.bin"), "ECO1") : null!;
    }

    static BinaryWriter Open(string path, string magic)
    {
        var b = new BinaryWriter(new BufferedStream(File.Create(path), 1 << 20));
        b.Write(Encoding.ASCII.GetBytes(magic));
        return b;
    }

    static void Mon(BinaryWriter b, string m)
    {
        var buf = new byte[40];
        Encoding.ASCII.GetBytes(m, 0, Math.Min(m.Length, 39), buf, 0);
        b.Write(buf);
    }

    void Chem(BinaryWriter b, Creature c) { for (int i = 0; i < 256; i++) b.Write((float)c.GetChemical(i)); }

    /// <summary>Call after each w.RunTick().</summary>
    public void Tick()
    {
        uint tick = w.Tick;
        foreach (var (id, c) in w.Creatures)
        {
            if (!c.Life.Born) continue;
            int st = (int)c.Life.State, sg = c.Life.Stage;
            if (!seen.TryGetValue(id, out var old)) { Evt(tick, 1, id, c, 0, st); }
            else
            {
                if (old.State != st) Evt(tick, 3, id, c, old.State, st);
                if (old.Stage != sg) Evt(tick, 4, id, c, old.Stage, sg);
            }
            seen[id] = (st, sg);
        }
        if (tick % every != 0) return;
        var live = w.Creatures.Where(kv => kv.Value.Life.Born).ToList();
        smp.Write(0x4C504D53u); smp.Write(tick); smp.Write(0u); smp.Write((uint)live.Count);
        foreach (var (id, c) in live)
        {
            smp.Write((uint)id);
            var ag = w.Get(id) as Agent;
            smp.Write(ag?.Family ?? 4); smp.Write(ag?.Genus ?? 0); smp.Write(ag?.Species ?? 0); smp.Write(0);
            smp.Write((int)c.Life.State); smp.Write(c.Life.Sex); smp.Write(c.Life.Stage); smp.Write(c.Life.Variant); smp.Write(c.Life.Age);
            smp.Write(c.Motor.LastAttention); smp.Write(c.Motor.Decision);
            smp.Write((float)((ag?.CentreX ?? -9858) - 32)); smp.Write((float)((ag?.CentreY ?? -9917) - 28.5));
            smp.Write(ag != null ? (w.Map.RoomOf(ag)?.Id ?? -1) : -1);
            for (int i = 0; i < 20; i++) smp.Write((float)c.GetDriveLevel(i));
            Chem(smp, c);
            Mon(smp, c.State.Moniker);
        }
        if (ecoEvery > 0 && nSamples % ecoEvery == 0)
        {
            var ag = w.Agents.Where(a => !a.Garbage && a.Kind != Kind.Creature && a.Kind != Kind.Hand).ToList();
            eco.Write(tick); eco.Write(ag.Count);
            foreach (var a in ag) { eco.Write(w.Map.RoomOf(a)?.Id ?? -1); eco.Write(a.Family); eco.Write(a.Genus); eco.Write(a.Species); }
        }
        nSamples++;
    }

    void Evt(uint tick, uint type, long id, Creature c, int a, int b)
    {
        evt.Write(tick); evt.Write(type); evt.Write((uint)id); evt.Write(a); evt.Write(b);
        Mon(evt, c.State.Moniker);
        Chem(evt, c);
    }

    public void Dispose() { smp.Dispose(); evt.Dispose(); eco?.Dispose(); }
}
