using Anima.C2E.Caos;
using Rec = Anima.C2E.Game.SaveFile.Rec;
using Ref = Anima.C2E.Game.SaveFile.Ref;
using System.Text.Json.Nodes;
using System.Text.Json;
using static Anima.C2E.Game.BlankRecords;
using static Anima.C2E.Game.CreatureFileSave;
using static Anima.C2E.Game.CreatureSave;
using static Anima.C2E.Game.SaveRecords;
using static Anima.C2E.Game.WorldSave;

namespace Anima.C2E.Game;

/// <summary>
/// The records that come with an agent's parts (parts, images, remote cameras), and the vehicle and
/// pointer payloads. What the world doesn't simulate is the loaded record, packed into the agent's kept block
/// (<see cref="Pack"/>); the modelled fields are written over it.
/// </summary>
public static class PartsSave
{
    internal static Rec NewImage(string sprite) => Fields(("_class", "EntityImage"), ("camera_shy", 0),
        ("sprite", Fields(("x0", 2), ("name", sprite + ".s16"), ("dir", 0))), ("base_image", 0), ("init_x40", 0), ("link_ok", 1),
        ("clone_base", 0), ("clone_plane", 0), ("overlay_sprite", Fields(("x0", 0), ("name", ""), ("dir", 0))),
        ("overlay_index", -1), ("anim", IntList(new int[100])), ("anim_pos", -1), ("width", 0), ("height", 0),
        ("alpha_on", 0), ("alpha", 0));

    /// <summary>An EntityImage (or the loaded subclass) for a part drawn at (x, y) on <paramref name="plane"/>.</summary>
    internal static Rec Image(C2EWorld w, ImagePart p, Rec? kept, int plane, double x, double y)
    {
        var r = kept ?? NewImage(p.Sprite);
        var sprite = new Rec();
        foreach (var (k, v) in (Rec)r["sprite"]!) sprite[k] = v;
        var name = (string)sprite["name"]!;
        bool sameSprite = Path.GetFileNameWithoutExtension(name) == p.Sprite;
        if (!sameSprite) sprite["name"] = p.Sprite + Path.GetExtension(name);
        // the size is of the bitmap shown: keep it unless another bitmap is shown now
        bool sameFrame = kept != null && sameSprite && (int)r["current_image"]! == p.First + p.Image;
        if (!sameFrame && w.Hits.PartSize(p) is var (pw, ph) && pw > 0) (r["width"], r["height"]) = (pw, ph);
        var (frames, length, index, rate, counter) = p.AnimState;
        var anim = new List<object?>((List<object?>)r["anim"]!);
        for (int i = 0; i < length; i++) anim[i] = (int)frames[i];
        r["plane"] = plane;
        r["position"] = Pair((int)Math.Round(x), (int)Math.Round(y));
        r["sprite"] = sprite;
        r["absolute_base"] = p.First;
        r["current_image"] = p.First + p.Image;
        r["pose_base"] = p.First + p.Base;
        r["image_count"] = p.Count;
        r["anim"] = anim;
        r["anim_length"] = length;
        // an agent that never ran an animation keeps whatever its index word held; a load maps a rate of 0 to 1
        if (length > 0 || index != 0 || kept == null) r["anim_pos"] = index;
        if (!(rate == 1 && Or(r, "frame_rate", null) is 0)) r["frame_rate"] = rate;
        r["frame_counter"] = counter;
        r["linked"] = p.Hidden ? 0 : 1;
        if (p.Alpha is int alpha) (r["alpha_on"], r["alpha"]) = (p.AlphaOn ? 1 : 0, alpha);
        if (p.Tint != null) Clone(w, p, r, plane);
        return r;
    }

