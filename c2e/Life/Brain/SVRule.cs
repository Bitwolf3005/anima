using System;

namespace Anima.C2E.Life.Brain{
    /// <summary>
    /// SVRule: 16 lines of the state-variable rule language that lobes and tracts run.
    /// <see cref="Run"/> is SVRule::ProcessGivenVariables @00406EE0 with all 69 opcodes and
    /// 16 operands.
    /// </summary>
    public sealed class SVRule
    {
        public const int Length = 16;
        public readonly SVRuleEntry[] Entries = new SVRuleEntry[Length];

        /// <summary>SVRule::operationTypes @005E0F0C: 0 none, 1 read an operand, 2 write.</summary>
        static readonly byte[] OperationTypes =
        {
            0, 2, 2, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
            0, 0, 1, 1, 2, 2, 1, 1, 1, 1, 1, 1, 0, 1, 1, 2, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
            1, 1, 1, 1, 1, 1, 1, 1, 1,
        };

        /// <summary>__real@4@3fef8000800080008000 @005AC094, about 1/65535.</summary>
        public static readonly float RandScale = Fp.FromBits(0x37800080);
        static readonly float Tenth = 0.1f;                // @005AC08C

        /// <summary>Set to an array of 69 * 17 counters to count executed (opcode, operand)
        /// pairs (operand 16 = none); for coverage checks only.</summary>
        public static long[]? Coverage;

        public SVRule Clone()
        {
            var r = new SVRule();
            Array.Copy(Entries, r.Entries, Length);
            return r;
        }

        /// <summary>SVRule::SetFloat @00409870: the float operand of line i (0-16), value in
        /// [-1, 1]. Line 16 is one past the table in the engine (the write lands in the next
        /// field); it is accepted and has no effect here.</summary>
        public bool SetFloat(int i, float v)
        {
            if (i < 0 || i > 16 || !(v >= -1f && v <= 1f)) return false;
            if (i < Length) { Entries[i].FloatValue = v; _code = null; }
            return true;
        }

        /// <summary>Lobe::SetSVFloat @00409280 / Tract::SetSVFloat @0040BEC0: 0-15 = the init
        /// rule, 16-31 = the update rule; other indexes are accepted and ignored.</summary>
        public static bool SetComponentFloat(BrainComponent c, int i, float v)
        {
            if (i < 0 || i >= 32) return true;
            return i < 16 ? c.InitRule.SetFloat(i, v) : c.UpdateRule.SetFloat(i - 16, v);
        }

        /// <summary>One decoded line (see <see cref="Decode"/>).</summary>
        struct Ins
        {
            /// <summary>The handler: the opcode for reads and for 0, 31 and 42; WriteBase +
            /// opcode for writes; HNop for lines that do nothing.</summary>
            public int H;
            /// <summary>Where a read takes its operand: 0 accumulator, 1-4 the arrays, 5 a
            /// random number, 6-8 chemicals, SConst a precomputed constant (0 for lines that
            /// are not reads). For a write, the array 1-4 is in <see cref="Arr"/>.</summary>
            public int Src, Arr;
            public int Value;
            public double Const;
            /// <summary>Index into <see cref="Coverage"/>, -1 for none.</summary>
            public int Cov;
        }

        const int WriteBase = 100, HNop = 200, SConst = 9;

        Ins[]? _code;

        /// <summary>Decode the 16 lines once, on the first run: operation type, operand kind
        /// and the constant operands (10-15). <see cref="Entries"/> must not change after the
        /// rule has run.</summary>
        Ins[] Decode()
        {
            var code = new Ins[Length];
            for (int i = 0; i < Length; i++)
            {
                SVRuleEntry e = Entries[i];
                int op = e.Opcode;
                int kind = op >= 0 && op < 69 ? OperationTypes[op] : -1;
                ref Ins c = ref code[i];
                c.Value = e.Value;
                c.Cov = kind >= 0 ? op * 17 + (kind != 0 ? e.Operand : 16) : -1;
                c.Src = SConst;
                if (kind == 0)
                    c.H = op == 0 || op == 31 || op == 42 ? op : HNop;
                else if (kind == 2)
                {
                    c.H = e.Operand >= 1 && e.Operand <= 4 ? WriteBase + op : HNop;
                    c.Arr = e.Operand;
                }
                else if (kind == 1)
                {
                    c.H = op;
                    switch (e.Operand)
                    {
                        case 0: case 1: case 2: case 3: case 4: case 5: case 6: case 7: case 8:
                            c.Src = e.Operand; break;
                        default:
                            c.Src = SConst;
                            c.Const = e.Operand switch
                            {
                                10 => 1.0,
                                11 => e.FloatValue,
                                12 => -e.FloatValue,
                                13 => (float)(e.FloatValue * 10.0),
                                14 => (float)(e.FloatValue * (double)Tenth),
                                15 => Fp.Fist((float)(e.FloatValue * 248.0)),
                                _ => 0.0,
                            };
                            break;
                    }
                }
                else c.H = HNop;
            }
            return _code = code;
        }

