using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using Anima.C2E.Life.Genetics;

namespace Anima.C2E.Creatures;

/// <summary>
/// A creature's body-part sprites from the user's own install. Nothing here is
/// copied into the repo: the files are read at runtime.
///
/// <list type="bullet">
/// <item>Which part files a creature gets: the appearance genes (<see cref="Appearance"/>)
///   and the engine's nearest-file rule (<see cref="Resolve"/>).</item>
/// <item>The <c>.att</c> join points (<see cref="AttFile"/>) and the <c>.c16</c> pixels
///   (<see cref="SpriteFile"/>), tinted per pixel (<see cref="TintPixel"/>).</item>
/// </list>
/// </summary>
sealed class BodySprites : IBodyArt
{
    static readonly Dictionary<string, BodySprites?> _byDir = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The body art of that install folder, one per folder (its file lists and att reads are cached); null if
    /// <see cref="Available"/> is false.</summary>
    public static BodySprites? For(string installDir)
    {
        string key = Path.GetFullPath(installDir);
        lock (_byDir)
        {
            if (!_byDir.TryGetValue(key, out var b)) _byDir[key] = b = new BodySprites(installDir) is { Available: true } n ? n : null;
            return b;
        }
    }

    SkeletonBody? IBodyArt.Body(Anima.C2E.Life.Creature c, int stage) => Skeleton(c.GenomeData, c.Life.Sex, c.Life.Variant, stage);
    string? IBodyArt.LimbFile(int part, int species, int sex, int age, int variant) => Resolve(".c16", part, species, sex, age, variant);

    /// <summary>Part letters a..q; the engine's part numbers 0..16.</summary>
    public const int Parts = 17;
    /// <summary>Appearance region → parts (table @005E22C8): head, body, legs, arms, tail, hair.</summary>
    static readonly int[][] RegionParts = { new[] { 0, 14, 15 }, new[] { 1 }, new[] { 4, 3, 2, 7, 6, 5 },
                                            new[] { 9, 8, 11, 10 }, new[] { 13, 12 }, new[] { 16 } };

    readonly string[] _attDirs, _imageDirs, _overlayDirs;
    readonly Dictionary<string, List<(string path, int age, int variant, int sex, int genus, char part)>> _lists = new();

    /// <summary><paramref name="installDir"/> is the install folder; machine.cfg's auxiliary folders (a docked C3) are searched after it.</summary>
    public BodySprites(string installDir)
    {
        var d = InstallDirs.For(installDir);
        _attDirs = d.All(InstallDirs.BodyData).Where(Directory.Exists).ToArray();
        _imageDirs = d.All(InstallDirs.Images).Where(Directory.Exists).ToArray();
        _overlayDirs = d.All(InstallDirs.OverlayData).Where(Directory.Exists).ToArray();
    }

    public bool Available => _attDirs.Length > 0 && _imageDirs.Length > 0;

    // ------------------------------------------------------------------------------------
    // appearance genes
    // ------------------------------------------------------------------------------------

    /// <summary>
    /// (variant, species) per part: <see cref="ReadAppearanceGenes"/> once per stage 0..<paramref name="stage"/>
    /// on the same arrays, as DS calls it from CreateSkeleton at birth and from PreloadBodyPartsForNextAgeStage /
    /// ReloadSkeleton at each age change. The arrays start at zero (SetupDefaults).
    /// Gap: C2E saves the arrays (SkeletalCreature::Write, +0x128C/+0x12D0) and a load keeps them plus one call at the
    /// current stage (RemakeSkeletonAfterSerialisation → CreateSkeleton); we replay the history from the genome, which
    /// is the same for a creature that grew one stage at a time.
    /// </summary>
    public static (int variant, int species)[] Appearance(byte[] genome, int sex, int geneVariant, int stage)
    {
        var v = new int[Parts];
        var s = new int[Parts];
        for (int st = 0; st <= stage; st++) ReadAppearanceGenes(new Genome(genome, sex, geneVariant, st), v, s);
        var r = new (int, int)[Parts];
        for (int i = 0; i < Parts; i++) r[i] = (v[i], s[i]);
        return r;
    }