    /// <summary>TINT/TINO: the image as a ClonedEntityImage (Write @00578A30): the image's fields with the clone's own
    /// gallery (first image 0), the source file, the source's first image (Gallery::ClonedAbsoluteBase @00483990),
    /// the gallery flags (1 = 565) and every bitmap of the clone, recoloured.</summary>
    internal static void Clone(C2EWorld w, ImagePart p, Rec r, int plane)
    {
        // a clone loaded from a C2E save counts from 0 here; CloneBase is its source's first image
        int first = p.First + p.CloneBase;
        string path = w.GameFolder!.SpritePath(p.Sprite)
            ?? throw new InvalidDataException($"SaveBuild: no sprite file for the tinted image {p.Sprite}");
        var data = File.ReadAllBytes(path);
        var (rgb565, source) = SpriteFile.Read(data);
        bool compressed = (data[0] & 2) != 0;
        var offsets = new int[source.Length];       // each bitmap's data offset, saved with its copy (Bitmap +0x28)
        for (int k = 0, at = 6; k < source.Length; k++)
        {
            offsets[k] = BitConverter.ToInt32(data, at);
            at += 8 + (compressed ? 4 * Math.Max(source[k].H - 1, 0) : 0);
        }
        var tint = p.Tint!.Select(v => (int)v).ToArray();
        bool neutral = tint.All(v => v == 128);
        var frames = new List<object?>();
        for (int k = 0; k < p.Count; k++)
        {
            int i = first + k;
            var f = i >= 0 && i < source.Length ? source[i] : null;
            var pixels = new byte[f == null ? 0 : f.W * f.H * 2];
            for (int n = 0; f != null && n < f.Px.Length; n++)
            {
                int v = f.Solid[n] ? f.Px[n] : 0;
                if (v != 0 && !rgb565) v = (v & 0x7FE0) << 1 | v & 0x1F;
                if (v != 0 && !neutral) v = BodySprites.Tint565(v, tint);
                (pixels[2 * n], pixels[2 * n + 1]) = ((byte)v, (byte)(v >> 8));
            }
            frames.Add(Fields(("w", f?.W ?? 0), ("h", f?.H ?? 0), ("x28", f == null ? 0 : offsets[i]),
                ("pos", Pair(0, 0)), ("pixels", pixels)));
        }
        r["_class"] = "ClonedEntityImage";
        r["absolute_base"] = 0;
        r["current_image"] = p.Image;
        r["pose_base"] = p.Base;
        (r["base_image"], r["init_x40"], r["link_ok"]) = (0, 0, 0);
        (r["clone_base"], r["clone_plane"]) = (first, plane);
        r["clone_of"] = r["sprite"];
        (r["gallery_base"], r["flags"]) = (first, 1);
        r["frames"] = frames;
    }

    /// <summary>Bitmap::Recolour @00479FF0 on a loaded clone's 565 bitmaps.</summary>
    internal static void Recolour(Rec image, short[] tint)
    {
        var t = tint.Select(v => (int)v).ToArray();
        if (t.All(v => v == 128) || Or(image, "flags", null) is not int flags || (flags & 1) == 0) return;
        foreach (Rec frame in ((List<object?>)image["frames"]!).Cast<Rec>())
        {
            var px = (byte[])frame["pixels"]!;
            for (int n = 0; n + 1 < px.Length; n += 2)
            {
                int v = px[n] | px[n + 1] << 8;
                if (v == 0) continue;
                v = BodySprites.Tint565(v, t);
                (px[n], px[n + 1]) = ((byte)v, (byte)(v >> 8));
            }
        }
    }

    /// <summary>A simple agent's or the pointer's image (Agent +B44), from part 0 and the kept "image".</summary>
    internal static Ref AgentImage(C2EWorld w, Anima.C2E.World.Agent a, ImagePart p, JsonElement kept, SaveScripts shared)
    {
        var from = kept.TryGetProperty("image", out var k) ? (Rec)Unpack(k)! : null;
        var image = shared.Slot("image", a.Id);
        foreach (var (key, value) in Image(w, p, from, a.Plane, a.X, a.Y)) image.Target![key] = value;
        return image;
    }

