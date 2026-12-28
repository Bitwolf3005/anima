using System;
using System.Collections.Generic;
using System.Linq;

namespace Anima.C2E.Life{
    /// <summary>Which quirks are fixed. Empty = the original engine. World-wide, on
    /// <see cref="EngineState.Quirks"/>.</summary>
    public sealed class Quirks
    {
        ulong _fixed;

        public static readonly IReadOnlyList<Quirk> All =
            ((Quirk[])Enum.GetValues(typeof(Quirk))).Where(q => q != Quirk.ReservedBit8).ToArray();

        /// <summary>True if this quirk is switched to the fixed behaviour.</summary>
        public bool Fixed(Quirk q) => (_fixed & (1UL << (int)q)) != 0;

        public void Set(Quirk q, bool fix)
        {
            if (fix) _fixed |= 1UL << (int)q; else _fixed &= ~(1UL << (int)q);
        }

        public bool AnyFixed => _fixed != 0;

        /// <summary>The bit set, for saving.</summary>
        public ulong Bits { get => _fixed; set => _fixed = value; }

        /// <summary>Kebab-case name: MateMutationUnscaled -> mate-mutation-unscaled.</summary>
        public static string Name(Quirk q)
        {
            var s = q.ToString();
            var b = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsUpper(c) && i > 0) b.Append('-');
                if (char.IsDigit(c) && i > 0 && !char.IsDigit(s[i - 1])) b.Append('-');
                b.Append(char.ToLowerInvariant(c));
            }
            return b.ToString();
        }

        public static bool TryParse(string name, out Quirk q)
        {
            foreach (var x in All)
                if (Name(x) == name) { q = x; return true; }
            q = default; return false;
        }

        /// <summary>Apply "name=fix", "name=engine", "name" (= fix) or "all=fix".</summary>
        public void Apply(string spec)
        {
            var parts = spec.Split('=');
            string name = parts[0].Trim();
            string val = parts.Length > 1 ? parts[1].Trim() : "fix";
            bool fix = val switch
            {
                "fix" or "fixed" or "1" or "on" => true,
                "engine" or "bug" or "0" or "off" => false,
                _ => throw new ArgumentException($"quirk value '{val}': use fix or engine"),
            };
            if (name == "all") { foreach (var x in All) Set(x, fix); return; }
            if (!TryParse(name, out var q))
                throw new ArgumentException($"unknown quirk '{name}'; known: {string.Join(", ", All.Select(Name))}");
            Set(q, fix);
        }

        public override string ToString() =>
            AnyFixed ? string.Join(",", All.Where(Fixed).Select(Name)) : "engine";
    }
}
