using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.World;

/// <summary>The tick: RunTick's phases in the engine's order, the per-agent update stages, port snapping and the window events.</summary>
public sealed partial class C2EWorld
{
    // ------------------------------------------------------------------------------------
    // the tick
    // ------------------------------------------------------------------------------------

    /// <summary>App::ToggleFullScreenMode @0054EC50 → MainCamera @0057EB90 → DisplayEngine @00474330 (DoChangeScreenMode
    /// flips +0x58; MainCamera+0x100 copies it). On success, event 123 for every agent now (ExecuteScriptOnAllAgents
    /// @0049FFB0, newest first, from null, P1 P2 0); a failure sets App+0x96 instead. The terrarium can't fail, and its
    /// window size stays as it is (presentation).</summary>
    void ToggleFullScreen()
    {
        FullScreen = !FullScreen;
        RaiseWindowResized();
    }

    /// <summary>App+0x97 (App::WindowHasResized @0054E8E0): the main loop → internalWindowHasResized @0054E8F0 → event 123.</summary>
    public bool WindowResized;

    void RaiseWindowResized()
    {
        if (Scripting == null) return;
        var zero = EngineValue.Zero;
        foreach (var a in Enumerable.Range(0, Agents.Count).Select(k => Agents[Agents.Count - 1 - k]).ToList())
            if (!a.Garbage && a.Script != null) a.Script.Execute(123, null, zero, zero);
    }

    /// <summary>The agents with a scripting side in the engine's list order (newest first).</summary>
    IEnumerable<Agent> ScriptedAgents() =>
        Enumerable.Range(0, Agents.Count).Select(k => Agents[Agents.Count - 1 - k])
            .Where(a => !a.Garbage && a.Script != null);

    /// <summary>The end of World::Load @005207A0, after every way into a world (a fresh bootstrap or a save): event 128
    /// "world loaded" on every agent, at once, FROM null, P1 and P2 0. The host calls it; WorldFile.Load
    /// does not, so that a save read back is the bytes written.</summary>
    public void WorldLoaded()
    {
        if (Scripting == null) return;
        Scripting.SetTick((int)Tick);
        var zero = EngineValue.Zero;
        Scripting.ExecuteOnAll(128, null, zero, zero, ScriptedAgents());
    }

    /// <summary>The world phases of one tick, in order. DS: HandleMessages @00476FC0 → App::UpdateApp
    /// @0054E000 → World::TaskSwitcher @0051F630.</summary>
    public enum TickPhase { Setup, Deferred, Agents, Messages, Music, Sound, Automata, Sweep, Advance, Present }

    /// <summary>Called before each phase runs, for a diffable phase trace; null (the default) costs nothing.</summary>
    public Action<TickPhase, long>? PhaseTrace;

    (TickPhase Phase, Action Run)[]? _phases;

    (TickPhase, Action)[] Phases => _phases ??=
    [
        (TickPhase.Setup, PhaseSetup),
        (TickPhase.Deferred, PhaseDeferred),
        (TickPhase.Agents, PhaseAgents),
        (TickPhase.Messages, PhaseMessages),
        (TickPhase.Music, PhaseMusic),
        (TickPhase.Sound, PhaseSound),
        (TickPhase.Automata, PhaseAutomata),
        (TickPhase.Sweep, PhaseSweep),
        (TickPhase.Advance, PhaseAdvance),
        (TickPhase.Present, PhasePresent),
    ];

    public void RunTick()
    {
        if (!GameTicking) return;
        foreach (var (phase, run) in Phases)
        {
            PhaseTrace?.Invoke(phase, Tick);
            run();
        }
    }

    void PhaseSetup()
    {
        Wires.Lines.Clear();
        Scripting?.SetTick((int)Tick);
        Automata.Index = (int)((CaPhase0 + Tick / 2) % 20);   // Map +5b24 during this tick's agent updates
    }

    /// <summary>AgentManager::ExecuteDeferredScripts @004A03E0, the start of UpdateAllAgents: speech, event 126; the
    /// engine's list is newest first.</summary>
    void PhaseDeferred() => Scripting?.ExecuteDeferred(ScriptedAgents);