    /// <summary>CompoundAgent's part list (CompoundPart and its subclasses), by part number.</summary>
    internal static List<object?> Parts(C2EWorld w, Anima.C2E.World.Agent a, Ref self, JsonElement kept, Func<long, Ref?> agent, SaveScripts shared)
    {
        var parts = a.Caos!.A.Parts;
        int n = parts.Count == 0 ? 0 : parts.Keys.Max() + 1;
        if (kept.TryGetProperty("nparts", out var np)) n = Math.Max(n, np.GetInt32());
        var list = Slots(n);
        foreach (var (i, p) in parts)
        {
            Rec? old = null;
            if (kept.TryGetProperty("parts", out var ks) && ks.TryGetProperty(i.ToString(), out var k)) old = (Rec)Unpack(k)!;
            var cls = p.Camera != null ? "CameraPart" : p.Text is { Entry: true } ? "UIText" : p.Text != null ? "UIFixedText"
                : p.ButtonMessage >= 0 || p.HoverAnim != null ? "UIButton" : "CompoundPart";
            if (old != null && (string)old["_class"]! != cls) old = null;      // another part took the number
            // DS's part 0 holds the plane the agent was made with
            var r = old ?? Fields(("_class", cls), ("rel_plane", i == 0 ? a.NormalPlane : p.Plane), ("cloned", 0));
            var entity = old != null ? ((Ref)old["entity"]!).Target! : null;
            int plane = i == 0 ? a.Plane : a.Plane + p.Plane;
            r["entity"] = new Ref(Image(w, p, entity, plane, a.X + p.RelX, a.Y + p.RelY), true);
            r["rel_pos"] = Pair((float)p.RelX, (float)p.RelY);
            if (i != 0) r["rel_plane"] = p.Plane;
            r["agent"] = self;
            r["pixel_perfect"] = p.PixelPerfect ? 1 : 0;
            if (cls == "UIButton")
            {
                r["message"] = p.ButtonMessage;
                r["pixel_hit"] = p.ButtonPixel ? 1 : 0;
                r["anim"] = IntList(p.ButtonAnim.Select(b => (int)b));
                r["hover_anim"] = IntList((p.HoverAnim ?? []).Select(b => (int)b));
            }
            if (p.Text is { } t)
            {
                // cloned_image (the drawn text) and the cursor image stay the loaded ones: stale after PTXT
                if (!r.ContainsKey("cloned_image")) r["cloned_image"] = null;
                // TINT also recolours that layer in place (UIPartWithClonedImage::Tint @004B9F00). Only the last TINT is
                // applied: DS composes successive ones there.
                if (p.Tint != null && r["cloned_image"] is Ref { Target: { } layer }) Recolour(layer, p.Tint);
                r["attributes"] = IntList(t.Format);
                r["text"] = t.Text;
                r["font"] = t.Font;
                r["lines"] = t.Lines.Select(l => (object?)new List<object?> { l.Start, l.End, l.Y }).ToList();
                r["pages"] = t.Pages.Select(g => (object?)Pair(g.First, g.End)).ToList();
                r["current_page"] = t.CurrentPage;
                r["raw_text"] = t.RawText;
                if (t.Entry)
                {
                    if (!r.ContainsKey("cursor")) r["cursor"] = null;
                    r["message"] = t.Message;
                    r["cursor_pos"] = t.Cursor;
                    r["focus"] = t.Focused ? 1 : 0;
                }
            }
            if (p.Camera is { } view && Or(r, "camera", null) is Ref { Target: { } holder })
            {
                var camera = shared.Slot("camera", a.Id, i);
                var c = camera.Target!;
                foreach (var (key, value) in (Rec)((Ref)holder["camera"]!).Target!) c[key] = value;
                CameraFields(c, view, agent);
                c["keep_up_with"] = null;
                c["surface_width"] = view.SurfaceW;
                c["surface_height"] = view.SurfaceH;
                c["sprite_rect"] = IntList(view.SpriteRect);
                c["plane"] = plane;
                c["scale_x"] = view.ScaleX;
                c["scale_y"] = view.ScaleY;
                holder["camera"] = camera;
            }
            list[i] = new Ref(r, true);
        }
        return list;
    }

