namespace Anima.C2E.Physics;

/// <summary>
/// The engine's <c>Presence</c> (Presence.obj, 0x6C bytes at Agent+0xCAC): the rotation physics an agent
/// with ATTR 1024/2048 gets, from the disassembly. Not reached by the DS or C3 bootstraps; only
/// by hand-typed CAOS (ATTR 1024, SPIN, ...). Arithmetic as the engine does it: x87 intermediates (done in
/// double here), every stored field a float.
///
/// Layout (engine offsets): +0 spin (float, angular velocity, kept in [0, 2π)), +4 its unit vector,
/// +0C relative velocity (Vector2D: the agent's velocity in the facing basis), +14 facing angle (+18 vector),
/// +20 centre x, +24 centre y, +28 radius, +2C radius², +30 an Angle set to π/4 (+34 vector; never read by
/// the functions ported so far), +3C = 12 (poses), +40 = 8 (pose step), +44..+5C pointers into the Agent
/// (velocity +BB8, position +BCC, width +C60, height +C64, aero +C00, elas +BFC, fric +BF8), +60/+64/+68 floats
/// (0: spin damping, 0: damping of the relative x, 0: damping of the relative y; no writer found yet).
/// </summary>
public sealed class Presence
{
    // 1/(2π) as the engine has it: a float32 at 0x005ace7c (0x3E22F983); Ghidra labels it __real@4@3ffca2f9...
    // but every use is `FMUL float ptr`, so only the 4 bytes count (checked against engine.exe, s113).
    internal static readonly double InvTwoPi = (double)0.15915493667125702f;

    public float Spin;                    // +0
    public float SpinVecX, SpinVecY;      // +4, +8
    public float RelX, RelY;              // +C, +10
    public float Facing;                  // +14
    public float FacingVecX, FacingVecY;  // +18, +1C
    public float CentreX, CentreY;        // +20, +24
    public float Radius, RadiusSq;        // +28, +2C
    public Angle Spare;                   // +30..+38
    public int Poses = 12;                // +3C
    public int PoseStep = 8;              // +40
    public float SpinDamp, RelXDamp, RelYDamp;   // +60, +64, +68

    readonly Agent a;                     // +44..+5C point into this agent

    /// <summary>Presence::Presence @00580AF0.</summary>
    public Presence(Agent agent)
    {
        a = agent;
        Spin = (float)Angle.BoundRadians(0.0);
        (SpinVecX, SpinVecY) = Angle.ConvertAngleToVectorInRadians(0f);
        Facing = (float)Angle.BoundRadians(0.0);
        (FacingVecX, FacingVecY) = Angle.ConvertAngleToVectorInRadians(0f);
        Spare = default;
        Spare.Radians = (float)Angle.BoundRadians(0.0);
        (Spare.VecX, Spare.VecY) = Angle.ConvertAngleToVectorInRadians(0f);
        // +20/+24 come from uninitialised locals in the engine (overwritten by UpdateFromAgent before any read).
        CentreX = CentreY = 0f;
        Radius = RadiusSq = 0f;
        Spare.Radians = (float)Angle.BoundRadians(0.7853982f);
        // DS's saved agents have the vector of π/4 here (0.707, -0.707), not of 0
        (Spare.VecX, Spare.VecY) = Angle.ConvertAngleToVectorInRadians(Spare.Radians);
        RelX = RelY = 0f;
        SpinDamp = RelXDamp = RelYDamp = 0f;
    }

    /// <summary>Presence::SetFacingAngle @00580CD0: the angle's three floats, then UpdateFromAgent.</summary>
    public void SetFacingAngle(Angle an)
    {
        Facing = an.Radians; FacingVecX = an.VecX; FacingVecY = an.VecY;
        UpdateFromAgent();
    }

    /// <summary>GetVectorRelativeToBasis @005805B0 (v given in the world, basis a unit vector):
    /// (v.y * b.x + b.y * v.x, v.y * b.y - b.x * v.x).</summary>
    static (float X, float Y) Relative(double vx, double vy, float bx, float by)
        // @005805B0 float-stores vy*bx, vy*by and -bx*vx; by*vx stays unrounded on the x87 stack (exact in a double)
        => ((float)((double)(float)(vy * bx) + by * vx), (float)((double)(float)(vy * by) + (double)(float)(-(double)bx * vx)));

    /// <summary>The engine's two-loop bound of an 80-bit value into [0, 2π); a NaN hangs it.</summary>
    static double Bound(double v) => Angle.BoundRadians(v);

    /// <summary>Presence::UpdateAgent @00580A70: the agent's velocity = RelX/RelY seen through the facing basis.</summary>
    void UpdateAgent()
    {
        var (x, y) = Relative(RelX, RelY, FacingVecX, FacingVecY);
        a.Vx = x; a.Vy = y;
    }