        /// <summary>
        /// Run the rule. Lobes pass the invalid variables as <paramref name="input"/> and
        /// <paramref name="dendrite"/>; tracts pass the source neuron's states and the
        /// dendrite's weights. Returns true if the rule registered the neuron as the spare
        /// (opcodes 31 and 42).
        /// </summary>
        public bool Run(float[] input, float[] dendrite, float[] neuron, float[] spare,
                        int srcId, int dstId, IReinforcementTarget? tract, float[] chems,
                        EngineState g)
        {
            Ins[] code = _code ?? Decode();
            long[]? cov = Coverage;
            double a = input[0];                          // accumulator
            double r = 0.0;                               // tend rate
            bool ret = false;
            int i = 0;
            while (true)
            {
                ref readonly Ins c = ref code[i];
                if (cov != null && c.Cov >= 0) cov[c.Cov]++;
                double v;
                switch (c.Src)
                {
                    case 0: v = a; break;
                    case 1: v = input[c.Value]; break;
                    case 2: v = dendrite[c.Value]; break;
                    case 3: v = neuron[c.Value]; break;
                    case 4: v = spare[c.Value]; break;
                    case 5: v = (float)(g.NextSigned() * (double)RandScale); break;
                    case 6: v = chems[(c.Value + srcId) % 256]; break;
                    case 7: v = chems[c.Value % 256]; break;
                    case 8: v = chems[(c.Value + dstId) % 256]; break;
                    default: v = c.Const; break;
                }
                float[] neu = neuron;
                switch (c.H)
                {
                    case 0: return ret;
                    case 31: ret = true; break;
                    case 42:
                        if (!(neuron[0] < spare[0]))
                        {
                            spare[2] = 0f;
                            neuron[2] = neuron[0];
                            ret = true;
                        }
                        break;
                    case WriteBase + 1: Arr(c.Arr, input, dendrite, neuron, spare)[c.Value] = 0f; break;
                    case WriteBase + 2: Arr(c.Arr, input, dendrite, neuron, spare)[c.Value] = (float)Fp.Clamp1(a); break;
                    case WriteBase + 34:
                        {
                            float[] arr = Arr(c.Arr, input, dendrite, neuron, spare);
                            arr[c.Value] = (float)Fp.Clamp1(a + arr[c.Value]);
                        }
                        break;
                    case WriteBase + 35:
                        {
                            float[] arr = Arr(c.Arr, input, dendrite, neuron, spare);
                            arr[c.Value] = (float)Fp.Clamp1(r * arr[c.Value] + (1.0 - r) * a);
                        }
                        break;
                    case WriteBase + 45:
                        {
                            double av = a < 0.0 ? -a : a;
                            Arr(c.Arr, input, dendrite, neuron, spare)[c.Value] = av > 1.0 ? 1f : av < 0.0 ? 0f : (float)av;
                        }
                        break;
                    case 3: a = v; break;
                    case 4: if (a != v) i++; break;
                    case 5: if (a == v) i++; break;
                    case 6: if (a <= v) i++; break;
                    case 7: if (v <= a) i++; break;
                    case 8: if (a < v) i++; break;
                    case 9: if (v < a) i++; break;
                    case 10: if (v != 0.0) i++; break;
                    case 11: if (v == 0.0) i++; break;
                    case 12: if (v <= 0.0) i++; break;
                    case 13: if (0.0 <= v) i++; break;
                    case 14: if (v < 0.0) i++; break;
                    case 15: if (0.0 < v) i++; break;
                    case 16: a = (float)(v + a); break;
                    case 17: a = (float)(a - v); break;
                    case 18: case 29: a = (float)(v - a); break;
                    case 19: a = (float)(v * a); break;
                    case 20: if (v != 0.0) a = (float)(a / v); break;
                    case 21: if (a != 0.0) a = (float)(v / a); break;
                    case 22: if (v < a) a = v; break;
                    case 23: if (a < v) a = v; break;
                    case 24: r = Math.Abs(v); break;
                    case 25: a = (float)(v * r + (1.0 - r) * a); break;
                    case 26: a = -v; break;
                    case 27: a = v < 0.0 ? -v : v; break;
                    case 28: a = a <= v ? (float)(v - a) : (float)(a - v); break;
                    case 32: a = v > 1.0 ? 1.0 : v < 0.0 ? 0.0 : v; break;
                    case 33: a = v > 1.0 ? 1.0 : v < -1.0 ? -1.0 : v; break;
                    case 36: if (neu[1] < v) neu[1] = 0f; break;      // nominal threshold
                    case 37: r = v; break;                            // leakage rate
                    case 38: neu[1] = (float)(v * r + (1.0 - r) * neu[1]); break;   // rest state
                    case 39: neu[1] = (float)(v * neu[1]); break;     // input gain hi-lo
                    case 40: neu[0] = (float)(v * neu[0] + (1.0 - v) * neu[1]); break; // persistence
                    case 41: neu[0] = (float)((double)g.NextSigned() * v * RandScale + neu[0]); break;
                    case 43:
                        if (tract != null && tract.Reinforces) tract.StToLtRate = (float)Math.Abs(v);
                        break;
                    case 44:
                        // HandleSetLTtoSTRateAndDoCalc: on the rule's "dendrite" array
                        if (tract != null && tract.Reinforces)
                        {
                            double w0 = dendrite[0];
                            dendrite[0] = (float)((dendrite[1] - w0) * tract.StToLtRate + dendrite[0]);
                            dendrite[1] = (float)((w0 - dendrite[1]) * v + dendrite[1]);
                        }
                        break;
                    case 46: if (v == 0.0) return ret; break;
                    case 47: if (v != 0.0) return ret; break;
                    case 48: if (a == 0.0 && Goto(v, ref i)) return ret; break;
                    case 49: if (a != 0.0 && Goto(v, ref i)) return ret; break;
                    case 52: if (Goto(v, ref i)) return ret; break;
                    case 67: if (a < 0.0 && Goto(v, ref i)) return ret; break;
                    case 68: if (a > 0.0 && Goto(v, ref i)) return ret; break;
                    case 50:
                        if (v != 0.0)
                        {
                            double q = a / v;                 // FDIV, FST to acc, FADD from the register
                            neu[1] = (float)Fp.Clamp1(q + neu[1]);
                            a = (float)q;
                        }
                        break;
                    case 51:
                        {
                            double q = v * a;
                            neu[1] = (float)Fp.Clamp1(q + neu[1]);
                            a = (float)q;
                        }
                        break;
                    case 53: if (a < v) return ret; break;
                    case 54: if (v < a) return ret; break;
                    case 55: if (a <= v) return ret; break;
                    case 56: if (v <= a) return ret; break;
                    case 57: if (tract != null && tract.Reinforces) tract.Reward.Threshold = (float)Fp.Clamp1(v); break;
                    case 58: if (tract != null && tract.Reinforces) tract.Reward.Rate = (float)Fp.Clamp1(v); break;
                    case 59: if (tract != null && tract.Reinforces) SetChem(tract.Reward, v); break;
                    case 60: if (tract != null && tract.Reinforces) tract.Punish.Threshold = (float)Fp.Clamp1(v); break;
                    case 61: if (tract != null && tract.Reinforces) tract.Punish.Rate = (float)Fp.Clamp1(v); break;
                    case 62: if (tract != null && tract.Reinforces) SetChem(tract.Punish, v); break;
                    case 63: case 64: case 65: case 66:
                        {
                            // preserve / restore neuron or spare neuron SV: the engine indexes with
                            // round(v) % 8 (C remainder). A negative index would read the bytes before
                            // the state array; that is not modelled (no shipped rule can produce it).
                            int k = Fp.Fist(v) % 8;
                            if (k < 0) break;
                            float[] arr = c.H <= 64 ? neu : spare;
                            if (c.H == 63 || c.H == 65) arr[4] = arr[k]; else arr[k] = arr[4];
                        }
                        break;
                }
                i++;
                if (i > 15) return ret;
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        static float[] Arr(int k, float[] input, float[] dendrite, float[] neuron, float[] spare) =>
            k == 1 ? input : k == 2 ? dendrite : k == 3 ? neuron : spare;

        static void SetChem(ReinforcementDetails d, double v)
        {
            d.Chemical = (byte)(Fp.Ftol(v) & 0xFF);      // __ftol truncates
            d.Enabled = true;
        }

        /// <summary>Opcodes 48, 49, 52, 67, 68: jump forward to line round(v) (1-based); a
        /// target past line 16 stops.</summary>
        static bool Goto(double v, ref int i)
        {
            int t = unchecked(Fp.Fist(v) - 1);
            if (t > 16) return true;
            if (i < t) i = unchecked(Fp.Fist(v) - 2);
            return false;
        }
    }
}
