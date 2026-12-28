using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterPorts()
    {
        // INEW @0046F940: index, name, description, x, y, message number
        vm.Command("PRT: INEW", m =>
        {
            var t = T(m);
            int i = m.FetchInt(); string name = m.FetchString(), desc = m.FetchString();
            int x = m.FetchInt(), y = m.FetchInt(), msg = m.FetchInt();
            Bundle(t).CreateInput(t.Id, i, name, desc, x, y, msg);
        });
        // ONEW @0046FAC0
        vm.Command("PRT: ONEW", m =>
        {
            var t = T(m);
            int i = m.FetchInt(); string name = m.FetchString(), desc = m.FetchString();
            int x = m.FetchInt(), y = m.FetchInt();
            Bundle(t).CreateOutput(t.Id, i, name, desc, x, y);
        });
        vm.Command("PRT: IZAP", m => { var t = T(m); Bundle(t).ZapInput(m.FetchInt()); });     // @0046FC30
        vm.Command("PRT: OZAP", m => { var t = T(m); Bundle(t).ZapOutput(m.FetchInt()); });    // @0046FCC0
        // JOIN @0046FD50: out agent, out index, in agent, in index; a missing index or port is run error 0xF
        vm.Command("PRT: JOIN", m =>
        {
            var oa = m.FetchAgent(); int oi = m.FetchInt();
            var o = oa == null ? null : C2ECaos.A(oa).Ports?.GetOutput(oi) ?? throw new CaosRunError(0xF, $"PRT: JOIN output {oi}");
            var ia = m.FetchAgent(); int ii = m.FetchInt();
            var i = ia == null ? null : C2ECaos.A(ia).Ports?.GetInput(ii) ?? throw new CaosRunError(0xF, $"PRT: JOIN input {ii}");
            if (o == null || i == null) throw new CaosRunError(CaosRunError.NullAgentHandle, "PRT: JOIN of a null agent");
            i.Connect(o);
        });
        // SEND @0046FEC0 → OutputPort::Signal @004AAA00: each listener's countdown = 200, and the message number its port
        // has goes to its owner, from the output's owner, with the value and an empty second parameter (queued as MESG WRIT)
        // ECON @0046F2E0: ENUM-style loop over the agent and everything connected to it through ports, found breadth-first
        // (ScanAgent @0046F250: ScanInputs @0046F0C0 = the owner of each input's output, then ScanOutputs @0046F180 = the owner of
        // each listener, per port in index order; AddAgent @0046EEE0 skips invalid and repeated agents). The agent first.
        vm.Command("ECON", m =>
        {
            int next = m.ReadI32();
            var a0 = m.FetchAgent() ?? throw new CaosRunError(CaosRunError.NullAgentHandle, "ECON of a null agent");
            var ids = new List<long> { C2ECaos.A(a0).Id };
            var found = new List<ICaosAgent> { a0 };
            void Add(long id)
            {
                if (ids.Contains(id) || w.Get(id) is not { } ag) return;
                ids.Add(id); found.Add(h.Of(ag));
            }
            for (int k = 0; k < found.Count; k++)
            {
                var b = C2ECaos.A(found[k]).Ports;
                if (b == null) continue;
                foreach (var ip in b.Inputs) if (ip?.From != null) Add(ip.From.Owner);
                foreach (var op in b.Outputs) if (op != null) foreach (var l in op.Listeners) Add(l.Owner);
            }
            GeneralHandlers.EnumAgents(m, next, found);
        });
        vm.Command("PRT: SEND", m =>
        {
            var t = T(m);
            int idx = m.FetchInt();
            var v = m.FetchGeneric();
            var o = t.Ports?.GetOutput(idx) ?? throw new CaosRunError(0xF, $"PRT: SEND {idx}");
            foreach (var l in o.Listeners.ToArray())
            {
                l.Countdown = 200;
                if (w.Get(l.Owner) is { } to && w.Get(o.Owner) is { } from)
                    h.World.WriteMessage(h.Of(to), h.Of(from), l.Message, v, new CaosVar(), 0);
            }
        });
        // BANG @0046FFD0: each input, then each output, is cut when (idum*100 >> 15) + 1 < n (one idum step each, cut or not)
        vm.Command("PRT: BANG", m =>
        {
            var t = T(m);
            int n = m.FetchInt();
            bool Hit() { unchecked { w.Idum = w.Idum * 0x19660Du + 0x3C6EF35Fu; return ((int)((w.Idum >> 17) * 100) >> 15) + 1 < n; } }
            var b = Bundle(t);
            for (int k = 0; k < b.Inputs.Count; k++) if (Hit()) b.Inputs[k]?.Disconnect();
            for (int k = 0; k < b.Outputs.Count; k++) if (Hit()) b.Outputs[k]?.KillAllConnections();
        });
        // KRAK @00470110: agent, 0 = input / else output, index
        vm.Command("PRT: KRAK", m =>
        {
            var t = T(m);
            var a = m.FetchAgent(); int io = m.FetchInt(), idx = m.FetchInt();
            var b = a == null ? null : C2ECaos.A(a).Ports;
            if (io == 0) { if (b?.GetInput(idx) is { } ip) ip.Disconnect(); else throw new CaosRunError(0xF, $"PRT: KRAK input {idx}"); }
            else { if (b?.GetOutput(idx) is { } op) op.KillAllConnections(); else throw new CaosRunError(0xF, $"PRT: KRAK output {idx}"); }
        });
        vm.Int("PRT: ITOT", m => T(m).Ports?.Inputs.Count ?? 0);      // @00470200
        vm.Int("PRT: OTOT", m => T(m).Ports?.Outputs.Count ?? 0);     // @00470280
        // FROM @0046F610: the index of the output port input idx listens to: -1 no such port, -2 not connected, -3 its owner is
        // gone, -4 not in the owner's list
        vm.Int("PRT: FROM", m =>
        {
            var t = T(m);
            var ip = t.Ports?.GetInput(m.FetchInt());
            if (ip == null) return -1;
            if (ip.From == null) return -2;
            if (w.Get(ip.From.Owner) is not { } src) return -3;
            return src.Ports?.Outputs.IndexOf(ip.From) is >= 0 and var k ? k : -4;
        });
        // NAME @0046F790: agent, 0 = input / else output, index; a null agent is run error 9, no such port gives ""
        vm.String("PRT: NAME", m =>
        {
            var a = m.FetchAgent(); int io = m.FetchInt(), idx = m.FetchInt();
            if (a == null) throw new CaosRunError(CaosRunError.NullAgentHandle, "PRT: NAME of a null agent");
            var b = C2ECaos.A(a).Ports;
            return (io == 0 ? b?.GetInput(idx)?.Name : b?.GetOutput(idx)?.Name) ?? "";
        });
    }

    // --- ports: PortHandlers @0046F450..00470280, the PortBundle at Agent +0xAFC (Ports.cs). Every one needs a
    // valid TARG (run error 7) except JOIN / KRAK / NAME / SEND's agent operands.
    PortBundle Bundle(Agent a) => a.Ports ??= new PortBundle();
}