    /// <summary>Presence::UpdateAgentPosition @00580AB0: the agent's top left from the centre and radius
    /// (x = cx - width/2, y = (cy - height) + radius).</summary>
    public void UpdateAgentPosition()
    {
        a.X = (float)((double)CentreX - (double)(float)a.W * 0.5);
        a.Y = (float)(((double)CentreY - (double)(float)a.H) + (double)Radius);
    }

    /// <summary>Presence::GetPoseOffset @00580C80: trunc(facing * poses / (2π) + 0.5) (0 when it equals
    /// poses), times the pose step.</summary>
    public int GetPoseOffset()
    {
        double t = (double)Facing * Poses * InvTwoPi + 0.5;
        int n = (int)System.Math.Truncate(t);
        if (n == Poses) n = 0;
        return PoseStep * n;
    }

    /// <summary>Presence::UpdateFromAgent @00580960: radius = min(width, height)/2, centre from the box, the
    /// facing basis from the facing angle (negated: facing * (-1/(2π)) * 2π, bound), the relative velocity from
    /// the agent's velocity through it.</summary>
    public void UpdateFromAgent()
    {
        float w = (float)a.W, h = (float)a.H;
        // FCOMPP, TEST AH,0x41: the height unless it is greater than the width (a NaN takes the height).
        double m = (h > w) ? w : h;
        double r = m * 0.5;
        Radius = (float)r;
        RadiusSq = (float)(r * r);
        CentreX = (float)((double)w * 0.5 + (float)a.X);
        CentreY = (float)(((double)(float)a.Y + h) - r);
        double t = (double)Facing * -InvTwoPi * (double)Angle.TwoPi;
        // The engine bounds t on the x87 stack (FSTP [ebp-0x24], never read) but passes the float stored BEFORE
        // bounding ([ebp-4]) to ConvertAngleToVectorInRadians, so the bound has no effect here.
        var (bx, by) = Angle.ConvertAngleToVectorInRadians((float)t);
        (RelX, RelY) = Relative((float)a.Vx, (float)a.Vy, bx, by);
    }

    /// <summary>cos of the unrounded argument, sin of the argument stored as a float (FST [ebp-4] then FLD):
    /// the vector Presence::Update stores.</summary>
    static (float X, float Y) VecMixed(double angle)
    {
        double t = -(angle - (double)Angle.HalfPi);
        double c = System.Math.Cos(t);
        double s = System.Math.Sin((double)(float)t);
        return ((float)c, (float)-s);
    }

    /// <summary>Presence::Update @00580D00: facing += spin (bound), the spin decays towards 0 along the
    /// shorter way, the relative velocity is damped, then the agent's velocity is rebuilt.</summary>
    public void Update()
    {
        double sum = (double)Spin + (double)Facing;
        Facing = (float)Bound(sum);
        (FacingVecX, FacingVecY) = VecMixed(sum);

        double k = 1.0 - (double)SpinDamp;
        double v = ((double)3.1415927f < (double)Spin)
            ? -(((double)Angle.TwoPi - (double)Spin) * k)
            : k * (double)Spin;
        Spin = (float)Bound(v);
        (SpinVecX, SpinVecY) = VecMixed(v);

        RelX = (float)((1.0 - (double)RelXDamp) * (double)RelX);
        RelY = (float)((1.0 - (double)RelYDamp) * (double)RelY);
        UpdateAgent();
    }

    /// <summary>TendTo @00580610: p2*p3 + (1 - p2)*p1 (x87, unrounded result).</summary>
    static double TendTo(float p1, float p2, float p3) => (double)p2 * p3 + (1.0 - (double)p2) * p1;

