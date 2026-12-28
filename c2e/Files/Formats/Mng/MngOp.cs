using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Anima.C2E.Files{
    /// <summary>Expression operators (MusicExpression::ParseOperator 0052ADF0), numbered as in the engine.</summary>
    public enum MngOp { None = 0, Add, Subtract, Multiply, Divide, Mod, Div, Random, SineWave, CosineWave, Less, LessEquals, Greater, GreaterEquals, Equals }
}
