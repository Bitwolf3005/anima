using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterPhysics()
    {
        // --- physics: AERO @00455220 / ELAS @00455190 / FRIC @00454FC0 store the integer and the factor (PhysicsCore.Percent,
        // LessPercent); the r-values @00453E80 / @00453C30 / @00454120 read the integer. ACCG @004550E0 stores the float
        // and, under ATTR 128 with a non-zero value, clears +C10 (it moves again); r-value @00453F80.
        vm.Command("ACCG", m => { var a = T(m); float g = m.FetchFloat(); a.Accg = g; if ((a.Attr & 128) != 0 && g != 0f) a.Moving = true; });
        vm.Command("AERO", m => { var a = T(m); int n = m.FetchInt(); (a.AeroN, a.Aero) = (n, PhysicsCore.LessPercent(n)); });
        vm.Command("ELAS", m => { var a = T(m); int n = m.FetchInt(); (a.ElasN, a.Elas) = (n, PhysicsCore.Percent(n)); });
        vm.Command("FRIC", m => { var a = T(m); int n = m.FetchInt(); (a.FricN, a.Fric) = (n, PhysicsCore.LessPercent(n)); });
        vm.Float("ACCG", m => (float)T(m).Accg);
        vm.Int("AERO", m => T(m).AeroN);
        vm.Int("ELAS", m => T(m).ElasN);
        vm.Int("FRIC", m => T(m).FricN);
        // PERM @00452810: clamped to 1..100; then under ATTR 64 with a valid position, TestCurrentLocation(forced) (as
        // ATTR); a failure keeps the new PERM and throws 0x17 "ATTR/PERM change caused invalid map position". @00453F00 reads it.
        vm.Command("PERM", m =>
        {
            var a = T(m);
            int n = m.FetchInt();
            a.Perm = Math.Clamp(n, 1, 100);
            if ((a.Attr & 64) != 0 && !a.InvalidPosition
                && !(a.Kind == Kind.Creature ? TestMoveBy(a, 0f, 0f, true) : TestMoveTo(a, (float)a.X, (float)a.Y, true)))
                throw new CaosRunError(0x17, $"ATTR/PERM change caused invalid map position ({(float)n})", (float)n);
        });
        vm.Int("PERM", m => T(m).Perm);

        // --- what an agent sees: RNGE, and ESEE (OWNR's CanSee with its RNGE over FindByFgs, as ENUM)
        // RNGE @004562E0: only 1 < r < 2000 is stored, else run error 0x67 "Invalid range"
        vm.Command("RNGE", m =>
        {
            T(m); float r = m.FetchFloat();
            if (r <= 1f || r >= 2000f) throw new CaosRunError(0x67, "Invalid range");
            S(m).A.Range = r;
        });
        vm.Float("RNGE", m => S(m).A.Range);
        vm.Command("ESEE", m =>
        {
            int next = m.ReadI32();
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
            // @00463910: OWNR, else TARG (invalid TARG = invalid-handle error 7); FindBySightAndFGS @004A1890
            var me = (ScriptedAgent)(m.Owner ?? m.Targ ?? throw new CaosRunError(CaosRunError.InvalidTarg, "ESEE without OWNR"));
            GeneralHandlers.EnumAgents(m, next, h.FindByFgs(f, g, s)
                .Where(o => w.Senses.CanSee(me.A.Id, C2ECaos.A(o).Id, me.A.Range)).ToList());
        });

        // ETCH @00463AF0: OWNR (else TARG)'s box through AgentManager::FindByAreaAndFGS @004A17D0: FindByFGS, then
        // Agent::DoBoundsIntersect @004931C0, all edges inclusive; nothing skipped (OWNR itself, invisible agents
        // and creatures are found), in FindByFGS's order.
        vm.Command("ETCH", m =>
        {
            int next = m.ReadI32();
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
            var me = C2ECaos.A(m.Owner ?? m.Targ ?? throw new CaosRunError(CaosRunError.InvalidTarg, "ETCH without OWNR"));
            double l = me.X, t = me.Y, r = me.X + me.W, b = me.Y + me.H;
            var found = h.FindByFgs(f, g, s).Where(o =>
            {
                var a = C2ECaos.A(o);
                return l <= a.X + a.W && t <= a.Y + a.H && a.X <= r && a.Y <= b;
            });
            GeneralHandlers.EnumAgents(m, next, found.ToList());
        });
        vm.Float("RELX", m => { var a = Rel(m); var b = Rel(m); return (float)((float)b.CentreX - (float)a.CentreX); });
    }

    // RELX / RELY @00456500 / @004565E0: Agent::GetCentre @00494B80 (box centre) of the second minus the first
    Agent Rel(CaosMachine m) => C2ECaos.A(m.FetchAgent() ?? throw new CaosRunError(CaosRunError.NullAgentHandle, "RELX/RELY of NULL"));
}
