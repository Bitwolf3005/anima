using System;
using System.Collections.Generic;

namespace Anima.C2E.Life.Biochemistry{
    /// <summary>
    /// An organ: a clock that triggers bioticks, life force, and the receptors, emitters and
    /// reactions that run on each biotick (Organ.obj). <see cref="Update"/> is Organ::Update
    /// @00417880.
    /// </summary>
    public sealed class Organ
    {
        // the four float targets (loci) and the biotick clock
        public readonly Locus ClockRate = new Locus(0.5f);
        public readonly Locus LifeForce = new Locus(0.5f);      // as a proportion of initial
        public readonly Locus RepairFactor = new Locus();
        public readonly Locus InjuryLocus = new Locus();
        public float Clock;                                     // +10, starts at biotick start
        public float InitialLifeForce, ShortTermLifeForce, LongTermLifeForce;
        public float RepairRate, EnergyCost, AtpDamage;
        public bool EnergyOk = true;
        public int ReceptorCount;
        public readonly List<Reaction> Reactions = new List<Reaction>();
        /// <summary>Receptors grouped by the locus they write; the group's value is averaged.</summary>
        public readonly List<List<Receptor>> ReceptorGroups = new List<List<Receptor>>();
        public readonly List<Emitter> Emitters = new List<Emitter>();

        public bool IsAlive => LongTermLifeForce > Biochemistry.MinLifeForce;

        public void Update(Biochemistry bio)
        {
            if (!(LongTermLifeForce > Biochemistry.MinLifeForce)) return;   // dead organ
            double s = (double)ClockRate.Value + Clock;
            Clock = (float)s;
            bool changed;
            if (!(s >= 1.0))
                changed = ProcessReceptors(bio, true);
            else
            {
                Clock = (float)(s - 1.0);                               // from the unrounded sum
                bool ok = ConsumeEnergy(bio);
                EnergyOk = ok;
                if (ok)
                {
                    ProcessAll(bio);
                    changed = true;                                     // ProcessAll's result | 1
                }
                else
                {
                    Injure(bio, AtpDamage);
                    changed = false;
                }
                changed |= RepairInjury(bio, ok);
                float inj = InjuryLocus.Value;
                if (inj != 0f && !float.IsNaN(inj))
                {
                    Injure(bio, (float)((double)inj * InitialLifeForce * 0.1f));
                    InjuryLocus.Value = 0f;
                }
                changed |= ProcessReceptors(bio, false);
            }
            if (changed) DecayLifeForce();
        }

        /// <summary>Organ::ConsumeEnergy @00417F80.</summary>
        bool ConsumeEnergy(Biochemistry bio)
        {
            if (!(bio.Concentrations[Biochemistry.Atp] >= EnergyCost)) return false;
            bio.SubChemical(Biochemistry.Atp, EnergyCost);
            bio.AddChemical(Biochemistry.Adp, EnergyCost);
            return true;
        }

        /// <summary>Organ::Injure @00417960.</summary>
        public void Injure(Biochemistry bio, float amount)
        {
            double v = (double)ShortTermLifeForce - amount;
            if (v < 0.0 || double.IsNaN(v)) v = 0.0;
            ShortTermLifeForce = (float)v;
            LifeForce.Value = (float)(v / InitialLifeForce);              // unrounded v
            bio.AddChemical(Biochemistry.Injury, (float)((double)amount / InitialLifeForce));
        }

        /// <summary>Organ::DecayLifeForce @004179A0.</summary>
        void DecayLifeForce()
        {
            double r = Biochemistry.RateOfDecay;
            double st = ShortTermLifeForce;
            ShortTermLifeForce = (float)(st - r * st);
            double lt = LongTermLifeForce;
            LongTermLifeForce = (float)(lt - r * lt);
            LifeForce.Value = (float)((double)ShortTermLifeForce / InitialLifeForce);
        }

        /// <summary>Organ::RepairInjury @004179D0.</summary>
        bool RepairInjury(Biochemistry bio, bool ok)
        {
            double d = (double)LongTermLifeForce - ShortTermLifeForce;
            double dStored = (float)d;
            LongTermLifeForce = (float)(LongTermLifeForce - d * RepairRate);   // unrounded d
            if (ok)
            {
                double r = dStored * RepairFactor.Value;
                ShortTermLifeForce = (float)(r + ShortTermLifeForce);
                bio.SubChemical(Biochemistry.Injury, (float)(r / InitialLifeForce));
            }
            LifeForce.Value = (float)((double)ShortTermLifeForce / InitialLifeForce);
            return dStored > 0.5 && ok;
        }

