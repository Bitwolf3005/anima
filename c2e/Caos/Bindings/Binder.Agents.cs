using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterAgents()
    {
        // PRAY FILE name category install @00567930: !InstallFile(name, ConvertCategoryToAppId(category), install): 0 when the file is
        // there (or just written), 1 otherwise. Category 2 files go to PrayManager.InstallImagesDir.
        vm.Int("PRAY FILE", m =>
        {
            string name = m.FetchString(); int cat = m.FetchInt(); bool install = m.FetchInt() != 0;
            return h.Files.Pray.InstallFile(name, PrayManager.AppIdOf(cat), install, h.Files.Dirs[InstallDirs.Images], h.Files.ExtraImagesDir) ? 0 : 1;
        });
        // HAND @00457FB0 / Command_HAND @00458120: the pointer's name; setting it calls PointerAgent::SetName only when it differs.
        vm.String("HAND", _ => w.Pointer.Name);
        vm.Command("HAND", m => { var s = m.FetchString(); if (s != w.Pointer.Name) w.Pointer.SetName(s); });
        vm.Command("REAF", _ => h.Files.ReloadCatalogue());   // @0046A3F0
        vm.Float("PACE", _ => 1.0f);
        vm.String("WNAM", _ => w.WorldName ?? "");
        // LIMB @0046AD00: ValidFsp(part, genus - 1, sex, age, variant, "c16") (the species is the genus argument less one), then
        // BuildFsp and the path and extension cut: the file stem; no match: ""
        vm.String("LIMB", m =>
        {
            int part = m.FetchInt(), genus = m.FetchInt(), sex = m.FetchInt(), age = m.FetchInt(), variant = m.FetchInt();
            var f = w.BodyArt?.LimbFile(part, genus - 1, sex, age, variant);
            return f == null ? "" : Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
        });
        // WEBB @0046A9D0: ShellExecute of "http://" + the string with '\' -> '/', ' ' -> "%20", '"' -> "%22", '\'' -> "%27",
        // '`' -> "%60"; a headless world opens nothing, the URL is kept for hosts and tests
        vm.Command("WEBB", m =>
        {
            var s = m.FetchString();
            var sb = new System.Text.StringBuilder("http://");
            foreach (char c in s)
                sb.Append(c switch { '\\' => "/", ' ' => "%20", '"' => "%22", '\'' => "%27", '`' => "%60", _ => c.ToString() });
            w.LastWebUrl = sb.ToString();
        });
        vm.String("WUID",_ => w.WorldUid ?? "");      // StringRV_WUID @00468F00: World::GetUniqueIdentifier
        // NCLS / PCLS @004575D0 / @004576A0: AgentManager::FindNextAgent @004A1910 / FindPreviousAgent @004A1A80 over
        // FindByFGS's list: the element after (before) the one equal to the agent, wrapping round; the agent is not in
        // the list (or is NULL): the first element; an empty list: NULL
        vm.Agent("NCLS", m => NextPrev(m, +1));
        vm.Agent("PCLS", m => NextPrev(m, -1));
        // SCOL a b scroll-flag word @0046A5E0: App+0x18 = (App+0x18 & a) ^ b, returned; the two byte arrays (App+0x1C, +0x2C: the
        // scroll steps of the view) are stored by the UI only.
        vm.Int("SCOL", m =>
        {
            int a1 = m.FetchInt(), b1 = m.FetchInt();
            w.Cameras.ScrollFlags = w.Cameras.ScrollFlags & a1 ^ b1;
            byte[] up = m.FetchBytes(), down = m.FetchBytes();
            // approx: the DS script reads the flags with SCOL 0 7 and always passes tables; empty ones are ignored
            if (up.Length > 0) w.Cameras.ScrollUp = up;
            if (down.Length > 0) w.Cameras.ScrollDown = down;
            return w.Cameras.ScrollFlags;
        });
    }

    ICaosAgent? NextPrev(CaosMachine m, int dir)
    {
        var from = m.FetchAgent();
        int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
        var list = h.FindByFgs(f, g, s).ToList();
        if (list.Count == 0) return null;
        int i = from == null ? -1 : list.IndexOf(from);
        return i < 0 ? list[0] : list[(i + dir + list.Count) % list.Count];
    }
}