    /// <summary>AgentManager::UpdateAllAgents @0049FD60.</summary>
    void PhaseAgents()
    {
        // UpdateAllAgents walks ourAgentList front to back, and a new agent goes to the front
        // (insert(begin), @0049E4C6), so the newest updates first (caos-vm.md, live). Agents is oldest
        // first, so walk it from the end; one made during the loop is appended and not visited this tick.
        for (int i = Agents.Count - 1; i >= 0; i--)
        {
            var a = Agents[i];
            if (a.Garbage || a.Paused) continue;   // UpdateAllAgents: a paused agent (+0xA8C clear) has no turn at all
            // UpdateAllAgents @0049FD60: no Update once +0xB7D (KILL OWNR) is set; after its turn, KillAgent.
            if (!a.Dying)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                UpdateAgentOnce(a);
                a.ProfTime += System.Diagnostics.Stopwatch.GetTimestamp() - t0; a.ProfCalls++;   // +0xC90 / +0xC98
            }
            if (a.Dying && !a.Garbage) Kill(a);
        }
        ProfilerTicks++;   // Agent::ourAgentProfilerTicks
    }

    /// <summary>App::UpdateApp @0054E000 after TaskSwitcher, then HandleMessages' input flush.</summary>
    void PhasePresent()
    {
        if (FullScreenToggle) { FullScreenToggle = false; ToggleFullScreen(); }
        if (WindowResized) { WindowResized = false; RaiseWindowResized(); }
        // App::UpdateApp @0054E000: after TaskSwitcher, MainCamera::Render when WOLF bit 1 or 4 is set; bit 4 is cleared
        if ((Wolf & 5) != 0) { Cameras.Render(); Wolf &= ~4; }
        { int now = Environment.TickCount; LastTickGap = now - _lastStamp; _lastStamp = now; EngineTicks++; }
        Input.Flush();   // HandleMessages @00476FC0: UpdateApp, then InputManager::SysFlushEventBuffer
    }

    /// <summary>App +0x144 (engine_distance_before_port_line_snaps, App ctor 0054CC60): the longest a port line can be.
    /// +0x140 (600, "warns") only changes how the line is drawn.</summary>
    internal const float PortSnapDistance = 800f;

    /// <summary>Agent::IsConnectionValid @0048C4E0 (the snap distance, the two agents' centres in one metaroom, neither carried by a
    /// flying vehicle).</summary>
    internal bool PortConnectionValid(Port a, Port b)
    {
        if (Get(a.Owner) is not { } oa || Get(b.Owner) is not { } ob) return false;
        float dx = (float)(b.X + ob.X) - (float)(a.X + oa.X), dy = (float)(b.Y + ob.Y) - (float)(a.Y + oa.Y);
        if (dx * dx + dy * dy > PortSnapDistance * PortSnapDistance) return false;
        if (!Map.MetaRoomIdAt((float)(oa.X + oa.W / 2), (float)(oa.Y + oa.H / 2), out int ma) || ma < 0) return false;
        if (!Map.MetaRoomIdAt((float)(ob.X + ob.W / 2), (float)(ob.Y + ob.H / 2), out int mb) || mb < 0 || ma != mb) return false;
        foreach (var ag in new[] { oa, ob })
            if (ag.Carrier != 0 && Get(ag.Carrier) is { Vehicle: not null } veh && veh.Floating) return false;
        return true;
    }

    /// <summary>Agent::HandleConnections @0048EE20: each input port's countdown falls 20 a tick to 0; a link no longer valid is
    /// cut and message 0x76 goes to the output's owner, and the agent's own script 0x76 runs once if any was cut.</summary>
    void HandleConnections(Agent a)
    {
        var ins = a.Ports!.Inputs;
        bool cut = false;
        for (int i = 0; i < ins.Count; i++)
        {
            if (ins[i] is not { } p) continue;
            p.Countdown = p.Countdown < 1 ? 0 : p.Countdown - 20;
            if (p.From is not { } o) continue;
            if (PortConnectionValid(p, o)) { Wires.DrawConnection(a, p, o, Get(o.Owner)!); continue; }
            p.Disconnect();
            cut = true;
            if (Scripting != null && Get(o.Owner) is { } to) Scripting.Message(to, a, 0x76, EngineValue.Zero, EngineValue.Zero, 0);
        }
        if (cut && Scripting != null) Scripting.Of(a).Execute(0x76, a, EngineValue.Zero, EngineValue.Zero);
    }

    /// <summary>The named stages of one agent's update.</summary>
    public enum AgentStage
    {
        PointerVelocity, Count, Sound, FollowCarrier, RotateBefore, Move, RotateAfter, Ca, Input, Connections, Highlight,
        ScriptVm, HandVm, PointerUpdate,
        CreatureNewc, CreatureFall, CreatureCa, CreatureInput, CreatureVm, Faculties, CreaturePosition, Pose, CreatureTail,
    }

    /// <summary>Called before each agent stage runs, for a diffable stage trace; null (the default) costs nothing.</summary>
    public Action<AgentStage, Agent>? StageTrace;

    /// <summary>One stage: <c>Run</c> returns false to end the agent's turn (nothing left for it to do); with
    /// <c>Stop</c>, the turn also ends if the stage killed the agent (DS checks there, between the calls).</summary>
    readonly record struct Stage(AgentStage Id, Func<Agent, bool> Run, bool Stop = false);

    Stage[]? _scriptedStages, _handStages, _creatureStages, _plainStages;

    /// <summary>Agent::Update @0048F260, common to every kind: pointer velocity, count, sound, carrier, movement, then
    /// (HandleCA for non-creatures) input, ports, highlight.</summary>
    Stage[] HeadStages() =>
    [
        new(AgentStage.PointerVelocity, a => { if (a.Id == HandId) Pointer.UpdateVelocity(a); return true; }),   // PointerAgent::Update's first part
        new(AgentStage.Count, a => { if (a.Kind != Kind.Creature || !InNewc(a)) a.UpdateCount++; return true; }),   // +A90++ (not while NEWC forms it)
        new(AgentStage.Sound, a => { if (a.UpdateCount % 5 == 0) Sounds.HandleSound(a); return true; }),
        new(AgentStage.FollowCarrier, a => { Carrying.FollowCarrier(a); return true; }),
        // HandleMovement @00490410 only with a valid position (+0xC4C), switched on the status; ATTR 0x400/0x800 rotation around it
        new(AgentStage.RotateBefore, a =>
        {
            _rot = !a.InvalidPosition && a.Kind != Kind.Creature && (a.Attr & 0xC00) != 0;
            (_rotCx0, _rotCy0) = _rot ? (a.Rot.CentreX, a.Rot.CentreY) : (0f, 0f);
            if (_rot) RotationBefore(a);
            return true;
        }),
        new(AgentStage.Move, a =>
        {
            if (a.InvalidPosition) { }
            else if (a.Floating && a.Carrier == 0) Floaters.Move(a);   // creatures too (no override of +0x100); runs no script
            else if (a.Moving && a.Carrier == 0 && a.Kind != Kind.Creature) MoveFree(a);   // shifts its passengers itself (before event 6)
            else if (a.Moving && a.Carrier != 0 && a.Kind != Kind.Creature && Get(a.Carrier) is { Vehicle: Cabin cab } veh)
                MoveInCabin(a, veh, cab);
            return true;
        }, Stop: true),                                                     // a collision script may kill it
        new(AgentStage.RotateAfter, a => { if (_rot && !a.InvalidPosition) RotationAfter(a, _rotCx0, _rotCy0); return true; }, Stop: true),
        new(AgentStage.Ca, a => { if (a.Kind != Kind.Creature) { Automata.HandleCa(a); Placement.CheckSizeChange(a); } return true; }),   // HandleCA after the movement
        new(AgentStage.Input, a => { if ((a.Imsk & Input.Mask) != 0) HandleInputEvents(a); return true; }, Stop: true),
        new(AgentStage.Connections, a => { if (a.Ports != null) HandleConnections(a); return true; }),   // after HandleCA, before the VM
        new(AgentStage.Highlight, a => { Lines.DrawHighlight(a); return true; }),
    ];

    bool _rot;
    float _rotCx0, _rotCy0;

    /// <summary>Scripted agents (any kind): Agent::Update's timer and VM last, SimpleAgent::Update @004B4230 animates; the
    /// hand's PointerUpdate after.</summary>
    Stage[] ScriptedTail() =>
    [
        new(AgentStage.ScriptVm, a => { if (a.Script != null) { a.Script.Update(); a.Animate(Files!.Sprite, p => Pointer.ButtonTick(a, p)); } return true; }),
        new(AgentStage.PointerUpdate, a => { if (a.Id == HandId) Pointer.Update(a); return true; }),
    ];

    /// <summary>The unscripted hand: timer and VM, then SimpleAgent::Update animates its "hand" sprite; PointerUpdate.</summary>
    Stage[] HandTail() =>
    [
        new(AgentStage.HandVm, a =>
        {
            if (Scripting == null) return true;
            var hand = Scripting.Of(a);
            if (a.Parts.Count == 0 && Files!.Sprite("hand").Length is > 0 and var n)
            {
                a.Simple = true;
                a.AddPart(0, new ImagePart("hand", 0, n));
            }
            hand.Update();
            a.Animate();
            return true;
        }, Stop: true),
        new(AgentStage.PointerUpdate, a => { Pointer.Update(a); return true; }),
    ];

    Stage[] StagesFor(Agent a) =>
        a.Scripted ? _scriptedStages ??= [.. HeadStages(), .. ScriptedTail()]
        : a.Kind == Kind.Hand ? _handStages ??= [.. HeadStages(), .. HandTail()]
        : a.Kind == Kind.Creature ? _creatureStages ??= [.. HeadStages(), .. CreatureTail()]
        : _plainStages ??= HeadStages();

    /// <summary>One agent's Update in UpdateAllAgents (the body of PhaseAgents' loop): its kind's stage list, with one
    /// rule between stages (a stage marked Stop ends the turn if the agent was killed).</summary>
    void UpdateAgentOnce(Agent a)
    {
        foreach (var s in StagesFor(a))
        {
            StageTrace?.Invoke(s.Id, a);
            if (!s.Run(a)) return;
            if (s.Stop && a.Garbage) return;
        }
    }

    /// <summary>Agent::Update @0048F260 before HandleMovement, for ATTR 1024/2048 (TestAttributes 0x400 | 0x800):
    /// Presence::Update, then UpdateFromPresence @00494BD0 = SetBaseImage(pose offset, part 0). Not
    /// diffed live, creatures not hooked (their skeleton moves them).</summary>
    void RotationBefore(Agent a)
    {
        a.Rot.Update();
        Scripting!.Of(a);   // gives it a scripting side, as the CAOS port always did here
        var part = a.Simple ? a.Part(0) : a.Parts.GetValueOrDefault(0);
        if (part == null) return;
        int bitmaps = Files!.Sprite(part.Sprite) is { Length: > 0 } f ? f.Length : int.MaxValue;
        part.SetBase(a.Rot.GetPoseOffset(), bitmaps);
    }

    /// <summary>Agent::Update after HandleMovement: Presence::UpdateFromAgent; for ATTR 2048 the collision loop over
    /// every agent with 2048 (IsImpactingWith, ImpactWith from the centre at the tick's start, MoveTo the agent's
    /// own position, then script 8 with the other agent as P1 and 0 as P2).</summary>
    void RotationAfter(Agent a, float cx0, float cy0)
    {
        a.Rot.UpdateFromAgent();
        if ((a.Attr & 0x800) == 0) return;
        foreach (var o in Agents.ToArray())
        {
            if (o.Garbage || (o.Attr & 0x800) == 0 || !a.Rot.IsImpactingWith(o.Rot)) continue;
            a.Rot.ImpactWith(o.Rot, cx0, cy0);
            Placement.CarriedMoveTo(a, (float)a.X, (float)a.Y);
            if (a.Script != null) a.Script.Execute(8, a, EngineValue.Of(o), EngineValue.Zero);
            if (a.Garbage) return;
        }
    }

    /// <summary>World::TaskHandleMessages @0051F6F0, after UpdateAllAgents: what agents (and the page's hand, between
    /// ticks) sent, then the scripts' MESG WRIT.</summary>
    void PhaseMessages()
    {
        if (Messages.Count > 0)
        {
            var due = Messages.ToArray();
            Messages.Clear();
            foreach (var m in due) Deliver(m.To, m.Msg, m.From, m.P1, m.P2);
        }
        Scripting?.HandleMessages();           // the scripts' MESG WRIT, after every agent's update
        Pointer.MouseVx = Pointer.MouseVy = 0;                 // the page's mouse velocity lasts one tick (see MouseVx)
    }

    /// <summary>World::TaskMusic @0051F970, every 20th tick.</summary>
    void PhaseMusic()
    {
        if (Scripting != null && Tick % 20 == 19) MusicState.Update();
    }

    /// <summary>SoundManager::Update @00534260 and the music's MusicManager::Update @0052E6E0; FadeOut / FadeIn
    /// (World::MuteSoundManagers): muted, the target is -10000. Not when WPAU'd.</summary>
    void PhaseSound()
    {
        if (WorldPaused) return;
        Sounds.Manager?.Update((Mute & 1) != 0 ? -10000 : SfxVolume);
        MusicState.Fade((Mute & 2) != 0);
    }

    /// <summary>TaskSwitcher: CA update (Map::UpdateCurrentCAProperty @0051A590) only when not WPAU'd.</summary>
    void PhaseAutomata()
    {
        if (!WorldPaused) Automata.Update();
    }

    /// <summary>Port-side: drop the agents killed this tick (DS frees them in ~Agent when the last handle goes).</summary>
    void PhaseSweep()
    {
        foreach (var a in Agents) if (a.Garbage) { a.Ports?.KillAllConnections(); Automata.Trash(a); }   // ~Agent: PortBundle::KillAllConnections   // the hand ports' removals (Kill already did it)
        if (Agents.RemoveAll(a => a.Garbage) > 0)
            foreach (var id in _byId.Where(kv => kv.Value.Garbage).Select(kv => kv.Key).ToList())
            {
                _byId.Remove(id);
                if (Creatures.Remove(id)) { ForgetBody(id); LastSaid.Remove(id); }
            }
    }

    /// <summary>World +0x7AB8 in TaskSwitcher: the world tick, not when WPAU'd.</summary>
    void PhaseAdvance()
    {
        if (!WorldPaused) Tick++;
        Scripting?.SetTick((int)Tick);   // WTIK and MESG WRT+ between ticks see the new tick, as in DS
    }
}
