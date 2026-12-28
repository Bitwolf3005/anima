namespace Anima.Terrarium;

/// <summary>
/// <c>terrarium mapsave</c>: a map made by the map commands (MAPK ...) survives the terrarium's own save.
/// Saves, reloads and saves again: the bytes must match, and the reloaded builder must still take map changes.
/// </summary>
sealed class MapSaveCheck() : Command("mapsave", "a MAPK-built map through the terrarium save")
{
    public override int Run(string[] args)
    {
        if (Options().Parse(args) is int code) return code;
        var w = new C2EWorld(0);
        w.MapEditor.Reset();
        var mb = w.MapEditor.Builder!;
        mb.SetMapDimensions(3000, 2000);
        int meta = mb.AddMetaRoom(0, 0, 3000, 2000, "bg");
        int a = mb.AddRoom(meta, 100, 500, 100, 100, 400, 400);
        int b = mb.AddRoom(meta, 500, 900, 100, 100, 400, 450);      // shares a wall with a
        int c = mb.AddRoom(meta, 1500, 1900, 100, 100, 400, 400);    // apart, linked to a
        int d = mb.AddRoom(meta, 100, 500, 400, 400, 700, 700);      // under a
        mb.SetLink(a, c, 50);
        mb.Rooms[b].Type = 3;
        w.MapEditor.Sync();
        w.CaRates[3 * 20 + 1] = (0.5f, 0.25f, 0.16f, 0.4f);
        w.MetaTrack[meta] = "meta.mng"; w.RoomTrack[d] = "room.mng";
        w.MapEditor.BackgroundSet(meta)!.Add("bg2"); w.MetaroomBackground[meta] = "bg2";
        w.Rooms[1].Ca[0] = 0.5f; w.CaPhase0 = 7;

        try
        {
            var first = WorldFile.Save(w);
            var v = WorldFile.Load(first);
            var again = WorldFile.Save(v);
            var bad = new List<string>();
            if (!first.AsSpan().SequenceEqual(again)) bad.Add("save bytes differ after reload");
            if (SaveDiff.Diff(WorldSave.Map(w), WorldSave.Map(v)).Count > 0) bad.Add("DS map records differ after reload");
            if (v.CaRates[3 * 20 + 1] != w.CaRates[3 * 20 + 1]) bad.Add("CA rate lost");
            if (v.CaPhase0 != 7) bad.Add("CA phase lost");
            if (v.MetaroomBackground.GetValueOrDefault(meta) != "bg2" || v.MapEditor.BackgroundSet(meta)!.Count != 2) bad.Add("backgrounds lost");
            if (v.Metarooms.Count != 1 || v.Map.Width != 3000 || v.Map.Height != 2000) bad.Add("metaroom or map size lost");
            if (v.MapEditor.Builder is not { } vb) bad.Add("no builder after reload");
            else
            {
                // the same further edits on both must give the same rooms, doors and saves
                foreach (var (world, m) in new[] { (w, mb), (v, vb) })
                {
                    m.AddRoom(meta, 900, 1300, 100, 100, 450, 450);
                    m.RemoveRoom(d);
                    world.MapEditor.Sync();
                }
                if (!WorldFile.Save(w).AsSpan().SequenceEqual(WorldFile.Save(v))) bad.Add("further edits diverge");
                // DELR leaves a link to the removed room; the DS map keeps it, on the surviving room too
                var wb = w.MapEditor.Builder!;
                wb.RemoveRoom(c);
                w.MapEditor.Sync();
                var map = WorldSave.Map(w);
                var left = (List<object?>)map["list_41d8"]!;
                var kept = (List<object?>)((SaveFile.Ref)((List<object?>)map["rooms"]!)[a]!).Target!["links"]!;
                if (left.Count != 1 || kept.Count != 1) bad.Add($"link to a removed room: {left.Count} in the map, {kept.Count} on the room");
            }
            foreach (var s in bad) Console.WriteLine("FAIL " + s);
            Console.WriteLine(bad.Count == 0 ? $"PASS mapsave: {w.Rooms.Count} rooms, {w.CaDoors.Count} CA doors, {first.Length} bytes" : "FAIL mapsave");
            return bad.Count == 0 ? 0 : 1;
        }
        catch (Exception e) { Console.WriteLine($"FAIL mapsave: {e.GetType().Name}: {e.Message}"); return 1; }
    }
}
