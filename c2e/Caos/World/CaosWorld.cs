namespace Anima.C2E.Caos;

/// <summary>
/// The world side of the VM: script store, message queue, world tick, game variables. The host calls
/// each agent's <see cref="AgentScripts.Update"/> at the end of that agent's update (newest agent first),
/// then <see cref="EndTick"/>.
/// </summary>
public sealed partial class CaosWorld(CaosVm vm, ICaosHost host)
{
    public CaosVm Vm { get; } = vm;
    public ICaosHost Host { get; } = host;
    public Scriptorium Scriptorium { get; } = new();
    /// <summary>World tick (World+0x7AB8).</summary>
    public int Tick;
    /// <summary>The Bootstrap folder JECT searches (null: JECT finds nothing).</summary>
    public string? BootstrapDir;
    /// <summary>GNAM (App::GetGameName @0041D280): "Game Name" in machine.cfg.</summary>
    public string GameName = "Docking Station";
    /// <summary>MODU's module list (ModuleImporter::GetModulesDescriptiveList @00576160): "netbabel 148" when engine-netbabel.dll
    /// is loaded; null: "no modules".</summary>
    public string? ModuleList;
    /// <summary>READ's catalogue: tag → strings (CatalogueFile.Load); null: READ fails.</summary>
    public Dictionary<string, List<string>>? Catalogue;
    /// <summary>RuntimeErrorDialog: asked for a run error no event 255 script took; modal, so it returns the answer.
    /// Script null: an error raised outside a script. Null (no window): Stop Script.</summary>
    public Func<ICaosScripted, MacroScript?, CaosRunError, RunErrorChoice>? AskRunError;
    /// <summary>App+0x115 (WOLF 8): no dialog, the agent is killed.</summary>
    public Func<bool>? AutoKillOnError;
    public readonly Dictionary<string, CaosVar> Game = new(StringComparer.Ordinal);
    /// <summary>EAME variables (App::GetEameVar): the engine's, not the world's, so not saved with it.</summary>
    public readonly Dictionary<string, CaosVar> Eame = new(StringComparer.Ordinal);

    readonly Queue<CaosMessage> now = new();
    readonly List<CaosMessage> later = [];      // kept sorted by Due; equal times in send order
    /// <summary>The two queues, for the C2E save (<c>SaveBuild</c>).</summary>
    public IEnumerable<CaosMessage> ImmediateMessages => now;
    public IEnumerable<CaosMessage> DelayedMessages => later;

    /// <summary>A message read from a C2E save, called in the file's order; <paramref name="due"/> is the saved tick of
    /// a delayed one, null for an immediate one.</summary>
    public void RestoreMessage(ICaosScripted to, ICaosAgent? from, int message, CaosVar p1, CaosVar p2, int? due)
    {
        if (due is not int d) { now.Enqueue(new(to, from, message, p1, p2, Tick)); return; }
        later.Insert(later.FindLastIndex(x => x.Due <= d) + 1, new(to, from, message, p1, p2, d));
    }

    /// <summary>World::WriteMessage: delay 0 goes to the FIFO, d &gt; 0 is due at tick + d.</summary>
    public void WriteMessage(ICaosScripted to, ICaosAgent? from, int message, CaosVar p1, CaosVar p2, int delay)
    {
        if (delay <= 0) { now.Enqueue(new(to, from, message, p1, p2, Tick)); return; }
        var m = new CaosMessage(to, from, message, p1, p2, Tick + delay);
        int i = later.FindLastIndex(x => x.Due <= m.Due) + 1;
        later.Insert(i, m);
    }

    /// <summary>
    /// World::TaskHandleMessages @0051F6F0: the FIFO, then every delayed message due by now, repeated
    /// until none is left (messages sent by the scripts started here go out in the same pass).
    /// </summary>
    public void HandleMessages()
    {
        while (true)
        {
            if (now.Count > 0) { Deliver(now.Dequeue()); continue; }
            if (later.Count > 0 && later[0].Due <= Tick) { var m = later[0]; later.RemoveAt(0); Deliver(m); continue; }
            break;
        }
    }

    /// <summary>MessageQueue::RemoveMessagesAbout @004A8780 (World @00522570, from Agent::Trash): every queued message,
    /// immediate or delayed, whose TO is the agent or whose FROM is an agent value equal to it is dropped.</summary>
    public void RemoveMessagesAbout(ICaosAgent a)
    {
        bool About(CaosMessage m) => ReferenceEquals(m.To, a) || ReferenceEquals(m.From, a);
        var keep = now.Where(m => !About(m)).ToList();
        now.Clear();
        foreach (var m in keep) now.Enqueue(m);
        later.RemoveAll(About);
    }

