// The picture: what is shown is collected on the world thread and composed on the window thread.
// Agents are drawn from their image parts' own galleries in plane order, creatures from their skeleton's parts in the
// engine's plot order (Skeleton.Drawn), tinted by their genes; agents without parts and creatures without a skeleton
// are boxes. Flipped: left-facing creature parts (GAME engine_mirror_creature_body_parts) and MIRA agents' parts.
// Clothing overlays are more images of their part, untinted.
// A camera part (PAT: CMRA) shows its remote camera's view: DrawableObjectHandler::Draw @0047DC00 draws the same
// objects there, without the camera-shy ones (ATTR 256) and the other cameras' views, and CameraSprite::Draw
// @0057D2C0 stretches that surface (the view area) onto the camera's size at the part's position.
//
// Camera::Flip @0057A470: the screen transitions META, BKGD and camera tracking ask for.
//
// The progress bar: App::StartProgressBar @005502C0 blits a dialog sprite over the last frame, placed by the
// catalogue's "progress_indicators" (name, sprite, then per mode: bar pose, x, y (-1: centred), dialog pose, bar offset
// x, y), and DisplayEngine::UpdateProgressBar @00476540 shows done/total of the bar sprite's width. Black is the
// surface's colour key. Not done: the background name (empty in DS).

using System.Diagnostics;

namespace Anima.Host;

/// <summary>The host's software picture: collects what a world shows (world thread), composes it with the screen
/// transitions and the progress bar (window thread), and photographs for SNAP.</summary>
sealed class Renderer(WorldThread worldThread)
{
    public BodySprites? BodyArt;        // body-part and overlay sprites by file name (Gallery); null: none

    /// <summary>A new world: creature tints are read again.</summary>
    public void Forget() => tints.Clear();

    /// <summary>For the shot line: galleries loaded, and how many of them had no file.</summary>
    public (int Count, int Missing) Galleries => (galleries.Count, galleries.Values.Count(g => g == null));

