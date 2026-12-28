using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterRotation()
    {
        // VOIS name (command @00450C10, string r-value @00450D80): the target's voice, by catalogue tag (Voice::ReadData)
        vm.Command("VOIS", m => { var t = T(m); w.Voices.Set(t, m.FetchString()); });
        vm.String("VOIS", m => w.Voices.NameOf(T(m)));
        vm.Command("RGAM", _ => w.RefreshFromGameVariables());  // @004646F0 → App::RefreshFromGameVariables
        vm.Int("ATTR", m => T(m).Attr);
        vm.Command("SPIN", m => { var a = T(m); var an = Turns(m.FetchFloat()); a.Rot.SetFacingAngle(an); });  // @00450350 -> SetFacingAngle @00580CD0
        vm.Float("SPIN", m => ToTurns(T(m).Rot.Facing));                                                       // @004502C0
        vm.Command("AVEL", m => { var a = T(m); var an = Turns(m.FetchFloat()); a.Rot.Spin = an.Radians; a.Rot.SpinVecX = an.VecX; a.Rot.SpinVecY = an.VecY; });  // @0044FFA0
        vm.Float("AVEL", m => ToTurns(T(m).Rot.Spin));                                                         // @0044FF20 (GetAngularVelocity)
        vm.Command("VARC", m => { var a = T(m); var an = Turns(m.FetchFloat()); a.Rot.Spare = an; });          // @0044FD00 (SetViewArcSize)
        vm.Float("VARC", m => ToTurns(T(m).Rot.Spare.Radians));                                                // @0044FE00
        vm.Command("FVEL", m => { var a = T(m); a.Rot.RelY = m.FetchFloat(); });                               // @00450120 (+0x10)
        vm.Float("FVEL", m => T(m).Rot.RelY);                                                                  // @004500A0
        vm.Command("SVEL", m => { var a = T(m); a.Rot.RelX = m.FetchFloat(); });                               // @00450230 (+0xC)
        vm.Float("SVEL", m => T(m).Rot.RelX);                                                                  // @004501B0
        vm.Command("ADMP", m => { var a = T(m); a.Rot.SpinDamp = Clamp01(m.FetchFloat()); });                  // @00450760 (+0x60)
        vm.Float("ADMP", m => T(m).Rot.SpinDamp);                                                              // @004506E0
        vm.Command("FDMP", m => { var a = T(m); a.Rot.RelYDamp = Clamp01(m.FetchFloat()); });                  // @004508A0 (+0x68)
        vm.Float("FDMP", m => T(m).Rot.RelYDamp);                                                              // @00450820
        vm.Command("SDMP", m => { var a = T(m); a.Rot.RelXDamp = Clamp01(m.FetchFloat()); });                  // @004509E0 (+0x64)
        vm.Float("SDMP", m => T(m).Rot.RelXDamp);                                                              // @00450960
        // ROTN @0044FE90: SetSpriteFormat(first = pose step (+0x40), second = poses (+0x3C)), no validation
        vm.Command("ROTN", m => { var a = T(m); int step = m.FetchInt(); int poses = m.FetchInt(); a.Rot.PoseStep = step; a.Rot.Poses = poses; });
        // ANGL @00450450: Angle::SetVector((x, y) - centre) of the target's presence, returned in turns
        vm.Float("ANGL", m =>
        {
            var a = T(m); var p = a.Rot; float x = m.FetchFloat(), y = m.FetchFloat();
            var an = new Angle(); an.SetVector((float)((double)x - p.CentreX), (float)((double)y - p.CentreY));
            return ToTurns(an.Radians);
        });
        // VECX/VECY @00450520/@00450600: the unit vector of an angle in turns (cos / -sin of -(2π·a - π/2))
        vm.Float("VECX", m => { T(m); double t = -((double)m.FetchFloat() * Angle.TwoPi - (double)Angle.HalfPi); return (float)System.Math.Cos(t); });
        vm.Float("VECY", m => { T(m); double t = -((double)m.FetchFloat() * Angle.TwoPi - (double)Angle.HalfPi); return (float)-System.Math.Sin(t); });
        // BHVR @004569C0 → Agent::SetCreaturePermissions @00494AC0: each bit needs a script (IsThereAScript @00494A50: Scriptorium
        // FindScript with its fallbacks) for 1 → event 1, 2 → 2, 4 → 0, 8 → 3, 16 → 12; a missing one keeps the old BHVR
        // and throws 0x73
        vm.Command("BHVR", m =>
        {
            var a = T(m);
            int b = m.FetchInt();
            var sc = S(m).Scripts.World.Scriptorium;
            foreach (var (bit, ev) in new[] { (1, 1), (2, 2), (4, 0), (8, 3), (16, 12) })
                if ((b & bit) != 0 && !sc.Exists(a.Family, a.Genus, a.Species, ev))
                    throw new CaosRunError(0x73, $"Tried to set BHVR {b} when the agent doesn't have one of the appropriate scripts", b);
            a.Bhvr = b;
        });
        vm.Int("BHVR", m => T(m).Bhvr);
        // PAUS @00457270: Agent+0xA8C (the live flag) = (value != 1); PAUS r-value @004572F0: 1 when the flag is clear
        vm.Command("PAUS", m => { int v = m.FetchInt(); T(m).Paused = v == 1; });
        vm.Int("PAUS", m => T(m).Paused ? 1 : 0);
        vm.Variable("NAME", m =>
        {
            string n = ScriptedAgent.NameKey(m.FetchGeneric());
            var names = S(m).Names;
            if (!names.TryGetValue(n, out var v)) names[n] = v = new CaosVar();
            return v;
        });
        // DELN @00458510 -> Agent::DeleteNameVar @00494F20: the key is fetched first, then TARG checked (error 7)
        vm.Command("DELN", m => { string n = ScriptedAgent.NameKey(m.FetchGeneric()); S(m).Names.Remove(n); });
        // NAMN @00458670 -> Agent::GetNextNameVar @00494CB0: the variable holds a key; "" (string) gives the first key,
        // a key its successor in CAOSVar order (type first: int < float < string, then value); the last or an unknown key gives "".
        vm.Command("NAMN", m =>
        {
            var v = m.FetchVariable();
            var names = S(m).Names;
            var keys = names.Keys.Select(ScriptedAgent.KeyToVar).OrderBy(k => k, ScriptedAgent.KeyOrder).ToList();
            CaosVar? next = null;
            if (v.Type == CaosType.String && v.String.Length == 0 && keys.Count > 0) next = keys[0];
            else
            {
                int k = keys.FindIndex(x => ScriptedAgent.KeyOrder.Compare(x, v) == 0);
                if (k >= 0 && k + 1 < keys.Count) next = keys[k + 1];
            }
            if (next != null) v.Set(next); else v.Set("");
        });
    }

    // --- rotation physics (AgentHandlers @0044FD00..@004509E0 over Agent::GetPresence = Agent.Rot).
    // Every one starts with the TARG check (error 7), then fetches. The angle commands (SPIN, AVEL, VARC) take
    // turns (float), multiply by the float 2π in 80-bit, bound it for the stored angle and make the vector from the
    // unbounded value (cos from the unrounded t, sin from the float-stored one).
    static Angle Turns(float turns)
    {
        double f2 = (double)turns * (double)Angle.TwoPi;
        double t = -(f2 - (double)Angle.HalfPi);
        return new Angle { Radians = (float)Angle.BoundRadians(f2), VecX = (float)System.Math.Cos(t), VecY = (float)-System.Math.Sin((double)(float)t) };
    }
    static float Clamp01(float v) => v <= 1f ? (v < 0f ? 0f : v) : 1f;   // FCOM: a NaN falls to 1
    static float ToTurns(float radians) => (float)((double)radians * Presence.InvTwoPi);
}
