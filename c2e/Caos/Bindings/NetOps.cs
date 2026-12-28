using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

/// <summary>The NET: ops of engine-netbabel.dll (NetHandlers, handlers @10008F80..@1000D510) for a terrarium that is always
/// offline: NetManager::Online() is false (state +0x2F8 never reaches 3), so nothing is sent or fetched. Each op follows its
/// handler with that branch taken. NET: LINE/HEAR live in CaosHost.cs.</summary>
public static class NetOps
{
    public static void Register(CaosVm vm, C2ECaos h)
    {
        var w = h.W;

        // WHON user @1000AED0: AddToWWR (@10022630) sets its "wait" flag only when Online, so offline: IsUserOnline is false,
        // script 138 runs on TARG now (FROM null, P1 the user, P2 0; 137 would be online), and TARG joins myWhoseWantedMap[user].
        vm.Command("NET: WHON", m =>
        {
            string user = m.FetchString();
            var a = m.Targ == null ? null : C2ECaos.A(m.Targ);
            if (a != null) w.Net.AgentEvent(a, 138, EngineValue.Of(user), EngineValue.Zero);
            if (!w.Net.WhoseWanted.TryGetValue(user, out var set)) w.Net.WhoseWanted[user] = set = [];
            set.Add(a?.Id ?? 0);
        });
        // WHOF user @1000B190: TARG leaves the user's set; an empty set erases the key (and RemoveFromWWR, a no-op offline).
        vm.Command("NET: WHOF", m =>
        {
            string user = m.FetchString();
            long id = m.Targ == null ? 0 : C2ECaos.A(m.Targ).Id;
            if (!w.Net.WhoseWanted.TryGetValue(user, out var set)) return;
            set.Remove(id);
            if (set.Count == 0) w.Net.WhoseWanted.Remove(user);
        });
        // WHOZ @1000B400: TARG leaves every user's set.
        vm.Command("NET: WHOZ", m =>
        {
            long id = m.Targ == null ? 0 : C2ECaos.A(m.Targ).Id;
            foreach (var user in w.Net.WhoseWanted.Keys.ToList())
            {
                w.Net.WhoseWanted[user].Remove(id);
                if (w.Net.WhoseWanted[user].Count == 0) w.Net.WhoseWanted.Remove(user);
            }
        });
        // WHOD @1000B2B0 / HEAD @1000CC60: debug dump to the machine's output stream (run error 0x5E without one).
        void Dump(CaosMachine m, Dictionary<string, HashSet<long>> map, string head)
        {
            var o = m.Output ?? throw new CaosRunError(0x5e, "no output stream");
            long targ = m.Targ == null ? 0 : C2ECaos.A(m.Targ).Id;
            o.Append(map.Count).Append(head).Append('\n');
            foreach (var key in map.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                o.Append(key).Append(": ");
                foreach (long id in map[key].OrderBy(x => x)) o.Append(id == targ && targ != 0 ? "targ " : "someone ");
                o.Append('\n');
            }
        }
        vm.Command("NET: WHOD", m => Dump(m, w.Net.WhoseWanted, " users in agent WWR"));
        vm.Command("NET: HEAD", m => Dump(m, w.Net.Hearing, " channels"));
        // WRIT user channel msgid p1 p2 @1000C680: all five args are fetched, then `!Online` returns: nothing is sent.
        vm.Command("NET: WRIT", m =>
        {
            m.FetchString(); m.FetchString(); m.FetchInt(); m.FetchGeneric(); m.FetchGeneric();
        });
        // PASS nick password @10009560: run error (tag "net_babel", 1) when online, else SetNickname.
        vm.Command("NET: PASS", m => { w.Net.Nickname = m.FetchString(); w.Net.Password = m.FetchString(); });
        vm.String("NET: PASS", _ => w.Net.Nickname);                  // @10009AF0 GetNickname
        // STAT v v v v @10009EC0: GetStatus leaves the -1 defaults; no blocking offline.
        vm.Command("NET: STAT", m => { for (int i = 0; i < 4; i++) m.FetchVariable().Set(-1); });
        // UNIK user v @10009D20: FetchUserData offline hands back "" without blocking (help text: "empty string if offline").
        vm.Command("NET: UNIK", m => { m.FetchString(); m.FetchVariable().Set(""); });
        // RUSO v @1000D510: DSFetchRandomUser offline: "" (not yet read from DSNetManager @1001C420).
        vm.Command("NET: RUSO", m => m.FetchVariable().Set(""));
        // ULIN user @10009C80: IsUserOnline is false when !Online.
        vm.Int("NET: ULIN", m => { m.FetchString(); return 0; });
        // ERRA @1000A250 = NetManager+0x284 (starts 0); RAWE = +0x144 (the babel client's last error, starts 0 as far as read).
        vm.Int("NET: ERRA", _ => 0);
        vm.Int("NET: RAWE", _ => 0);
        // EXPO chunk user @1000A400 / MAKE spot name user report @1000A8F0: ReturnUniqueOutboxFilename (@10021C00) gives ""
        // while the outbox folder (NetManager+8) is unset, which is until a login, so run error (tag "net_babel", 2).
        vm.Int("NET: EXPO", m =>
        {
            m.FetchString(); m.FetchString();
            throw new CaosRunError(CaosRunError.TagError, "net_babel 2: no outbox file name (offline)");
        });
        vm.Int("NET: MAKE", m =>
        {
            m.FetchInt(); m.FetchString(); m.FetchString(); m.FetchVariable();
            throw new CaosRunError(CaosRunError.TagError, "net_babel 2: no outbox file name (offline)");
        });
        // USER @10009400 myUserID, "" until a login; HOST @10009FA0 "" when !Online; WHAT @1000A270 the message thread's debug text.
        vm.String("NET: USER", _ => "");
        vm.String("NET: HOST", _ => "");
        vm.String("NET: WHAT", _ => "");
        // FROM resource @1000AC60: the sender of a `.warp` chunk file (FindUserWhoSentFile), "" for anything else; offline no
        // warp file arrives.
        vm.String("NET: FROM", m => { m.FetchString(); return ""; });
    }
}
