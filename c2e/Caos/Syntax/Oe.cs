using System.Buffers.Binary;
using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>Line numbers of CAOS.catalogue "orderiser".</summary>
enum Oe
{
    SyntaxError, InvalidCommand, FailedToClose, ExpectedString, ExpectedSubcommand, ExpectedVariable, ExpectedNumeric,
    ExpectedAgent, ExpectedComparison, LabelExpected, AtToken, UnresolvedLabel, AlreadyTopLevel, MismatchedBlock,
    NextWithoutEnum, UntlWithoutLoop, RepeWithoutReps, LabelDefined, ExpectedByteString, ByteRange, ExpectedAny, ExpectedByte,
}
