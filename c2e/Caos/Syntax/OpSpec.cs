using System.IO.Compression;
using System.Text;

namespace Anima.C2E.Caos;

/// <summary>One op from caos.syntax (OpSpec::Write @005052B0).</summary>
public sealed record OpSpec(int Id, string Name, string Params, int FlowId, int Subtable,
                            string ParamNames, int Category, string Help, int Table);
