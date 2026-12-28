namespace Anima.C2E.Caos;

public sealed partial class CaosWorld
{
    /// <summary>World tick, game variables, the scriptorium and both message queues (in delivery order).</summary>
    public void Save(BinaryWriter o)
    {
        o.Write(Tick);
        CaosState.Write(o, Game);
        o.Write(Scriptorium.Slots.Count);
        foreach (var s in Scriptorium.Slots) { o.Write(s != null); if (s != null) CaosState.Write(o, s); }
        foreach (var q in new IReadOnlyCollection<CaosMessage>[] { now, later })
        {
            o.Write(q.Count);
            foreach (var m in q)
            {
                CaosState.Write(o, m.To); CaosState.Write(o, m.From); o.Write(m.Message);
                CaosState.Write(o, m.P1); CaosState.Write(o, m.P2); o.Write(m.Due);
            }
        }
        o.Write(deferred.Count);
        foreach (var d in deferred)
        {
            o.Write(d.Event); CaosState.Write(o, d.From); CaosState.Write(o, d.P1); CaosState.Write(o, d.P2);
        }
    }

    public void Load(BinaryReader i, Func<int, ICaosAgent?> find)
    {
        Tick = i.ReadInt32();
        CaosState.Read(i, Game, find);
        Scriptorium.Clear();
        for (int n = i.ReadInt32(); n > 0; n--)
            if (i.ReadBoolean()) Scriptorium.Add(CaosState.ReadScript(i)); else Scriptorium.AddEmptySlot();
        now.Clear(); later.Clear();
        for (int q = 0; q < 2; q++)
            for (int n = i.ReadInt32(); n > 0; n--)
            {
                var to = CaosState.ReadAgent(i, find) as ICaosScripted;
                var from = CaosState.ReadAgent(i, find);
                int msg = i.ReadInt32();
                var p1 = CaosState.ReadVar(i, find); var p2 = CaosState.ReadVar(i, find);
                int due = i.ReadInt32();
                if (to == null) continue;                       // sent to an agent that has died: never delivered
                var m = new CaosMessage(to, from, msg, p1, p2, due);
                if (q == 0) now.Enqueue(m); else later.Add(m);
            }
        deferred.Clear();
        for (int n = i.ReadInt32(); n > 0; n--)
        {
            int ev = i.ReadInt32();
            var from = CaosState.ReadAgent(i, find);
            var p1 = CaosState.ReadVar(i, find); var p2 = CaosState.ReadVar(i, find);
            deferred.Add(new(ev, from, p1, p2));
        }
    }
}