    /// <summary>
    /// The sprite half of <c>SkeletalCreature::ReadAppearanceGenes</c> @0042DFE0 (disasm/decompile s33a) on the variant
    /// (+0x128C) and species (+0x12D0) arrays, the genome at one stage (GetGeneType mode 0: switch-on == stage). Per genus
    /// gene: genus codon, 64 moniker codons, every part's species = genus; then a fresh scan of the appearance genes, each
    /// setting its region's parts (table @005E22C8) and counting tails (region 4) and hairs (region 5); with no hair (then
    /// no tail) gene, those parts copy the head's values read after the scan. The scan leaves the cursor at gend, so
    /// the outer loop never finds a second genus gene: only the first one at a stage counts. The counters are the call's
    /// own locals. The tint half (pigment, bleed) is <see cref="TintGenes"/>.
    /// </summary>
    static void ReadAppearanceGenes(Genome g, int[] v, int[] s)
    {
        int hairs = 0, tails = 0;
        g.Reset();
        while (g.GetGeneType(2, 1, 9))
        {
            int genus = g.Codon(0, 3);
            for (int k = 0; k < 64; k++) g.Codon(0, 255);
            Array.Fill(s, genus);
            g.Reset();
            while (g.GetGeneType(2, 2, 9))
            {
                int region = g.Codon(0, 5), sprite = g.Codon(0, 25), species = g.Codon(0, 4);
                foreach (int p in RegionParts[region]) { v[p] = sprite; s[p] = species; }
                if (region == 4) tails++;
                else if (region == 5) hairs++;
            }
            int hv = v[0], hs = s[0];
            if (hairs == 0) foreach (int p in RegionParts[5]) { v[p] = hv; s[p] = hs; }
            if (tails == 0) foreach (int p in RegionParts[4]) { v[p] = hv; s[p] = hs; }
        }
    }

    // ------------------------------------------------------------------------------------
    // which file
    // ------------------------------------------------------------------------------------

    static readonly Regex PartName = new("^([a-z])([0-7])([0-9])([a-z])$", RegexOptions.IgnoreCase);

    /// <summary><c>QuickFsp::FspCache</c> @0053FDA0: every part file in the folders, the game's
    /// own first, each in upper-case name order (as FindFirstFile on NTFS).</summary>
    /// <summary><paramref name="overlay"/>: the clothing files, "over_" + a part file name, in the Overlay Data folders.</summary>
    List<(string path, int age, int variant, int sex, int genus, char part)> Files(string ext, bool overlay = false)
    {
        lock (_lists)
        {
            string cacheKey = overlay ? "over" + ext : ext;
            if (_lists.TryGetValue(cacheKey, out var l)) return l;
            l = new();
            foreach (string dir in overlay ? _overlayDirs : ext == ".att" ? _attDirs : _imageDirs)
                foreach (string f in FileCase.GetFiles(dir, "*" + ext).OrderBy(f => Path.GetFileName(f).ToUpperInvariant(), StringComparer.Ordinal))
                {
                    string name = Path.GetFileNameWithoutExtension(f);
                    if (overlay && !name.StartsWith("over_", StringComparison.OrdinalIgnoreCase)) continue;
                    var m = PartName.Match(overlay ? name[5..] : name);
                    if (!m.Success) continue;
                    int d1 = m.Groups[2].Value[0] - '0';
                    l.Add((f, m.Groups[3].Value[0] - '0', char.ToLowerInvariant(m.Groups[4].Value[0]) - 'a', d1 >> 2, d1 & 3,
                           char.ToLowerInvariant(m.Groups[1].Value[0])));
                }
            return _lists[cacheKey] = l;
        }
    }

    /// <summary>
    /// <c>FindNearestMatch</c> @00540220 with <c>MutableVariables::Distance</c> @0053FCD0: the first
    /// file with the lowest distance. A file value above the wanted one costs its own value.
    /// <paramref name="sex"/> is 1 male, 2 female, as the creature's.
    /// </summary>
    public string? Resolve(string ext, int part, int genus, int sex, int age, int variant, bool overlay = false)
    {
        int wa = Math.Max(age, 0) % 10, wv = Math.Max(variant, 0) % 26, ws = Math.Clamp(sex - 1, 0, 1), wg = Math.Max(genus, 0) & 3;
        char letter = (char)('a' + part % 26);
        string? best = null;
        long bestD = long.MaxValue;
        foreach (var f in Files(ext, overlay))
        {
            if (f.part != letter) continue;
            long g = f.genus <= wg ? wg - f.genus : f.genus;
            long v = f.variant <= wv ? wv - f.variant : f.variant;
            long d = ((g * 256 + v) * 2 + (f.sex != ws ? 1 : 0)) * 10 + (wa < f.age ? f.age : wa - f.age);
            if (d < bestD) { best = f.path; bestD = d; }
        }
        return best;
    }

