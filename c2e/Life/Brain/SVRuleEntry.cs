using System;

namespace Anima.C2E.Life.Brain{
    /// <summary>One line of an SVRule: opcode, operand, the value codon and value/248 as a
    /// float (capped at 1).</summary>
    public struct SVRuleEntry
    {
        public int Opcode, Operand, Value;
        public float FloatValue;

        public SVRuleEntry(int opcode, int operand, int value, float floatValue)
        {
            Opcode = opcode; Operand = operand; Value = value; FloatValue = floatValue;
        }
    }
}
