using System.Buffers.Binary;
using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>A compile error (Orderiser::ReportError @00507CF0); <see cref="SourceOffset"/> is what FormatErrorPos
/// points at.</summary>
public sealed class CaosException(string message, int sourceOffset) : Exception(message)
{
    public int SourceOffset { get; } = sourceOffset;
}