    /// <summary>A body-part or overlay sprite by its file name (with ".c16"), only if it is one of the listed part files;
    /// "eggs.c16" is the egg gallery. Agent galleries are <see cref="GameFiles.SpritePath"/>'s.</summary>
    public string? PartImage(string name) =>
        Files(".c16").FirstOrDefault(f => Path.GetFileName(f.path).Equals(name, StringComparison.OrdinalIgnoreCase)).path
        ?? Files(".c16", overlay: true).FirstOrDefault(f => Path.GetFileName(f.path).Equals(name, StringComparison.OrdinalIgnoreCase)).path
        ?? (name.Equals("eggs.c16", StringComparison.OrdinalIgnoreCase) ? EggImage() : null);

    /// <summary>The norn egg gallery (Norn Egg layer.cos: <c>new: simp 3 4 1 "eggs" 8 va60 0</c>): 17
    /// colour variants of 8 frames (0-2 growing, 3 nearly ready, 4-6 wobble, 7 cracked).</summary>
    public string? EggImage() =>
        _imageDirs.Select(d => FileCase.File(d, "eggs.c16")).FirstOrDefault(p => p != null);

    /// <summary>The tint half of SkeletalCreature::ReadAppearanceGenes @0042DFE0 (decompile s33a) on a genome at
    /// <paramref name="ownStage"/>: pigment genes (2 6) from that stage down to the first stage that has any, each colour
    /// the sum / count of its genes &amp; 0xFF (128 with none); bleed genes (2 7) likewise, from 128, v = (codon + v) / 2.
    /// TintManager::BuildTintTable @0048AAF0 keeps each as a byte (+0x20004..+0x20008). Returns r, g, b, rotation, swap.</summary>
    public static int[] TintGenes(byte[] genome, int sex, int variant, int ownStage)
    {
        int[] rgb = { 128, 128, 128 };
        int rot = 128, swap = 128;
        bool gotPigment = false, gotBleed = false;
        for (int stage = ownStage; stage >= 0 && !(gotPigment && gotBleed); stage--)
        {
            var g = new Genome(genome, sex, variant, stage);
            if (!gotPigment)
            {
                int[] sum = new int[3], n = new int[3];
                g.Reset();
                while (g.GetGeneType(2, 6, 9)) { int p = g.Codon(0, 2); sum[p] += g.Codon(); n[p]++; }
                if (n[0] + n[1] + n[2] > 0)
                {
                    gotPigment = true;
                    for (int i = 0; i < 3; i++) rgb[i] = n[i] > 0 ? (sum[i] / n[i]) & 0xFF : 128;
                }
            }
            if (!gotBleed)
            {
                int r = 128, s = 128;
                bool any = false;
                g.Reset();
                while (g.GetGeneType(2, 7, 9)) { r = (g.Codon() + r) / 2; s = (g.Codon() + s) / 2; any = true; }
                if (any) { gotBleed = true; rot = r; swap = s; }
            }
        }
        return new[] { rgb[0], rgb[1], rgb[2], rot & 0xFF, swap & 0xFF };
    }

    readonly Dictionary<string, SkeletonBody?> _skel = new();