    /// <summary>A script call for every agent, queued: (event, from, P1, P2).</summary>
    public sealed record DeferredScript(int Event, ICaosAgent? From, CaosVar P1, CaosVar P2);
    readonly List<DeferredScript> deferred = [];

    /// <summary>AgentManager::ExecuteScriptOnAllAgentsDeferred @004A0110 (from LinguisticFaculty::Say
    /// @0043A6F0: event 126, P1 the sentence as said, P2 and from the speaker): only queued.</summary>
    public void ExecuteOnAllAgentsDeferred(int ev, ICaosAgent? from, CaosVar p1, CaosVar p2) =>
        deferred.Add(new(ev, from, p1, p2));

    /// <summary>
    /// AgentManager::ExecuteDeferredScripts @004A03E0, first thing in UpdateAllAgents @0049FD60: each
    /// queued call goes to every live agent in the global list (ExecuteScriptOnAllAgents @0049FFB0,
    /// then Agent::ExecuteScriptForEvent @00491330 with the agent's own classifier). No range, sight or
    /// room test; the speaker and creatures are not left out. An agent with no such script does nothing.
    /// <paramref name="agents"/>: the host's agents in list order (one with no CAOS side has no scripts).
    /// </summary>
    public void ExecuteDeferred(Func<IEnumerable<ICaosScripted>> agents)
    {
        if (deferred.Count == 0) return;
        var due = deferred.ToArray();
        deferred.Clear();
        foreach (var d in due) ExecuteOnAllAgents(d.Event, d.From, d.P1, d.P2, agents());
    }

    /// <summary>AgentManager::ExecuteScriptOnAllAgents @0049FFB0: now, to every agent in list order (<paramref
    /// name="agents"/>, newest first). Only an agent with the live flag (not PAUS 1) and not dying (+0xB7D) runs it;
    /// DS then KillAgents a dying one (paused or not) right here, ours waits for its turn in UpdateAllAgents (approx).
    /// </summary>
    public void ExecuteOnAllAgents(int ev, ICaosAgent? from, CaosVar p1, CaosVar p2, IEnumerable<ICaosScripted> agents)
    {
        foreach (var s in agents.ToList())
            if (s.Alive && !s.Paused && !s.Dying) s.Scripts.Execute(ev, from, p1, p2);
    }

    /// <summary>Messages, then the world tick += 1 (TaskSwitcher, after UpdateAllAgents).</summary>
    public void EndTick()
    {
        HandleMessages();
        Tick++;
    }

    /// <summary>
    /// Agent::HandleMessage @0048D2D0. Message numbers are not event numbers (live, session 3):
    /// message 0 activate 1 → event 1, 1 activate 2 → event 2, 2 deactivate → event 0, 3 hit → 3,
    /// 12 eat → 12, others → the same event (HandleOther). From a creature, 0/1/2/3/4/12 are ignored
    /// when BHVR lacks bit 1/2/4/8/0x20/0x10 (Agent::IsFromCreature @0048D170: FROM is an agent handle whose
    /// agent has the creature flag, AgentHandle::IsCreature @0049D260; alive or dead). 5 (drop) has no BHVR test.
    /// 4/5/13/14 go to the host (HandlePickup/HandleDrop/HandleStart/StopHoldHands). 90..100 (HandleUI, vtable
    /// +0x134 @0048E730) run their event (HandleOther @0048E740), then CompoundAgent::HandleUI @004A56B0 hands
    /// the message to each UI part (the host's <see cref="UiMessage"/>).
    /// </summary>
    void Deliver(CaosMessage m)
    {
        // TaskHandleMessages @0051F6F0: a valid TO with the live flag +0xA8C (clear: PAUS 1) and not dying (+0xB7D:
        // KILL OWNR earlier in this pass); else the message is dropped.
        if (!m.To.Alive || m.To.Paused || m.To.Dying) return;
        int bit = m.Message switch { 0 => 1, 1 => 2, 2 => 4, 3 => 8, 4 => 0x20, 12 => 0x10, _ => 0 };
        if (bit != 0 && m.From is { Alive: true, IsCreature: true } && (m.To.Bhvr & bit) == 0) return;
        if (m.Message is not (4 or 5 or 13 or 14) && NativeMessage?.Invoke(m) == true) return;
        int ev = m.Message switch
        {
            0 => 1, 1 => 2, 2 => 0,
            4 or 5 or 13 or 14 => -1,
            _ => m.Message,
        };
        if (ev >= 0)
        {
            // HandleActivate1/2 @0048D460/@0048D670, HandleDeactivate @0048D880, HandleHit @0048DA90, HandleEat
            // @0048E520: the event's script; none (1) and FROM a creature → ErrorMessageHandler::NonLocalisable
            // @004808B0, a modal dialog (ShowErrorMessage @0047FE60: presentation, the host only reports it).
            // HandleOther @0048E740 has no such test.
            int r = m.To.Scripts.Execute(ev, m.From, m.P1, m.P2);
            string? what = m.Message switch { 0 => "activate 1", 1 => "activate 2", 2 => "deactivate", 3 => "hit", 12 => "eat", _ => null };
            if (r == 1 && what != null && m.From is { Alive: true, IsCreature: true })
                ErrorDialog?.Invoke($"No {what} script available for <{m.To.Family}, {m.To.Genus}, {m.To.Species}> despite BHVR");
        }
        else BuiltInMessage?.Invoke(m);
        if (m.Message is >= 90 and <= 100) UiMessage?.Invoke(m);
    }

