using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterHistory()
    {
        // COUN @0044B250: IsThereCreatureHistory first, so it makes no record
        vm.Int("HIST COUN", m => { string mon = m.FetchString(); return w.HistoryStore.IsThereCreatureHistory(mon) ? w.Histories[mon].Count : 0; });
        vm.Int("HIST TYPE", m => (int)Event(m).Ev.Type);        // +0
        vm.Int("HIST WTIK", m => (int)Event(m).Info.Wtik);      // +4
        vm.Int("HIST TAGE", m => Event(m).Info.Tage);           // +8
        vm.Int("HIST RTIM", m => Event(m).Info.Rtim);           // +C
        vm.Int("HIST CAGE", m => Event(m).Info.Cage);           // +10
        vm.String("HIST MON1", m => Event(m).Ev.Mon1);          // +14
        vm.String("HIST MON2", m => Event(m).Ev.Mon2);          // +24
        vm.String("HIST UTXT", m => Event(m).Info.Utxt);        // +34
        vm.String("HIST FOTO", m => Event(m).Info.Foto);        // +44
        vm.String("HIST WNAM", m => Event(m).Info.Wnam);        // +54
        vm.String("HIST WUID", m => Event(m).Info.Wuid);        // +64
        vm.String("HIST NETU", m => Event(m).Info.Netu);        // +74
        vm.Int("HIST GEND", m => Hist(m).Gender);               // +20
        vm.Int("HIST VARI", m => Hist(m).Variant);              // +28
        vm.Int("HIST WVET", m => Hist(m).WarpVeteran ? 1 : 0);  // +45
        vm.String("HIST NAME", m => Hist(m).Name);              // +10
        vm.Int("HIST GNUS", m => { string mon = m.FetchString(); w.HistoryStore.GetCreatureHistory(mon); return w.HistoryStore.Genetics(mon).Genus + 1; });
        vm.Int("HIST MUTE", m => { string mon = m.FetchString(); w.HistoryStore.GetCreatureHistory(mon); return w.HistoryStore.Genetics(mon).Mutations; });
        vm.Int("HIST CROS", m => { string mon = m.FetchString(); w.HistoryStore.GetCreatureHistory(mon); return w.HistoryStore.Genetics(mon).Crossovers; });
        // FIND @0044B5F0 → FindLifeEvent @004486D0: forward from index+1 (index below -1 counts as -1); FINR @0044B630 →
        // FindLifeEventReverse @00448740: back from index-1, from the end when index is -1 or (unsigned) past the count
        vm.Int("HIST FIND", m =>
        {
            string mon = m.FetchString(); w.HistoryStore.GetCreatureHistory(mon); int type = m.FetchInt(), from = m.FetchInt();
            var ev = w.Histories.GetValueOrDefault(mon) ?? new();
            for (int k = Math.Max(from, -1) + 1; k < ev.Count; k++) if ((int)ev[k].Type == type) return k;
            return -1;
        });
        vm.Int("HIST FINR", m =>
        {
            string mon = m.FetchString(); w.HistoryStore.GetCreatureHistory(mon); int type = m.FetchInt(), from = m.FetchInt();
            var ev = w.Histories.GetValueOrDefault(mon) ?? new();
            if (from == -1 || (uint)from > (uint)ev.Count) from = ev.Count;
            for (int k = from - 1; k >= 0; k--) if ((int)ev[k].Type == type) return k;
            return -1;
        });
        // the calendar at a given world tick (World::GetX(false, tick))
        vm.Int("HIST SEAN", m => w.Calendar.Season((uint)m.FetchInt()));
        vm.Int("HIST TIME", m => w.Calendar.TimeOfDay((uint)m.FetchInt()));
        vm.Int("HIST YEAR", m => w.Calendar.YearsElapsed((uint)m.FetchInt()));
        vm.Int("HIST DATE", m => w.Calendar.DayInSeason((uint)m.FetchInt()));
        // NEXT @0044BFF0 / PREV @0044C0D0 → HistoryStore::Next @0044D730 / Previous @0044D890: the neighbour in map order;
        // "" past either end; the first (NEXT) or last (PREV) moniker when the given one has no record (or is "")
        vm.String("HIST NEXT", m =>
        {
            string mon = m.FetchString(); var keys = w.HistoryStore.Monikers();
            if (keys.Count == 0) return "";
            if (!w.HistoryStore.IsThereCreatureHistory(mon)) return keys[0];
            int i = keys.IndexOf(mon);
            return i + 1 < keys.Count ? keys[i + 1] : "";
        });
        vm.String("HIST PREV", m =>
        {
            string mon = m.FetchString(); var keys = w.HistoryStore.Monikers();
            if (keys.Count == 0) return "";
            if (!w.HistoryStore.IsThereCreatureHistory(mon)) return keys[^1];
            int i = keys.IndexOf(mon);
            return i > 0 ? keys[i - 1] : "";
        });
        // OOWW @0044C310: HistoryStore::GetOutOfWorldState @0044E0C0
        vm.Int("OOWW", m => w.HistoryStore.GetOutOfWorldState(m.FetchString()));
        // HIST UTXT moniker index text @0044AA10
        vm.Command("HIST UTXT", m => { var e = Event(m); e.Info.Utxt = m.FetchString(); });
        // HIST NAME moniker name @0044AB60: a changed name also becomes the creature's own word for itself (personal
        // word 0: ClearWordStrength, then SetWord(5, 0, name, false)) if a creature agent has that moniker
        vm.Command("HIST NAME", m =>
        {
            string mon = m.FetchString(); var h = w.HistoryStore.GetCreatureHistory(mon); string name = m.FetchString();
            if (h.Name == name) return;
            h.Name = name;
            if (w.FindCreatureForMoniker(mon) is { } c)
            {
                c.Linguistic.ClearWordStrength(Anima.C2E.Life.Faculties.LinguisticFaculty.Personal, 0);
                c.Linguistic.SetWord(Anima.C2E.Life.Faculties.LinguisticFaculty.Personal, 0, name, c.Life.Stage, false, w.Engine.Speech);
            }
        });
        // LOFT name @00462360: name + ".s16" through FilePath (a world-directory copy first); the gallery in use
        // (SharedGallery::QueryGalleryInUse; approx: an agent part shows that sprite, loaded as s16) is 1, else the file is
        // marked for the attic (a world-directory file only) and 0. SNAX name @00462570: ".c16" exists, else ".s16"
        // exists, 1/0.
        vm.Int("LOFT", m =>
        {
            string name = m.FetchString();
            // live DS: blnk and bacteria (c16, shown by agents) 1; banshee_egg_stone (c16, unused), an s16 font, no file: 0
            if (h.Files.SpritePath(name) != null && PhotoInUse(name)) return 1;
            h.Files.MarkForAttic("Images", name + ".s16");
            return 0;
        });
        vm.Int("SNAX", m => h.Files.SpritePath(m.FetchString()) != null ? 1 : 0);
        // BOOT a b reset @0046A980 = World::LoadSpecifiedBootstraps @00524460: reset != 0 kills every agent but the hand and
        // empties the map (Map::Reset), then CosInstaller(a, b) @0055AB60 runs the files of Bootstrap/"Subboot a"/<bit>
        // for each bit set in b, lowest first (no such folder ships in DS or C3, so only the folder walk is ported)
        vm.Command("BOOT", m =>
        {
            int a = m.FetchInt(), b = m.FetchInt(); bool reset = m.FetchInt() != 0;
            if (reset)
            {
                foreach (var ag in w.Agents.Where(x => !x.Garbage && x.Kind != Kind.Hand).ToList()) w.Kill(ag);
                w.MapEditor.Reset();
            }
            if (m.World.BootstrapDir is not { } boot) return;
            for (int bit = 1; bit > 0 && bit <= b; bit <<= 1)
            {
                if ((b & bit) == 0 || Path.Combine(boot, $"Subboot {a}", bit.ToString()) is not { } d || !Directory.Exists(d)) continue;
                foreach (string f in CosFile.FolderFiles(d)) CosInstaller.Inject(m.World, f);
            }
        });
        // HIST FOTO moniker index photo @0044B040: an old photo still shown by an agent is run error 0x31
        vm.Command("HIST FOTO", m =>
        {
            var e = Event(m); string foto = m.FetchString();
            if (e.Info.Foto.Length != 0 && PhotoInUse(e.Info.Foto))
                throw new CaosRunError(0x31, "Attempt to clear a photograph in the creature history which is currently in use by an agent.");
            h.Files.MarkForAttic("Images", e.Info.Foto + ".s16");
            e.Info.Foto = foto;
        });
        // HIST WIPE moniker @0044AF70: only in OOWW states 0, 6, 4, 7; WipeHistoryHelper @0044ACD0 (fails if a photo is in
        // use; else clears the photos and HistoryStore::WipeCreatureHistory @0044DA00 erases the record). DS quirk
        // (disasm 0044AFE9): both outcomes then throw, 0x62 after a wipe, 0x31 if a photo was in use; a moniker in
        // any other state is left alone with no error.
        vm.Command("HIST WIPE", m =>
        {
            string mon = m.FetchString();
            int st = w.HistoryStore.GetOutOfWorldState(mon);
            if (st is not (0 or 6 or 4 or 7)) return;
            var h = w.HistoryStore.GetCreatureHistory(mon);
            if (h.Events.Any(e => e.Foto.Length != 0 && PhotoInUse(e.Foto)))
                throw new CaosRunError(0x31, "Attempt to clear a photograph in the creature history which is currently in use by an agent.");
            foreach (var e in h.Events) e.Foto = "";
            if (mon.Length != 0) { w.Histories.Remove(mon); w.HistoryStore.Infos.Remove(mon); w.HistoryGeneticData.Remove(mon); }
            throw new CaosRunError(0x62, "You can only clear history for totally dead or exported creatures, and unused genomes.");
        });
        // SEAN @004667B0: World::GetSeason
        vm.Int("SEAN", _ => w.Calendar.Season((uint)w.Tick));
        // time reads: YEAR @00466790 / DATE @004667D0 = World::GetYearsElapsed / GetDayInSeason(true) (own tick);
        // ETIK @00466810 App+0x10c; RACE @0046A5D0 App+0x14c (last UpdateApp gap, ms); RTIM @0046A3E0 time(0);
        // DAYT @0046A590 / MONT @0046A5B0 GetLocalTime wDay / wMonth; MSEC @0046A710 timeGetTime
        vm.Int("YEAR", _ => w.Calendar.YearsElapsed(w.Tick));
        vm.Int("DATE", _ => w.Calendar.DayInSeason(w.Tick));
        vm.Int("ETIK", _ => w.EngineTicks);
        vm.Int("RACE", _ => w.LastTickGap);
        vm.Int("RTIM", _ => (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        vm.Int("DAYT", _ => DateTime.Now.Day);
        vm.Int("MONT", _ => DateTime.Now.Month);
        vm.Int("MSEC", _ => Environment.TickCount);
        // ASLP @0045C6C0: life state 2 or 3 (asleep, dreaming); DEAD @0045BF70: state 5
        vm.Int("ASLP", m => CT(m).Life.State is Anima.C2E.Life.LifeState.Asleep or Anima.C2E.Life.LifeState.Dreaming ? 1 : 0);
    }

    // The HIST r-values and commands (HistoryHandlers @0044A8E0-0044C510). CreatureHistoryHelper
    // @0044B430: GetCreatureHistory (makes the record; "" is the dummy); LifeEventHelper @0044B370: that, then the
    // event at the index (CreatureHistory::GetLifeEvent @00448680), run error 0x60 if there is none.
    HistoryStore.HistoryInfo Hist(CaosMachine m) => w.HistoryStore.GetCreatureHistory(m.FetchString());
    (HistoryStore.LifeEventInfo Info, (Anima.C2E.Life.Faculties.LifeEventType Type, string Mon1, string Mon2) Ev) Event(CaosMachine m)
    {
        string mon = m.FetchString(); int i = m.FetchInt();
        var h = w.HistoryStore.GetCreatureHistory(mon);
        if (mon.Length == 0 || i < 0 || i >= h.Events.Count) throw new CaosRunError(0x60, "Life event doesn't exist for this moniker");
        return (h.Events[i], w.Histories[mon][i]);
    }
    // SharedGallery::QueryGalleryInUse on the photo's world-directory image file: approx, any agent part showing a
    // sprite of that name
    bool PhotoInUse(string photo) => w.Agents.Any(a => !a.Garbage && h.Of(a) is ScriptedAgent sa
        && sa.A.Parts.Values.Any(p => string.Equals(p.Sprite, photo, StringComparison.OrdinalIgnoreCase)));
}