    /// <summary>The att points of parts a..n and the head sprite's size, for <see cref="Skeleton"/>; null if a part has no file.</summary>
    public SkeletonBody? Skeleton(byte[] genome, int sex, int geneVariant, int stage)
    {
        var look = Appearance(genome, sex, geneVariant, stage);
        var att = new int[14][][];
        // The key holds the requested values too: ReadAtt's numbers past a short file depend on them.
        var key = new StringBuilder().Append(sex).Append('|').Append(stage).Append('|');
        var files = new string[14];
        for (int p = 0; p < 14; p++)
        {
            string? f = Resolve(".att", p, look[p].species, sex, stage, look[p].variant);
            if (f == null) return null;
            key.Append(f).Append(',').Append(look[p].species).Append(',').Append(look[p].variant).Append('|');
            files[p] = f;
        }
        string head = Resolve(".c16", 0, look[0].species, sex, stage, look[0].variant) ?? "";
        var imgs = new string?[Parts];
        var ears = new string?[3];
        var overs = new string?[Parts];
        for (int p = 0; p < Parts; p++)
        {
            imgs[p] = p == 0 ? head : Resolve(".c16", p, look[p].species, sex, stage, look[p].variant);
            // BodyPart::CreateClothes @00422770 → BodyPartOverlay::ReloadOverlay @004186D0: the same nearest match
            overs[p] = Resolve(".c16", p, look[p].species, sex, stage, look[p].variant, overlay: true);
            key.Append(overs[p]).Append('|');
            if (p >= 14) ears[p - 14] = Resolve(".att", p, look[p].species, sex, stage, look[p].variant);
            key.Append(imgs[p]).Append('|').Append(p >= 14 ? ears[p - 14] : "").Append('|');
        }
        string k = key.ToString();
        if (_skel.TryGetValue(k, out var hit)) return hit;
        for (int p = 0; p < 14; p++) att[p] = AttFile.Read(files[p], p, look[p].species, sex, stage, look[p].variant);
        if (head == "") return _skel[k] = null;
        var (_, fr) = SpriteFile.Read(File.ReadAllBytes(head));
        var sb = new SkeletonBody(att, fr[0].W, fr[0].H)
        {
            HeadCount = fr.Length, HeadStem = Path.GetFileNameWithoutExtension(head).ToLowerInvariant(),
        };
        for (int p = 0; p < Parts; p++)
        {
            sb.Look[p] = (look[p].variant, look[p].species);
            if (overs[p] is { } o && SpriteFile.Size(o) is var (ow, oh, on))
            {
                (sb.OverlayStem[p], sb.OverlayImages[p]) = (Path.GetFileNameWithoutExtension(o).ToLowerInvariant(), on);
                if (p == 0) (sb.OverlayHeadW, sb.OverlayHeadH) = (ow, oh);
            }
            if (imgs[p] is not { Length: > 0 } f || SpriteFile.Size(f) is not var (w, h, n)) continue;
            (sb.W[p], sb.H[p], sb.Images[p]) = (w, h, n);
            sb.Stem[p] = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
        }
        for (int e = 0; e < 3; e++)
            if (ears[e] != null) sb.EarAtt[e] = AttFile.Read(ears[e]!, 14 + e, look[14 + e].species, sex, stage, look[14 + e].variant);
        return _skel[k] = sb;
    }

    /// <summary>
    /// The tint, then the 16-bit pixel to 8-bit RGB. <c>TintManager::BuildTintTable</c> @0048AAF0
    /// (565 renderer), applied per pixel at gallery load by <c>Gallery::Recolour</c>: the channels
    /// are read as 8 bits from shifted words (R = i &gt;&gt; 8, G = i &gt;&gt; 3, B = i &lt;&lt; 3, low bits
    /// carry the neighbour's), shifted by r, g, b − 128, rotated, red/blue swapped, then packed
    /// back to 565; black becomes 1. All five at 128 is the identity.
    /// </summary>
    public static (byte r, byte g, byte b) TintPixel(ushort v, bool rgb565, int[] tint)
    {
        if (rgb565 && v != 0 && !(tint[0] == 128 && tint[1] == 128 && tint[2] == 128 && tint[3] == 128 && tint[4] == 128))
            v = Tint565(v, tint);
        int r, g, b;
        if (rgb565) { r = v >> 11; g = (v >> 5) & 63; b = v & 31; r = r << 3 | r >> 2; g = g << 2 | g >> 4; b = b << 3 | b >> 2; }
        else { r = (v >> 10) & 31; g = (v >> 5) & 31; b = v & 31; r = r << 3 | r >> 2; g = g << 3 | g >> 2; b = b << 3 | b >> 2; }
        return ((byte)r, (byte)g, (byte)b);
    }

    internal static ushort Tint565(int i, int[] tint)
    {
        int rot = tint[3], swap = tint[4];
        int t = Math.Abs(rot - 128), w = 127 - t, s = Math.Abs(swap - 128), u = 127 - s;
        int R = Math.Clamp((i >> 8 & 0xFF) + tint[0] - 128, 0, 255);
        int G = Math.Clamp((i >> 3 & 0xFF) + tint[1] - 128, 0, 255);
        int B = Math.Clamp((i << 3 & 0xFF) + tint[2] - 128, 0, 255);
        int r2, g2, b2;
        if (rot < 128) { r2 = (w * R + t * B) >> 7; g2 = (w * G + t * R) >> 7; b2 = (w * B + t * G) >> 7; }
        else { r2 = (w * R + t * G) >> 7; g2 = (w * G + t * B) >> 7; b2 = (w * B + t * R) >> 7; }
        int ro = Math.Clamp((s * b2 + u * r2) >> 7, 0, 255);
        int bo = Math.Clamp((u * b2 + s * r2) >> 7, 0, 255);
        int go = Math.Clamp(g2, 0, 255);
        int px = (((ro & 0xF8) << 5 | go & 0xFC) << 3) & 0xFFFF;
        return (ushort)(px == 0 && (bo >> 3 & 0x1F) == 0 ? 1 : px | (bo >> 3 & 0x1F));
    }
}
