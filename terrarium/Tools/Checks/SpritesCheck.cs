namespace Anima.Terrarium;

/// <summary>
/// <c>terrarium sprites</c>: every genome x sex x stage: each part a..n resolves to a .att and a .c16, and every
/// frame decodes; then a hash of the RGBA of each file given after --file (compare with sprites.py).
/// </summary>
sealed class SpritesCheck() : GameCommand("sprites", "every part of every shipped breed resolves and decodes")
{
    public override int Run(string[] args)
    {
        var hashed = new List<string>();
        var o = Options()
            .Rest("--file", "FILE...", "then print a hash of each file's RGBA", hashed);
        if (o.Parse(args) is int code) return code;

        var bs = new BodySprites(InstallDir);
        if (!bs.Available) { Console.WriteLine("FAIL: no Body Data / Images"); return 1; }
        int combos = 0, bad = 0;
        var files = new HashSet<string>();
        foreach (var g in GameFiles.EggGenomes(InstallDirs.For(InstallDir)[InstallDirs.Genetics]))
        {
            byte[] gd = File.ReadAllBytes(Path.Combine(InstallDirs.For(InstallDir)[InstallDirs.Genetics], g.file));
            for (int sx = 1; sx <= 2; sx++)
                for (int st = 0; st <= 6; st++)
                {
                    combos++;
                    var look = BodySprites.Appearance(gd, sx, 0, st);
                    for (int p = 0; p < 14; p++)
                    {
                        string? att = bs.Resolve(".att", p, look[p].species, sx, st, look[p].variant);
                        string? img = bs.Resolve(".c16", p, look[p].species, sx, st, look[p].variant);
                        if (att == null || img == null) { bad++; Console.WriteLine($"  {g.file} sex {sx} stage {st} part {(char)('a' + p)}: no file"); continue; }
                        files.Add(img);
                    }
                }
        }
        int frames = 0;
        foreach (var f in files)
        {
            var (_, fr) = SpriteFile.Read(File.ReadAllBytes(f));
            frames += fr.Length;
            if (fr.Length % 16 != 0) { bad++; Console.WriteLine($"  {Path.GetFileName(f)}: {fr.Length} frames"); }
        }
        Console.WriteLine($"{combos} genome/sex/stage, {files.Count} sprite files, {frames} frames: {(bad == 0 ? "PASS" : $"FAIL ({bad})")}");
        foreach (var file in hashed)
        {
            var (rgb565, fr) = SpriteFile.Read(File.ReadAllBytes(file));
            using var sha = System.Security.Cryptography.SHA256.Create();
            var all = new List<byte>();
            foreach (var f in fr)
                for (int i = 0; i < f.Px.Length; i++)
                {
                    if (!f.Solid[i] || f.Px[i] == 0) { all.AddRange(new byte[4]); continue; }
                    var (r, gg, b) = BodySprites.TintPixel(f.Px[i], rgb565, new[] { 128, 128, 128, 128, 128 });
                    all.AddRange(new[] { r, gg, b, (byte)255 });
                }
            Console.WriteLine($"{Path.GetFileName(file)} {Convert.ToHexString(sha.ComputeHash(all.ToArray()))[..16]}");
        }
        return bad == 0 ? 0 : 1;
    }
}
