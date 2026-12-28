using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterPray()
    {
        vm.Int("NET: LINE", _ => 0);                              // offline: the terrarium has no network
        vm.Command("NET: LINE", m => m.FetchInt());               // so connecting and hanging up do nothing
        // NET: HEAR channel @1000C9C0 (engine-netbabel.dll): TARG (invalid → error 7) joins the DLL's static
        // myHearingMap[channel]; only ReceiveDirectMessages reads it, and offline nothing arrives. Not saved (DLL static).
        vm.Command("NET: HEAR", m =>
        {
            string ch = m.FetchString();
            var a = T(m);
            if (!w.Net.Hearing.TryGetValue(ch, out var set)) w.Net.Hearing[ch] = set = [];
            set.Add(a.Id);
        });
        // PRAY: the chunk index only. Offline, DS scripts reach PRAY COUN "REQU"/"CHAT" (1 1 213, 1 1 209),
        // 0 unless such chunks sit in My Agents / My Creatures; the rest (FORE, KILL...) runs only after a nonzero count.
        vm.Int("PRAY COUN", m => h.Files.Pray.GetChunks(m.FetchString()).Count);   // @00567A00
        vm.Command("PRAY REFR", _ => h.Files.Pray.Rescan());                      // @005677A0 → RescanFolders
        // PRAY NEXT type name @005694A0: the chunk after `name` in the type's list (name order); the first when `name` is last
        // or not in the list; "" for an empty list.
        vm.String("PRAY NEXT", m =>
        {
            var list = h.Files.Pray.GetChunks(m.FetchString());
            string name = m.FetchString();
            if (list.Count == 0) return "";
            int i = list.IndexOf(name);
            return i < 0 || i + 1 >= list.Count ? list[0] : list[i + 1];
        });
        // PRAY PREV/BACK/FORE type name (@00569250/@0056DA80/@0056DD10) walk the type's name-ordered list like NEXT.
        // PREV wraps (the first, or an unknown name, gives the last); BACK doesn't (the first gives ""; unknown gives the last);
        // FORE doesn't wrap (the last gives ""; unknown gives the first). An empty list gives "".
        vm.String("PRAY PREV", m =>
        {
            var list = h.Files.Pray.GetChunks(m.FetchString());
            int i = list.IndexOf(m.FetchString());
            if (list.Count == 0) return "";
            return i <= 0 ? list[^1] : list[i - 1];
        });
        vm.String("PRAY BACK", m =>
        {
            var list = h.Files.Pray.GetChunks(m.FetchString());
            int i = list.IndexOf(m.FetchString());
            if (list.Count == 0) return "";
            return i < 0 ? list[^1] : i == 0 ? "" : list[i - 1];
        });
        vm.String("PRAY FORE", m =>
        {
            var list = h.Files.Pray.GetChunks(m.FetchString());
            int i = list.IndexOf(m.FetchString());
            if (list.Count == 0) return "";
            return i < 0 ? list[0] : i + 1 >= list.Count ? "" : list[i + 1];
        });
        // PRAY KILL name @0056D8D0: 0 for an unknown chunk; else deletes the chunk's file, rescans, 1.
        vm.Int("PRAY KILL", m => h.Files.Pray.Kill(m.FetchString()) ? 1 : 0);
        // PRAY GARB flag @00567900 → PrayManager::GarbageCollect @0056E5C0: frees loaded chunk data (all, or the unreferenced):
        // PrayManager.GarbageCollect empties our loaded-chunk cache (which PRAY TEST reports as 1).
        vm.Command("PRAY GARB", m => h.Files.Pray.GarbageCollect(m.FetchInt() != 0));
        // REAF: Agents.cs (GameFiles.ReloadCatalogue). PACE @00469220
        // (App::GetTickRateFactor: 1.0 at the normal rate), WNAM @00468D90 (World::GetWorldName).
        // PRAY TEST name @00566400 → PrayManager::CheckChunk @0056F620: 0 for a chunk the index lacks, else nonzero.
        vm.Int("PRAY TEST", m => h.Files.Pray.Test(m.FetchString()));
        // PRAY DEPS chunk install @005688E0 → DependencyHelper @00568980.
        vm.Int("PRAY DEPS", m =>
        {
            string chunk = m.FetchString(); bool install = m.FetchInt() != 0;
            return h.Files.Pray.Dependencies(chunk, install, h.Files.Dirs[InstallDirs.Images], h.Files.ExtraImagesDir)
                ?? throw new CaosRunError(CaosRunError.BasicException, "PRAY DEPS: Chunk not found in PrayManager::GetChunk: " + chunk);
        });
        // PRAY INJT chunk install var @00566D30: DependencyHelper first (nonzero: var = "Failed Dependency Scan", -3); then needs the tags
        // "Agent Type" (else -1) and "Script Count" (else -2) and every "Script 1..n" (else var = the missing tag name, -1); with install 0
        // that is all (0). Else each script runs through CosInstaller::ReadScriptStream (events + install pieces); a failing one puts
        // its messages in var and returns -2.
        // PRAY EXPO and PRAY IMPO write and read DS creature files: the C2E layer adds them (CreatureFileBindings).
        vm.Int("PRAY INJT", m =>
        {
            string chunk = m.FetchString(); int install = m.FetchInt(); var report = m.FetchVariable();
            int dep = h.Files.Pray.Dependencies(chunk, install != 0, h.Files.Dirs[InstallDirs.Images], h.Files.ExtraImagesDir)
                ?? throw new CaosRunError(CaosRunError.BasicException, "PRAY INJT: Chunk not found in PrayManager::GetChunk: " + chunk);
            if (dep != 0) { report.Set("Failed Dependency Scan"); return -3; }
            var t = h.Files.Pray.Tags(chunk)!.Value;
            if (!t.ints.ContainsKey("Agent Type")) return -1;
            if (!t.ints.TryGetValue("Script Count", out int n)) return -2;
            for (int i = 1; i <= n; i++)
                if (!t.strings.ContainsKey("Script " + i)) { report.Set("Script " + i); return -1; }
            if (install == 0) return 0;
            for (int i = 1; i <= n; i++)
            {
                var log = new System.Text.StringBuilder();
                if (!CosInstaller.InjectText(h.World, t.strings["Script " + i], "", log))
                { report.Set("Script " + i + log); return -2; }
            }
            return 0;
        });
        // PRAY AGTI chunk tag default @00567BA0 / AGTS @005696D0: a tag of the chunk's StringIntGroup, the default if missing.
        // A missing chunk makes GetChunk throw a PrayException (a CAOS error).
        vm.Int("PRAY AGTI", m =>
        {
            string chunk = m.FetchString(), tag = m.FetchString(); int def = m.FetchInt();
            var t = h.Files.Pray.Tags(chunk) ?? throw new CaosRunError(CaosRunError.BasicException, "PRAY AGTI: Chunk not found in PrayManager::GetChunk: " + chunk);
            return t.ints.TryGetValue(tag, out var v) ? v : def;
        });
        vm.String("PRAY AGTS", m =>
        {
            string chunk = m.FetchString(), tag = m.FetchString(), def = m.FetchString();
            var t = h.Files.Pray.Tags(chunk) ?? throw new CaosRunError(CaosRunError.BasicException, "PRAY AGTS: Chunk not found in PrayManager::GetChunk: " + chunk);
            return t.strings.TryGetValue(tag, out var v) ? v : def;
        });
    }
}
