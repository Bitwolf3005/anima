using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>A CAOS variable's type byte (CAOSVar +8), as the VM stores it.</summary>
public enum CaosType { Int = 0, Float = 1, String = 2, Agent = 3 }