    /// <summary>The text of an engine error dialog DS would show (no simulation effect; the host may log it).</summary>
    public Action<string>? ErrorDialog;
    /// <summary>The host's handling of the messages that run no script here (4 pickup, 5 drop, 13/14).</summary>
    public Action<CaosMessage>? BuiltInMessage;
    /// <summary>The host's UI parts' share of a message 90..100 (UIButton::HandleUI @004B4EC0), after its event.</summary>
    public Action<CaosMessage>? UiMessage;
    /// <summary>The host's own (non-CAOS) agents: returns true when it handled the message itself (not an engine
    /// path; the terrarium's Garden food and toys).</summary>
    public Func<CaosMessage, bool>? NativeMessage;

    /// <summary>Per installed classifier: script starts and run errors since this world was made or loaded
    /// (a coverage count for the host's report; not part of the engine, not saved).</summary>
    public sealed class ScriptTally { public int Runs, Errors; public string? First; }
    readonly Dictionary<(int, int, int, int), ScriptTally> tally = [];
    public ScriptTally TallyOf(MacroScript s)
    {
        var k = (s.Family, s.Genus, s.Species, s.Event);
        if (!tally.TryGetValue(k, out var t)) tally[k] = t = new ScriptTally();
        return t;
    }
    public ScriptTally? TallyOf(int f, int g, int s, int e) => tally.GetValueOrDefault((f, g, s, e));
    public IEnumerable<KeyValuePair<(int F, int G, int S, int E), ScriptTally>> Tallies => tally;

    /// <summary>Run errors by classifier and message since this world was made or loaded (for the baseline's
    /// report; survives the agent, unlike AgentScripts.Errors; not part of the engine, not saved). At most
    /// 500 distinct keys; later new ones count under "(other)".</summary>
    public readonly Dictionary<(int F, int G, int S, int E, string Message), int> ErrorCounts = [];
    public void CountError(MacroScript? s, string message)
    {
        var k = (s?.Family ?? -1, s?.Genus ?? -1, s?.Species ?? -1, s?.Event ?? -1, message);
        if (!ErrorCounts.ContainsKey(k) && ErrorCounts.Count >= 500) k = (-1, -1, -1, -1, "(other)");
        bool first = !ErrorCounts.ContainsKey(k);
        ErrorCounts[k] = ErrorCounts.GetValueOrDefault(k) + 1;
        if (first) NewError?.Invoke(k);
    }

    /// <summary>Told each new key of <see cref="ErrorCounts"/>, once (WorldReport prints it). Not saved.</summary>
    public Action<(int F, int G, int S, int E, string Message)>? NewError;

    /// <summary>Ops that run as a no-op on purpose until they are ported (once SAVE),
    /// by classifier and op; reported beside ErrorCounts so a deferred op is never silent. Not part of the engine, not saved.</summary>
    public readonly Dictionary<(int F, int G, int S, int E, string Op), int> DeferredCounts = [];
    public void CountDeferred(MacroScript? s, string op)
    {
        var k = (s?.Family ?? -1, s?.Genus ?? -1, s?.Species ?? -1, s?.Event ?? -1, op);
        DeferredCounts[k] = DeferredCounts.GetValueOrDefault(k) + 1;
    }
}