    /// <summary>The Camera::Write fields a <see cref="MainCamera"/> models.</summary>
    internal static void CameraFields(Rec camera, MainCamera view, Func<long, Ref?> agent)
    {
        camera["pan_step"] = Pair(view.PanStepX, view.PanStepY);
        camera["pan_remaining"] = Pair(view.PanLeftX, view.PanLeftY);
        camera["pan_moved"] = Pair(view.PanMovedX, view.PanMovedY);
        camera["display_width"] = view.CapW;
        camera["display_height"] = view.CapH;
        camera["view_area"] = IntList(view.Rect);
        camera["view_position"] = Pair(view.X, view.Y);
        camera["track"] = view.Track == 0 ? null : agent(view.Track);
        camera["track_x_percent"] = view.TrackXPct;
        camera["track_y_percent"] = view.TrackYPct;
        camera["track_style"] = view.TrackStyle;
        camera["track_in_rect"] = view.TrackInRect ? 1 : 0;
        camera["track_check_view"] = Pair(view.TrackCheckX, view.TrackCheckY);
        camera["track_metaroom"] = view.TrackMetaroom;
        camera["track_transition"] = view.TrackTransition;
    }

    /// <summary>What Vehicle, CompoundAgent, SimpleAgent and PointerAgent add after Agent::Write.</summary>
    internal static void Payload(C2EWorld w, Anima.C2E.World.Agent a, Rec record, JsonElement kept, Func<long, Ref?> agent, SaveScripts shared)
    {
        var sa = a.Caos!;
        bool hand = a.Kind == Kind.Hand;
        if (a.Kind == Kind.Creature) { record["b44_obj"] = null; return; }     // DS creatures have no image of their own
        if (hand || sa.A.Simple)
        {
            record["b44_obj"] = sa.A.Parts.TryGetValue(0, out var p0) ? AgentImage(w, a, p0, kept, shared) : null;
            // the second int is 1 once the image has been cloned (TINT)
            record["simple"] = Pair(a.NormalPlane, sa.A.Parts.TryGetValue(0, out var s0) && s0.Tint != null ? 1
                : kept.TryGetProperty("simple1", out var s1) ? s1.GetInt32() : 0);
        }
        else
        {
            record["b44_obj"] = null;
            var self = agent(a.Id)!;
            record["parts"] = Parts(w, a, self, kept, agent, shared);
            record["cc8"] = a.NormalPlane;
        }
        if (sa.A.Vehicle is { } v)
            record["vehicle"] = Fields(("cabin", new List<object?> { v.Left, v.Top, v.Right, v.Bottom }), ("ce0", v.Plane),
                ("passengers", v.Passengers.Select(i => (object?)(w.Get(i) is { Garbage: false } ? agent(i) : null)).ToList()),
                ("ce4", v.Capacity), ("ce8", v.Cabv));
        if (hand && kept.TryGetProperty("pointer", out var k))
        {
            var p = (Rec)Unpack(k)!;
            // saved agent references: UNIDs in the kept block
            Ref? A(object? id) => id is int u && u != 0 && w.Get(u == w.PointerUnid ? C2EWorld.HandId : u) != null ? agent(u) : null;
            p["objs"] = ((List<object?>)p["objs"]!).Select(x => (object?)A(x)).ToList();
            p["h1"] = A(p["h1"]);
            p["h2"] = A(p["h2"]);
            p["hotspot"] = new List<object?> { w.Pointer.HotX, w.Pointer.HotY };
            p["u16_ce6"] = w.Pointer.Hover;
            p["ce4"] = w.Pointer.ScanInput ? 1 : 0;
            p["u8_cc9"] = (int)w.Pointer.MouseClicks;   // SaveFile.Byte takes an int
            p["name"] = w.Pointer.Name;
            record["pointer"] = p;
        }
    }
}
