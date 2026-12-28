namespace Anima.C2E.Caos;

/// <summary>
/// The scheduling side of AgentHandlers.obj: TICK, MESG WRIT/WRT+, CALL,
/// plus game variables and agent counting. World-specific commands (ATTR, physics, sprites...) are
/// the host's to register.
/// </summary>
static class AgentHandlers
{
    public static void Register(CaosVm vm)
    {
        vm.Command("TICK", m => Scripted(m.Target).Scripts.SetTimer(m.FetchInt()));   // @004528F0, on TARG
        vm.Int("TICK", m => Scripted(m.Target).Scripts.TimerPeriod);

        vm.Command("MESG WRIT", m =>                                 // @004529A0 = WRT+ a msg 0 0 0
        {
            var to = FetchMessageTarget(m);
            int msg = m.FetchInt();
            Write(m, to, msg, new CaosVar(), new CaosVar(), 0);
        });
        vm.Command("MESG WRT+", m =>                                 // @00452A60
        {
            var to = FetchMessageTarget(m);
            int msg = m.FetchInt();
            var p1 = m.FetchGeneric();
            var p2 = m.FetchGeneric();
            Write(m, to, msg, p1, p2, m.FetchInt());
        });

        vm.Command("CALL", m =>                                      // @00450AA0, on OWNR; an invalid handle is ThrowInvalidAgentHandle(8)
        {
            var owner = m.Owner ?? throw new CaosRunError(CaosRunError.InvalidAgentHandle, "CALL without OWNR");
            int ev = m.FetchInt();
            var p1 = m.FetchGeneric();
            var p2 = m.FetchGeneric();
            Scripted(owner).Scripts.Call(m, ev, p1, p2);
        });

        vm.Command("JECT", m =>                                      // GeneralHandlers @0046AEE0: 1 remove, 2 events, 4 install
        {
            string file = m.FetchString();
            int flags = m.FetchInt();
            string? path = m.World.BootstrapDir == null ? null : CosInstaller.FindBootstrapFile(m.World.BootstrapDir, file);
            if (path == null) { m.Output?.Append($"JECT: {file} not found\n"); return; }
            CosInstaller.Inject(m.World, path, (flags & 2) != 0, (flags & 4) != 0, (flags & 1) != 0, m.Output);
        });

        vm.Variable("GAME", m =>
        {
            string name = m.FetchString();
            if (!m.World.Game.TryGetValue(name, out var v)) m.World.Game[name] = v = new CaosVar();
            return v;
        });
        vm.Command("DELG", m => m.World.Game.Remove(m.FetchString()));
        // GAMN @00466950 → World::GetNextGameVar @005204F0: the game variables are a map<string> (byte order);
        // "" gives the first, a name its successor, the last or an unknown name "".
        vm.String("GAMN", m =>
        {
            string prev = m.FetchString();
            var keys = m.World.Game.Keys.Order(StringComparer.Ordinal).ToList();
            if (prev.Length == 0) return keys.Count > 0 ? keys[0] : "";
            int k = keys.IndexOf(prev);
            return k >= 0 && k + 1 < keys.Count ? keys[k + 1] : "";
        });
        // EAME @00466BA0: App::GetEameVar, the same lookup on the engine's own table
        vm.Variable("EAME", m =>
        {
            string name = m.FetchString();
            if (name.Length == 0) throw new CaosRunError(CaosRunError.BasicException, "Empty string EAME variables not allowed");   // GetEameVar @00557C60 throws BasicException
            if (!m.World.Eame.TryGetValue(name, out var v)) m.World.Eame[name] = v = new CaosVar();
            return v;
        });

        vm.String("BUTY", _ => "Look, it just IS, okay!");           // @00464970
        vm.String("GNAM", m => m.World.GameName);                    // @00469070 App::GetGameName
        // MODU @00462970: DisplayAndModuleString @0053D260 = "OriginalDisplay DirectX" + " (" + module list + ")"
        vm.String("MODU", m => "OriginalDisplay DirectX (" + (m.World.ModuleList ?? "no modules") + ")");
        // DELE @004668C0 (App::DeleteEameVar @00557DC0) and EAMN @00466A30 (App::GetNextEameVar @00557CA0): as DELG / GAMN
        vm.Command("DELE", m => m.World.Eame.Remove(m.FetchString()));
        vm.String("EAMN", m =>
        {
            string prev = m.FetchString();
            var keys = m.World.Eame.Keys.Order(StringComparer.Ordinal).ToList();
            if (prev.Length == 0) return keys.Count > 0 ? keys[0] : "";
            int k = keys.IndexOf(prev);
            return k >= 0 && k + 1 < keys.Count ? keys[k + 1] : "";
        });

        vm.Int("FMLY", m => m.Target.Family);                       // on TARG
        vm.Int("GNUS", m => m.Target.Genus);
        vm.Int("SPCS", m => m.Target.Species);
        vm.Int("WTIK", m => m.World.Tick);
        vm.Int("TOTL", m =>
        {
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
            return m.Host.FindByFgs(f, g, s).Count();
        });
    }

    static ICaosScripted Scripted(ICaosAgent a) =>
        a as ICaosScripted ?? throw new CaosRunError(CaosRunError.Unsupported, "agent has no scripts");

    // Both MESG commands check the target right after fetching it: a null handle is ThrowInvalidAgentHandle(9), before any other argument.
    static ICaosAgent FetchMessageTarget(CaosMachine m) =>
        m.FetchAgent() ?? throw new CaosRunError(CaosRunError.NullAgentHandle, "MESG to a null agent");

    /// <summary>The sender (FROM) is OWNR. The target is already checked.</summary>
    static void Write(CaosMachine m, ICaosAgent to, int msg, CaosVar p1, CaosVar p2, int delay)
    {
        m.World.WriteMessage(Scripted(to), m.Owner, msg, p1, p2, delay);
    }
}
