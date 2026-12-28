namespace Anima.C2E.Caos;

/// <summary>
/// An agent's scripts: its stack of machines (Agent+0xAB0, depth ≤ 10) and its timer (TICK).
/// </summary>
public sealed partial class AgentScripts(CaosWorld world, ICaosScripted self)
{
    public const int Timer = 9;
    readonly List<CaosMachine> stack = [new CaosMachine(world)];
    public CaosWorld World { get; } = world;
    /// <summary>TICK period (Agent+0xB60) and counter (+0xB5C).</summary>
    public int TimerPeriod, TimerCount;
    /// <summary>Run errors of this agent's scripts, oldest first, the first 100 (the engine shows a dialog; all are counted in CaosWorld.ErrorCounts).</summary>
    public readonly List<(MacroScript? Script, CaosRunError Error)> Errors = [];

    /// <summary>The host's counter: called with the event each time a script starts (not saved).</summary>
    public Action<int>? Started;

    public CaosMachine Top => stack[^1];
    /// <summary>The stack, bottom to top (the order Agent::Write @00491D00 writes it).</summary>
    public IReadOnlyList<CaosMachine> Machines => stack;
    /// <summary>A load's pushed machine (Agent::Read), to be restored by the caller.</summary>
    public CaosMachine PushForLoad() { var vm = new CaosMachine(World); stack.Add(vm); return vm; }
    public int Depth => stack.Count;
    public bool Running => Top.State != CaosMachine.RunState.Stopped;

    public void SetTimer(int period) { TimerPeriod = period; TimerCount = 0; }

    /// <summary>
    /// ExecuteScriptForClassifier @00490F50: 0 started, 1 no such script, 2 refused (a running
    /// script is never interrupted by the timer, nor by anything while LOCKed). A started script
    /// runs its first instruction at once.
    /// </summary>
    public int Execute(int ev, ICaosAgent? from, CaosVar? p1 = null, CaosVar? p2 = null) => Execute(ev, from, p1, p2, false);

    /// <summary>ExecuteScriptForClassifier @00490F50 with another classifier's script (the pointer's 104/105 run the
    /// carried agent's family/genus/species script, which falls back like any search).</summary>
    public int ExecuteFor(int family, int genus, int species, int ev, ICaosAgent? from, CaosVar? p1 = null, CaosVar? p2 = null) =>
        Execute(ev, from, p1, p2, false, (family, genus, species));

    /// <summary>Agent::ExecuteScriptForEvent @00491330 with FROM as a plain variable: NEWC's event 10 passes INTEGERZERO
    /// (FROM is the integer 0, TYPE 0, not a null agent).</summary>
    public int Execute(int ev, CaosVar from, CaosVar? p1, CaosVar? p2) => Execute(ev, from, p1, p2, false);

    int Execute(int ev, ICaosAgent? from, CaosVar? p1, CaosVar? p2, bool inst, (int F, int G, int S)? cls = null) =>
        Execute(ev, CaosVar.Of(from), p1, p2, inst, cls);

    int Execute(int ev, CaosVar from, CaosVar? p1, CaosVar? p2, bool inst, (int F, int G, int S)? cls = null)
    {
        var vm = Top;
        if (vm.State != CaosMachine.RunState.Stopped && ev != 255)
        {
            if (ev == Timer || vm.Lock) return 2;
        }
        var (f, g, sp) = cls ?? (self.Family, self.Genus, self.Species);
        var s = World.Scriptorium.Find(f, g, sp, ev);
        if (s == null) return 1;
        vm.Start(s, self, from, p1, p2);
        World.TallyOf(s).Runs++;
        Started?.Invoke(ev);
        if (inst) vm.Inst = true;
        Run(vm, 1);
        PopIfFinished();
        return 0;
    }