        /// <summary>Organ::ProcessAll @00417B10: emitters, then reactions.</summary>
        bool ProcessAll(Biochemistry bio)
        {
            bool any = false;
            foreach (Emitter e in Emitters)
            {
                double src = e.Source.Value;
                double v = (e.Flags & 4) != 0 ? 1.0 - src : src;       // read before the clock moves
                double s = (double)e.Rate + e.Accumulator;
                e.Accumulator = (float)s;
                if (!(s > 1.0)) continue;
                e.Accumulator = (float)((double)e.Accumulator - 1.0);    // from the stored sum
                if (v == 0.0 || double.IsNaN(v)) continue;
                double w = v - e.Threshold;
                double wStored = (float)w;
                if (!(w > 0.0)) continue;                               // unrounded w
                float amt = (e.Flags & 2) != 0 ? e.Gain : (float)(wStored * e.Gain);
                bio.AddChemical(e.Chemical, amt);
                if ((e.Flags & 1) != 0) e.Source.Value = 0f;
                any = true;
            }
            foreach (Reaction r in Reactions) any |= ProcessReaction(bio, r);
            return any;
        }

        static readonly double TwoPointTwo = 2.2f;                     // @005AC180, a double holding 2.2f

        /// <summary>Organ::ProcessReaction @00417E20.</summary>
        static bool ProcessReaction(Biochemistry bio, Reaction r)
        {
            double a = 1.0, b = 1.0;
            if (r.R1 != 0) a = (float)((double)bio.Concentrations[r.R1] / r.R1Amount);
            if (r.R2 != 0) b = (float)((double)bio.Concentrations[r.R2] / r.R2Amount);
            if (b < a || double.IsNaN(b) || double.IsNaN(a)) a = b;    // FCOM C0: less or unordered
            if (a == 0.0 || double.IsNaN(a)) return false;
            double e = (1.0 - r.Rate.Value) * 32.0;
            double q = Math.Pow(TwoPointTwo, e);                       // __CIpow
            q = Math.Pow(0.5, 1.0 / q);                                // __CIpow
            double x = (1.0 - q) * a;
            double xStored = (float)x;
            bio.SubChemical(r.R1, (float)(x * r.R1Amount));            // unrounded x
            bio.SubChemical(r.R2, (float)(xStored * r.R2Amount));
            bio.AddChemical(r.P1, (float)(xStored * r.P1Amount));
            bio.AddChemical(r.P2, (float)(xStored * r.P2Amount));
            return true;
        }

        /// <summary>Organ::ProcessReceptors @00417C30. Between bioticks
        /// (<paramref name="clockOnly"/>), a group stops at its first receptor that isn't a
        /// clock-rate receptor, and writes only if it counted one.</summary>
        internal bool ProcessReceptors(Biochemistry bio, bool clockOnly)
        {
            Quirks q = bio.Quirks;
            bool any = false;
            Receptor? last = null;                                     // ESI: the last receptor looked at
            foreach (List<Receptor> grp in ReceptorGroups)
            {
                int n = 0, nPos = 0, nNeg = 0;
                float sNom = 0f, sPos = 0f, sNeg = 0f;                 // float locals
                foreach (Receptor rc in grp)
                {
                    last = rc;
                    if (!rc.ClockRateReceptor && clockOnly) break;
                    int c = rc.Chemical;
                    if (c == 0) continue;
                    sNom = (float)((double)sNom + rc.Nominal);
                    any = true;
                    n++;
                    double x = (double)bio.Concentrations[c] - rc.Threshold;
                    double y;
                    if (x < 0.0 || double.IsNaN(x)) y = 0.0;
                    else if (x == 0.0) y = x;
                    else if ((rc.Flags & 2) != 0) y = rc.Gain;
                    else y = x * rc.Gain;
                    if ((rc.Flags & 1) != 0) { sNeg = (float)(y + sNeg); nNeg++; }
                    else { sPos = (float)(y + sPos); nPos++; }
                }
                if (clockOnly && n == 0) continue;
                if (grp.Count == 0 && q.Fixed(Quirk.EmptyReceptorGroup)) continue;   // fixed: no write
                if (last == null)
                    throw new InvalidOperationException(
                        "an empty receptor group would write through an uninitialised register");
                bool sum = q.Fixed(Quirk.ReceptorAveraging);           // fixed: add, don't average
                double o = n > 0 ? (sum ? sNom : (double)sNom / n) : 0.0;
                if (nPos > 0)
                {
                    o = (sum ? sPos : (double)sPos / nPos) + o;
                    if (o > 1.0) o = 1.0;
                }
                if (nNeg > 0)
                {
                    o = o - (sum ? sNeg : (double)sNeg / nNeg);
                    if (o < 0.0 || double.IsNaN(o)) o = 0.0;
                }
                if (q.Fixed(Quirk.DeathTestSums))
                {   // fixed: the group's own locus, and the value just worked out
                    Receptor r0 = grp.Count > 0 ? grp[0] : last;
                    if (r0.Organ == 1 && r0.Tissue == 3 && r0.Locus == 0) o = o > 0.0 ? 1.0 : 0.0;
                }
                else if (last.Organ == 1 && last.Tissue == 3 && last.Locus == 0)
                    // the creature's "die if non-zero" locus is all or nothing
                    o = ((double)sPos + sNom) - sNeg > 0.0 ? 1.0 : 0.0;
                last.Target.Value = (float)o;
            }
            return any;
        }
    }
}