    /// <summary>Presence::ImpactWith @00580630 (this = A, o = B, p = the impact vector): the two circles are
    /// moved back along p to the point of contact (a quadratic), the normal is B's centre minus that point, both
    /// velocities are turned into the normal's frame, the normal components are blended (TendTo, by the
    /// aero difference) and scaled by the elasticity, the tangential ones by the friction, then turned back.
    /// Returns early (velocities untouched, A not moved) when the circles were already separating.</summary>
    public void ImpactWith(Presence o, float px, float py)
    {
        float ax = CentreX, ay = CentreY;
        float newX = ax, newY = ay;
        float rsum = (float)((double)o.Radius + Radius);
        double dx = (double)ax - px, dy = (double)ay - py;
        float dxf = (float)dx;
        float d2 = (float)(dx * dx + dy * dy);
        if (d2 != 0f)
        {
            double u1 = (double)o.CentreX - px, u2 = (double)o.CentreY - py;
            double w1 = (double)px - o.CentreX, w2 = (double)py - o.CentreY;
            double dyv = (double)ay - py;
            float b = (float)(2.0 * ((double)dxf * w1 + dyv * w2));
            double c = ((u2 * u2 + u1 * u1) - (double)rsum * rsum);
            double sq = System.Math.Sqrt((double)b * b - c * d2 * 4.0);
            double two = (double)d2 + d2;
            float t1 = (float)((sq - b) / two);
            double t2 = (-(double)b - sq) / two;
            double s = ((double)t1 < t2) ? t1 : t2;
            double om = 1.0 - s;
            float n14 = (float)(om * px), n10 = (float)(om * py);
            float l2c = (float)((double)ax * s);
            newX = (float)((double)l2c + n14);
            newY = (float)(s * ay + n10);
        }
        // Angle at [ebp-34]: radians 0, vector = convert(0); SetVector then overwrites the vector.
        var ang = default(Angle);
        ang.Radians = (float)Angle.BoundRadians(0.0);
        (ang.VecX, ang.VecY) = Angle.ConvertAngleToVectorInRadians(0f);
        ang.SetVector((float)((double)o.CentreX - newX), (float)((double)o.CentreY - newY));
        float arg = (float)((double)ang.Radians * -InvTwoPi * (double)Angle.TwoPi);
        var tmp = default(Angle);
        tmp.SetInRadians(arg);
        var (vax, vay) = Relative((float)a.Vx, (float)a.Vy, tmp.VecX, tmp.VecY);
        var (vbx, vby) = Relative((float)o.a.Vx, (float)o.a.Vy, tmp.VecX, tmp.VecY);
        if (d2 != 0f)
        {
            // FCOMP; TEST AH,0x41; JZ: moves only when vay > 0 (a NaN does not); else FCOMP; TEST AH,1; JZ: returns when vby >= 0.
            bool move = vay > 0f;
            if (!move && !(vby < 0f) && !float.IsNaN(vby)) return;
            CentreX = newX; CentreY = newY;
            UpdateAgentPosition();
        }
        float k = (float)System.Math.Abs((double)(float)o.a.Aero - (double)(float)a.Aero);
        float nvay = (float)(TendTo(vby, k, -vay) * (float)a.Elas);
        float nvby = (float)(TendTo(vay, k, -vby) * (float)o.a.Elas);
        float fax = (float)((double)vax * (float)a.Fric);
        float fbx = (float)((double)vbx * (float)o.a.Fric);
        var (rax, ray) = Relative(fax, nvay, ang.VecX, ang.VecY);
        a.Vx = rax; a.Vy = ray;
        var (rbx, rby) = Relative(fbx, nvby, ang.VecX, ang.VecY);
        o.a.Vx = rbx; o.a.Vy = rby;
    }

    /// <summary>Presence::IsImpactingWith @00580F00: not itself, this agent's aero factor not 0, and the
    /// distance between the centres smaller than the sum of the radii (a NaN is "no").</summary>
    public bool IsImpactingWith(Presence o)
    {
        if (ReferenceEquals(o, this)) return false;
        if (a.Aero == 0.0) return false;
        double rs = (double)Radius + (double)o.Radius;
        double dx = (double)CentreX - o.CentreX, dy = (double)CentreY - o.CentreY;
        return rs * rs > dy * dy + dx * dx;
    }
    /// <summary>Presence::Write @00580F70: spin Angle, relative velocity, facing Angle, Circle (centre, radius;
    /// Circle::Write @00580460), spare Angle, Poses, PoseStep (ints, raw 4 bytes), SpinDamp, then (+64) the two
    /// damping floats.</summary>
    public void Write(System.IO.BinaryWriter o)
    {
        new Angle { Radians = Spin, VecX = SpinVecX, VecY = SpinVecY }.Write(o);
        o.Write(RelX); o.Write(RelY);
        new Angle { Radians = Facing, VecX = FacingVecX, VecY = FacingVecY }.Write(o);
        o.Write(CentreX); o.Write(CentreY); o.Write(Radius);
        Spare.Write(o);
        o.Write(Poses); o.Write(PoseStep);
        o.Write(SpinDamp);
        o.Write(RelXDamp); o.Write(RelYDamp);
    }

    /// <summary>Presence::Read @00580FE0 (same order); archive version above 0x15 only, else false and nothing
    /// read. Circle::Read @00580490 sets +0xC (RadiusSq) to the radius read, not its square.</summary>
    public bool Read(System.IO.BinaryReader r, int fileVersion)
    {
        if (fileVersion <= 0x15) return false;
        var s = new Angle(); s.Read(r, fileVersion);
        (Spin, SpinVecX, SpinVecY) = (s.Radians, s.VecX, s.VecY);
        RelX = r.ReadSingle(); RelY = r.ReadSingle();
        var f = new Angle(); f.Read(r, fileVersion);
        (Facing, FacingVecX, FacingVecY) = (f.Radians, f.VecX, f.VecY);
        CentreX = r.ReadSingle(); CentreY = r.ReadSingle(); Radius = r.ReadSingle(); RadiusSq = Radius;
        Spare.Read(r, fileVersion);
        Poses = r.ReadInt32(); PoseStep = r.ReadInt32();
        SpinDamp = r.ReadSingle();
        RelXDamp = r.ReadSingle(); RelYDamp = r.ReadSingle();
        return true;
    }
}