    /// <summary>
    /// CallScript @0048B420 (CALL): push a machine that inherits INST, run the event's first
    /// instruction; if it hasn't finished, the caller stops for this tick and waits for it. Live: from
    /// an INST section the whole callee runs at once and the caller goes on in the same tick (the
    /// INST flag survives the start, which clears it otherwise).
    /// </summary>
    public void Call(CaosMachine caller, int ev, CaosVar p1, CaosVar p2)
    {
        if (stack.Count > 9) throw new CaosRunError(CaosRunError.Unsupported, "CallScript recursion too deep");
        var vm = new CaosMachine(World);
        stack.Add(vm);
        Execute(ev, self, p1, p2, caller.Inst);
        if (Top == vm) caller.QuantaLeft = 0;
    }

    /// <summary>The end of Agent::Update @0048F260: timer, then UpdateVM(5) on the top machine.</summary>
    public void Update()
    {
        if (TimerPeriod > 0 && ++TimerCount >= TimerPeriod)
        {
            TimerCount = 0;
            Execute(Timer, self);
        }
        // Agent::Update @0048F260 tests +0xA8C again before UpdateVM: an agent paused earlier in its own turn runs no VM step
        if (self.Paused) return;
        Run(Top, 5);
        PopIfFinished();
    }

    /// <summary>Agent::HandleRunError @004937E0 for an error the engine raises outside a script (Agent::Update's
    /// "invalid map error"): straight to HandleRunError, no event 255 script.</summary>
    public void RunError(CaosRunError e)
    {
        e = e.Localise(World.Catalogue);
        if (Errors.Count < 100) Errors.Add((null, e));
        World.CountError(null, e.Detail);
        HandleRunError(null, e);
    }

    /// <summary>ScriptAgent error event: run with _P1_ the failing script's event and _P2_ the message.</summary>
    const int ErrorEvent = 255;

    void Run(CaosMachine vm, int quanta)
    {
        var script = vm.Script;
        vm.HoldOnError = true;     // the answer decides whether the script goes on
        vm.Update(quanta);
        if (vm.Error is { } e)
        {
            if (Errors.Count < 100) Errors.Add((script, e)); // capped: long runs keep only the first 100 per agent
            World.CountError(script, e.Detail);
            if (script != null) { var t = World.TallyOf(script); if (t.Errors++ == 0) t.First = e.Detail; }
            vm.ClearError();
            // the Catch blocks of Agent::Update @0048FCC1 and ExecuteScriptForClassifier @004910E2: the agent's error
            // script takes the failed one's place; the dialog only without one, or for an error inside it
            if (script != null && script.Event != ErrorEvent &&
                Execute(ErrorEvent, CaosVar.Of((ICaosAgent)self), CaosVar.Of(script.Event), CaosVar.Of(e.Message)) == 0) return;
            HandleRunError(script, e);
        }
    }

    /// <summary>Agent::HandleRunError @004937E0. Ignore and Pause Game leave the script where the failed command left
    /// it, so it goes on from there.</summary>
    void HandleRunError(MacroScript? script, CaosRunError e)
    {
        if (World.AutoKillOnError?.Invoke() != true)
            switch (World.AskRunError?.Invoke(self, script, e) ?? (script != null ? RunErrorChoice.StopScript : RunErrorChoice.Ignore))
            {
                case RunErrorChoice.Ignore: return;
                case RunErrorChoice.Freeze: self.Freeze(); return;
                case RunErrorChoice.Pause: self.PauseGame(); return;
                case RunErrorChoice.StopScript: StopAll(); return;
            }
        self.KillOnError();
    }

    /// <summary>PopCurrentVmIfFinished @0048B6F0: drop a finished CALL machine; the caller resumes after its CALL.</summary>
    void PopIfFinished()
    {
        if (stack.Count > 1 && Top.State == CaosMachine.RunState.Stopped) stack.RemoveAt(stack.Count - 1);
    }

    /// <summary>StopAllScripts: every machine stopped, back to depth 1.</summary>
    public void StopAll()
    {
        stack.RemoveRange(1, stack.Count - 1);
        stack[0].Stop();
    }
}