    // galleries by sprite name and tint (null: no such file); SNAP draws on the world thread too
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string, Tint), Picture[]?> galleries = new();
    // world thread only: by creature and the life stage its genes were last read at
    readonly Dictionary<(long, int), Tint> tints = new();

    /// <summary>World thread: everything to show, back to front (planes; ties keep the world's order), the hand last.</summary>
    public List<Item> Collect(C2EWorld w, int left, int top)
    {
        var items = new List<Item>();
        // what a creature holds is drawn between its parts, not at its own place in the list
        var held = w.Agents.Where(a => !a.Garbage && a.Kind != Kind.Creature && w.Get(a.Carrier) is { Kind: Kind.Creature } c &&
                                       w.Bodies.GetValueOrDefault(c.Id)?.Skel != null)
                           .ToLookup(a => a.Carrier);
        var inHand = held.SelectMany(g => g).Select(a => a.Id).ToHashSet();
        foreach (var a in w.Agents)
        {
            if (a.Garbage || a.Kind == Kind.Hand || inHand.Contains(a.Id)) continue;
            int from = items.Count;
            if (a.Kind == Kind.Creature) Body(items, w, a, held[a.Id], left, top);
            else Thing(items, w, a, left, top);
            Shy(items, from, a);
        }
        foreach (var a in w.Agents)
        {
            if (a.Garbage || a.Caos is not { } c) continue;
            int from = items.Count;
            Lines(items, w, a, c);
            Shy(items, from, a);
        }
        // port wires: above the agents, below the hand (added after this)
        items.AddRange(w.Wires.Lines.Select(l => new Item(l.Plane, null, 0, 0, 0, Line: l)));
        var sorted = items.OrderBy(i => i.Plane).ToList();
        if (w.Hand.Parts.Count > 0)
        {
            int from = sorted.Count;
            Parts(sorted, w, w.Hand, 0, w.Hand.X, w.Hand.Y);
            Shy(sorted, from, w.Hand);
        }
        var seen = sorted.Where(i => i.View == null && !i.Shy).ToList();
        foreach (var i in sorted)
            if (i.View is { } view) view.Items = seen;
        return sorted;
    }

    static void Shy(List<Item> items, int from, Agent a)
    {
        if ((a.Attr & 256) == 0) return;
        for (int i = from; i < items.Count; i++) items[i] = items[i] with { Shy = true };
    }

    /// <summary>An agent's LINEs: at engine_plane_for_lines until its image's plane changes, then at the image's
    /// (approx: DS keeps the rewritten plane if the image moves back).</summary>
    static void Lines(List<Item> items, C2EWorld w, Agent a, ScriptedAgent c)
    {
        void Add(List<DrawnLine>? lines, int plane)
        {
            foreach (var l in lines ?? [])
                if (!l.Unseen) items.Add(new Item(plane == l.ImagePlane ? l.Plane : plane, null, 0, 0, 0, Line: l));
        }
        Add(c.A.Lines, w.PlaneOf(a));
        foreach (var p in c.A.Parts.Values) Add(p.Lines, w.PlaneOf(a) + p.Plane);
    }

    static void Thing(List<Item> items, C2EWorld w, Agent a, int left, int top)
    {
        // a floating agent is placed against the main camera's view, unless carried or floating with another agent
        bool floating = a.Floating && a.Carrier == 0 && w.Cameras.Main != null &&
                        !(a.FloatWith != 0 && w.Get(a.FloatWith) is { Garbage: false });
        var (x, y) = floating ? (left + a.FloatX, top + a.FloatY) : (a.X, a.Y);
        if (a.Scripted && a.Parts.Count > 0) Parts(items, w, a, w.PlaneOf(a), x, y);
        else if ((a.Attr & 16) == 0) Box(items, w.PlaneOf(a), a, a.Kind == Kind.Egg ? 0xFFFFFFFF : 0xFF60C0FF);
    }

    /// <summary>A born creature: its skeleton's parts, all at its plane, with what it holds among them as
    /// SkeletalCreature::UpdatePlotOrder @0042A900 links it: facing right before part k, else after part l.</summary>
    void Body(List<Item> items, C2EWorld w, Agent a, IEnumerable<Agent> held, int left, int top)
    {
        var c = w.Creatures[a.Id];
        if (!c.Life.Born) return;
        int plane = w.PlaneOf(a);
        if (w.Bodies.GetValueOrDefault(a.Id) is not { Skel: { } k } b) { Box(items, plane, a, 0xFFFFE040); return; }
        int stage = b.TintStage >= 0 ? b.TintStage : c.Life.Stage;
        if (!tints.TryGetValue((a.Id, stage), out var tint))
        {
            var t = BodySprites.TintGenes(c.GenomeData, c.Life.Sex, c.Life.Variant, stage);
            tints[(a.Id, stage)] = tint = new Tint(t[0], t[1], t[2], t[3], t[4]);
        }
        var carried = new List<Item>();
        foreach (var h in held) Thing(carried, w, h, left, top);
        void Hold() => items.AddRange(carried.Select(i => i with { Plane = plane }));
        bool right = k.Dir == 2;
        int last = -1;   // a part may come as several images (its clothes)
        foreach (var (part, stem, frame, x, y, flip) in k.Drawn(b.PregnancyStage))
        {
            if (right && part == 10 && last != 10) Hold();
            if (!right && last == 11 && part != 11) Hold();
            items.Add(new Item(plane, stem + ".c16", frame, x, y, Tint: stem.StartsWith("over_") ? null : tint, Flip: flip));
            last = part;
        }
        if (!right && last == 11) Hold();
    }

    static void Box(List<Item> items, int plane, Agent a, uint colour) =>
        items.Add(new Item(plane, null, 0, (int)a.X, (int)a.Y, Math.Max(2, (int)a.W), Math.Max(2, (int)a.H), colour));

    /// <summary>The shown parts of an agent, each at its own plane above the agent's, with a text part's glyphs and
    /// cursor after it.</summary>
    static void Parts(List<Item> items, C2EWorld w, Agent a, int plane, double x, double y)
    {
        foreach (var p in a.Parts.Values.Where(p => !p.Hidden).OrderBy(p => p.Plane).ThenBy(p => p.Made))
        {
            int px = (int)Math.Round(x + p.RelX), py = (int)Math.Round(y + p.RelY), frame = p.First + p.Image;
            Tint? tint = p.Tint is [var tr, var tg, var tb, var rot, var swap] ? new Tint(tr, tg, tb, rot, swap) : null;
            // a clone loaded from a C2E save draws its own bitmaps; a re-tinted one reads the file from its clone base
            var saved = p.Cloned is { } cl && frame >= 0 && frame < cl.Length ? Own(cl[frame], p.CloneRgb565) : null;
            // ALPH (ImagePart.Alpha): a mirrored sprite draws opaque
            // MIRA on the pointer keeps only the agent's flag (its one image flips with it)
            bool mirrored = p.Mirrored || (a.Kind == Kind.Hand && a.Mirrored);
            int alpha = p.AlphaOn && !mirrored ? Math.Clamp(p.Alpha ?? 0, 0, 256) : 0;
            // a graph that has drawn itself shows its lines only, on a canvas of the image's size
            if (p.Graph is { Picture: { } traces } graph && w.Caos is { } hg && hg.Files.Sprite(p.Sprite) is var gf &&
                frame >= 0 && frame < gf.Length)
                saved = Graph(graph, traces, gf[frame].W, gf[frame].H);
            items.Add(new Item(plane + p.Plane, p.Sprite, p.Cloned != null ? frame : frame + p.CloneBase, px, py, Tint: tint,
                               Flip: mirrored, Own: saved, Alpha: alpha));
            if (p.Camera is { Remote: true } cam)
                items.Add(new Item(plane + p.Plane, null, 0, px, py, cam.SurfaceW, cam.SurfaceH, View: View(w, cam)));
            if (p.Text is not { } t || w.Caos is not { } h) continue;
            var own = h.Files.Sprite(p.Sprite);
            var (iw, ih) = frame >= 0 && frame < own.Length ? (own[frame].W, own[frame].H) : (0, 0);
            var glyphs = h.Files.Sprite(t.Font).Select(g => (g.W, g.H)).ToArray();
            foreach (var (lx, ly, s) in t.DrawLines(iw, ih, glyphs))     // glyph = byte - 32, advance by its width
            {
                int gx = px + lx;
                foreach (char ch in s)
                {
                    int k = (ch & 0xFF) - 32;
                    if (k < 0 || k >= glyphs.Length) continue;
                    items.Add(new Item(plane + p.Plane, t.Font, k, gx, py + ly, Alpha: alpha));   // DS: in the clone's pixels
                    gx += glyphs[k].W;
                }
            }
            // the cursor's frame steps 0-11 with the tick
            if (t.Entry && t.Focused && t.CursorAt(iw, ih, glyphs) is { } c)
                items.Add(new Item(plane + p.Plane, "cursor", (int)(w.Tick % 12), px + c.X, py + c.Y));
        }
    }

    static CameraView View(C2EWorld w, MainCamera cam) =>
        new(cam.Rect[0], cam.Rect[1], cam.W, cam.H,
            cam.BgName ?? w.Cameras.Background(w.Cameras.MetaroomOf(cam))?.Name, cam.BgX, cam.BgY);

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], Picture> clones = new();

    static Picture Own((int W, int H, byte[] Pixels) f, bool rgb565) => clones.GetValue(f.Pixels, d =>
    {
        var argb = new uint[f.W * f.H];
        for (int i = 0; i < argb.Length; i++)
        {
            ushort v = (ushort)(d[2 * i] | d[2 * i + 1] << 8);
            if (v == 0) continue;
            var (r, g, b) = BodySprites.TintPixel(v, rgb565, [128, 128, 128, 128, 128]);
            argb[i] = 0xFF000000u | (uint)r << 16 | (uint)g << 8 | b;
        }
        return new Picture(f.W, f.H, argb);
    });

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GraphPart.Trace[], Picture> graphs = new();

    static Picture Graph(GraphPart graph, GraphPart.Trace[] traces, int w, int h) => graphs.GetValue(traces, t =>
    {
        var argb = new uint[w * h];
        foreach (var line in graph.Segments(t, w, h))
        {
            var (r, g, b) = BodySprites.TintPixel(line.Colour, true, [128, 128, 128, 128, 128]);
            foreach (var (x, y, _) in line.Pixels()) argb[y * w + x] = 0xFF000000u | (uint)r << 16 | (uint)g << 8 | b;
        }
        return new Picture(w, h, argb);
    });

    Picture[]? Gallery(string name, Tint tint)
    {
        var key = (name.ToLowerInvariant(), tint);
        if (galleries.TryGetValue(key, out var g)) return g;
        if ((name.EndsWith(".c16", StringComparison.OrdinalIgnoreCase) ? BodyArt?.PartImage(name)
             : worldThread.World.GameFolder?.SpritePath(name)) is { } file)
        {
            var (rgb565, frames) = SpriteFile.Read(File.ReadAllBytes(file));
            var genes = new[] { tint.R, tint.G, tint.B, tint.Rotation, tint.Swap };
            g = frames.Select(f =>
            {
                var argb = new uint[f.W * f.H];
                for (int i = 0; i < argb.Length; i++)
                {
                    if (!f.Solid[i] || f.Px[i] == 0) continue;
                    var (r, gr, b) = BodySprites.TintPixel(f.Px[i], rgb565, genes);
                    argb[i] = 0xFF000000u | (uint)r << 16 | (uint)gr << 8 | b;
                }
                return new Picture(f.W, f.H, argb);
            }).ToArray();
        }
        return galleries[key] = g;
    }

    /// <summary>DisplayEngine::DrawAlphaSprite @0047D0C0's sum per channel (DS does it on 16-bit pixels).</summary>
    static uint Blend(uint src, uint dst, int alpha)
    {
        uint Mix(int shift)
        {
            int a = (int)(src >> shift & 0xFF), b = (int)(dst >> shift & 0xFF);
            return (uint)(a + ((b - a) * alpha >> 8)) << shift;
        }
        return 0xFF000000u | Mix(16) | Mix(8) | Mix(0);
    }

    /// <summary>World thread, SNAP: the world rect as a temporary remote camera shows it (no camera-shy agents or
    /// camera views; agents drawn as bare boxes are ours, left out).</summary>
    public uint[] Photograph(C2EWorld w, int left, int top, int width, int height)
    {
        var (viewLeft, viewTop) = w.Cameras.Main is { } v ? (v.Rect[0], v.Rect[1]) : (0, 0);      // places floating agents
        var items = Collect(w, viewLeft, viewTop)
            .Where(i => i.View == null && !i.Shy && (i.Sprite != null || i.Line != null)).ToList();
        var bg = w.Cameras.BackgroundAt(left + width / 2, top + height / 2);
        foreach (var sprite in items.Select(i => i.Sprite).OfType<string>().Distinct())   // an overwritten photo reloads
            if (w.GameFolder?.PhotoPath(Path.GetFileNameWithoutExtension(sprite)) != null)
                galleries.TryRemove((sprite.ToLowerInvariant(), Tint.Neutral), out _);
        var frame = new uint[width * height];
        Draw(left, top, width, height, Background(bg?.Name), bg?.X ?? 0, bg?.Y ?? 0, items, frame);
        return frame;
    }

    // metaroom backgrounds by name; window thread only: each camera view's surface by size
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, (int W, int H, byte[] Rgba)?> backgrounds = new();
    readonly Dictionary<(int, int), uint[]> surfaces = new();

    (int W, int H, byte[] Rgba)? Background(string? name)
    {
        if (name == null) return null;
        if (!backgrounds.TryGetValue(name, out var b)) backgrounds[name] = b = worldThread.World.GameFolder?.BackgroundPixels(name);
        return b;
    }

    public void Draw(Scene s, uint[] frame) => Draw(s.Left, s.Top, s.W, s.H, Background(s.Background), s.BgX, s.BgY, s.Items, frame);

    /// <summary>A remote camera's surface, stretched onto the camera (nearest pixel, as a DirectDraw stretch blit).</summary>
    void Camera(Item i, CameraView v, int x0, int y0, int width, int height, uint[] frame)
    {
        if (v.W <= 0 || v.H <= 0 || x0 >= width || y0 >= height || x0 + i.W <= 0 || y0 + i.H <= 0) return;
        if (!surfaces.TryGetValue((v.W, v.H), out var surface)) surfaces[(v.W, v.H)] = surface = new uint[v.W * v.H];
        Draw(v.Left, v.Top, v.W, v.H, Background(v.Background), v.BgX, v.BgY, v.Items, surface);
        for (int y = Math.Max(0, -y0); y < i.H && y0 + y < height; y++)
            for (int x = Math.Max(0, -x0); x < i.W && x0 + x < width; x++)
                frame[(y0 + y) * width + x0 + x] = surface[y * v.H / i.H * v.W + x * v.W / i.W];
    }

    void Draw(int left, int top, int width, int height, (int W, int H, byte[] Rgba)? bg, int bgX, int bgY,
              List<Item> items, uint[] frame)
    {
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                uint c = 0xFF101018;
                if (bg is var (bw, bh, rgba))
                {
                    int sx = left + x - bgX, sy = top + y - bgY;
                    if (sx >= 0 && sx < bw && sy >= 0 && sy < bh)
                    {
                        int o = (sy * bw + sx) * 4;
                        c = 0xFF000000u | (uint)rgba[o] << 16 | (uint)rgba[o + 1] << 8 | rgba[o + 2];
                    }
                }
                frame[y * width + x] = c;
            }
        foreach (var i in items)
        {
            int x0 = i.X - left, y0 = i.Y - top;
            if (i.View is { } view) Camera(i, view, x0, y0, width, height, frame);
            else if (i.Line is { } line)
            {
                var (r, g, b) = BodySprites.TintPixel(line.Colour, true, [128, 128, 128, 128, 128]);
                uint colour = 0xFF000000u | (uint)r << 16 | (uint)g << 8 | b;
                foreach (var (lx, ly, black) in line.Pixels())
                {
                    int x = lx - left, y = ly - top;
                    if (x >= 0 && x < width && y >= 0 && y < height) frame[y * width + x] = black ? 0xFF000000u : colour;
                }
            }
            else if (i.Sprite == null)
            {
                int x1 = x0 + i.W - 1, y1 = y0 + i.H - 1;
                void Dot(int x, int y) { if (x >= 0 && x < width && y >= 0 && y < height) frame[y * width + x] = i.Colour; }
                for (int x = Math.Max(0, x0); x <= Math.Min(width - 1, x1); x++) { Dot(x, y0); Dot(x, y1); }
                for (int y = Math.Max(0, y0); y <= Math.Min(height - 1, y1); y++) { Dot(x0, y); Dot(x1, y); }
            }
            else if ((i.Own ?? (Gallery(i.Sprite, i.Tint ?? Tint.Neutral) is { } g && i.Frame >= 0 && i.Frame < g.Length
                                ? g[i.Frame] : null)) is { } p)
            {
                for (int y = Math.Max(0, -y0); y < p.H && y0 + y < height; y++)
                    for (int x = Math.Max(0, -x0); x < p.W && x0 + x < width; x++)
                        if (p.Argb[y * p.W + (i.Flip ? p.W - 1 - x : x)] is var c && c != 0)
                        {
                            ref uint d = ref frame[(y0 + y) * width + x0 + x];
                            d = i.Alpha == 0 ? c : Blend(c, d, i.Alpha);
                        }
            }
        }
    }

    int flip;                       // window thread: the transition playing (0 none), the picture it left, its start
    uint[] flipFrom = Array.Empty<uint>();
    long flipStart;
    int flipWidth;                  // of the old picture

    // approx: DS blits as fast as DirectDraw takes them; ours plays each over a fixed time, while the world keeps running
    const double FlipSeconds = 0.5, BurstSeconds = 0.4;

    public void StartFlip(int kind, uint[] shownNow, int width) =>
        (flip, flipFrom, flipWidth, flipStart) = (kind, (uint[])shownNow.Clone(), width, Stopwatch.GetTimestamp());

    /// <summary>Over the new picture in <paramref name="frame"/>.</summary>
    public void PlayFlip(uint[] frame, int w, int h)
    {
        if (flip == 0) return;
        // a metaroom of another size: the screen keeps the old picture from its top left (the window isn't resized)
        if (flipWidth != w || flipFrom.Length != w * h) (flipFrom, flipWidth) = (Crop(flipFrom, flipWidth, w, h), w);
        double p = Stopwatch.GetElapsedTime(flipStart).TotalSeconds / (flip == 1 ? FlipSeconds : BurstSeconds);
        if (p >= 1) { flip = 0; return; }
        if (flip == 1) FlipHorizontally(frame, w, h, p);
        else Burst(frame, w, h, p);
    }

    static uint[] Crop(uint[] from, int fromWidth, int w, int h)
    {
        var to = new uint[w * h];
        if (fromWidth > 0)
            for (int y = 0; y < Math.Min(h, from.Length / fromWidth); y++)
                from.AsSpan(y * fromWidth, Math.Min(w, fromWidth)).CopyTo(to.AsSpan(y * w));
        return to;
    }

    /// <summary>DisplayEngine::FlipScreenHorizontally @004736E0: black columns close in from both sides over the old
    /// picture, then the new one opens from the centre outwards.</summary>
    void FlipHorizontally(uint[] frame, int w, int h, double p)
    {
        int half = w / 2;
        for (int y = 0; y < h; y++)
        {
            var row = frame.AsSpan(y * w, w);
            if (p < 0.5)
            {
                int k = (int)(p * 2 * half);
                flipFrom.AsSpan(y * w, w).CopyTo(row);
                row[..k].Fill(0xFF000000u);
                row[(w - k)..].Fill(0xFF000000u);
            }
            else
            {
                int k = (int)((p - 0.5) * 2 * half);
                row[..(half - k)].Fill(0xFF000000u);
                row[(half + k)..].Fill(0xFF000000u);
            }
        }
    }

    int burstPicture = -1;
    long burstOf;

    /// <summary>DisplayEngine::Burst @00473A20: one of bitmaps 1-8 of Images/trans.s16 (not in the Steam DS or Exodus
    /// installs; without it DS draws nothing), centred on the old picture, stretched over itself 20 px a side at a time
    /// until it spans the screen, then its middle (80 px in) over the whole screen.</summary>
    void Burst(uint[] frame, int w, int h, double p)
    {
        if (Gallery("trans", Tint.Neutral) is not { Length: > 1 } g) { flip = 0; return; }
        if (burstOf != flipStart) (burstOf, burstPicture) = (flipStart, Random.Shared.Next(1, 9));
        var b = g[Math.Min(burstPicture, g.Length - 1)];

        flipFrom.CopyTo(frame, 0);
        int left = (w - b.W) / 2, top = (h - b.H) / 2, right = left + b.W, bottom = top + b.H;
        int steps = Math.Max(0, (w - b.W + 39) / 40);
        int upTo = (int)(p * (steps + 2));
        Stretch(b, 0, 0, b.W, b.H, left, top, right, bottom, frame, w, h);
        for (int i = 0; i < Math.Min(upTo, steps); i++)
        {
            Stretch(b, 0, 0, b.W, b.H, left, top, right, bottom, frame, w, h);
            if (bottom - top < h) { top -= 20; bottom += 20; }
            left -= 20; right += 20;
        }
        if (upTo > steps) Stretch(b, 80, 80, b.W - 80, b.H - 80, 0, 0, w, h, frame, w, h);
    }

    /// <summary>A colour-keyed stretch blit (nearest pixel), clipped to the frame.</summary>
    static void Stretch(Picture s, int sl, int st, int sr, int sb, int left, int top, int right, int bottom, uint[] frame, int w, int h)
    {
        if (sr <= sl || sb <= st) return;
        for (int y = Math.Max(0, top); y < Math.Min(h, bottom); y++)
        {
            int sy = st + (int)((long)(y - top) * (sb - st) / (bottom - top));
            for (int x = Math.Max(0, left); x < Math.Min(w, right); x++)
            {
                uint c = s.Argb[sy * s.W + sl + (int)((long)(x - left) * (sr - sl) / (right - left))];
                if (c != 0) frame[y * w + x] = c;
            }
        }
    }

    // world thread -> window thread; Total 0: no bar
    sealed record Loading(bool Saving, int Done, int Total);
    volatile Loading loading = new(false, 0, 0);
    List<string>? indicators;       // set on the world thread before `loading`

    public void ShowProgress(bool saving, int done, int total)
    {
        indicators ??= worldThread.World.Caos?.World.Catalogue?.GetValueOrDefault("progress_indicators");
        loading = new(saving, done, total);
    }

    public void DrawProgress(uint[] frame, int width, int height)
    {
        var now = loading;
        if (now.Total == 0 || indicators is not { Count: >= 14 } v) return;
        int at = now.Saving ? 8 : 2;
        int Value(int i) => int.Parse(v[at + i], System.Globalization.CultureInfo.InvariantCulture);
        if (Gallery(Path.GetFileNameWithoutExtension(v[1]), Tint.Neutral) is not { } g) return;
        var dialog = g[Value(3)];
        var bar = g[Value(0)];
        int x = Value(1) == -1 ? (width - dialog.W) / 2 : Value(1);
        int y = Value(2) == -1 ? (height - dialog.H) / 2 : Value(2);
        Blit(dialog, x, y, dialog.W, frame, width, height);
        Blit(bar, x + Value(4), y + Value(5), (int)((long)now.Done * bar.W / now.Total), frame, width, height);
    }

    static void Blit(Picture p, int x0, int y0, int w, uint[] frame, int width, int height)
    {
        for (int y = Math.Max(0, -y0); y < p.H && y0 + y < height; y++)
            for (int x = Math.Max(0, -x0); x < w && x0 + x < width; x++)
                if (p.Argb[y * p.W + x] is var c && c != 0) frame[(y0 + y) * width + x0 + x] = c;
    }
}
