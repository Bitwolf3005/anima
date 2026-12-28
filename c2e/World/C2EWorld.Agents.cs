using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.World;

/// <summary>Agent facts and events the world answers for any agent: its placement, pointer/vehicle/bacterium tests, script events.</summary>
public sealed partial class C2EWorld
{
    /// <summary>An agent's own moves and planes (<see cref="World.Placement"/>).</summary>
    public Placement Placement => _placement ??= new(this);
    Placement? _placement;

    /// <summary>MusicFaculty::SelectableByUser @004414A0 (Creature::Music, +0xCD0 slot +0x50): GAME "Grettin" (made as
    /// int 0 if missing, World::GetGameVar) holding the integer 1, else the creature's genus is 1 (the faculty's +0x10 =
    /// the creature's AgentFacultyInterface, slot +0xC Agent::GetClassifier @0041B2A0, byte +8 = genus).</summary>
    internal bool SelectableByUser(Agent c)
    {
        var g = Settings!.Get("Grettin");
        if (g.Kind == ValueKind.Int && g.Int == 1) return true;
        return (byte)c.Genus == 1;
    }

    public static bool IsBacterium(Agent a) => a.Family == 2 && a.Genus == 32 && a.Species == 23 && !a.Garbage;

    internal static bool IsVehicle(Agent? x) => x?.Vehicle != null;

    internal bool IsPointer(Agent h) => h.Id == HandId || h.Kind == Kind.Hand;

    /// <summary>ExecuteScriptForEvent (vtable +8) on a scripted agent, FROM <paramref name="from"/>.</summary>
    internal void AgentEvent(Agent a, int ev, Agent? from, EngineValue p1, EngineValue p2)
    {
        if (a.Garbage || !a.Scripted || Scripting == null) return;
        Scripting.Of(a).Execute(ev, from, p1, p2);
    }

    /// <summary>One tick of the engine's movement (Map::MoveAgentInsideRoomSystem) for a free agent.</summary>
    void MoveFree(Agent a)
    {
        // the engine moves the core position (+0xBC4) with the core size (+0xC68) and MoveTo's the agent to the result as is
        var p = new PhysBody { X = PhysicsCore.F(a.X + a.CoreB), Y = PhysicsCore.F(a.Y + a.CoreA), Vx = a.Vx, Vy = a.Vy, W = a.CoreW, H = a.CoreH, Perm = a.Perm,
                               Accg = a.Accg, Aero = a.Aero, Elas = a.Elas, Fric = a.Fric, Attr = a.Attr };
        var hits = a.Script != null ? new List<PhysHit>() : null;
        PhysicsModel.Move(Map, p, hits);
        double x0 = a.X, y0 = a.Y;
        (a.X, a.Y, a.Vx, a.Vy) = (p.X, p.Y, p.Vx, p.Vy);
        Placement.ShiftPassengers(a, a.X - x0, a.Y - y0);             // the MoveTo (vtable +0x40; Vehicle's shifts), before event 6
        // +0xC10 = 1 only on MoveAgentInsideRoomSystem's stop (slide friction, or 9 sub-steps); s31: no stop for
        // "no physics and still" (an old rule of ours; DS keeps such an agent moving)
        if (p.Stopped) a.Moving = false;
        // Agent::HandleMovementWhenAutonomous @00490460: after a hit, +C14 = the wall and ExecuteScriptForEvent(6,
        // FROM = self, P1/P2 = the velocity at the last hit), through the AgentFacultyInterface vtable slot 2 (@004913A0):
        // it starts like a message, not like CALL (the 1 1 168 particles die on their first contact)
        if (hits is { Count: > 0 })
        {
            var h = hits[^1];
            a.Wall = h.Wall;
            a.Script!.Execute(6, a, EngineValue.Of((float)h.Vx), EngineValue.Of((float)h.Vy));
        }
        // an agent with no physics and no collisions (a lift, the HLM's pickup agent 1 1 174, attr 16) goes where its script
        // steers it, in or out of the rooms (PhysicsCore.Move's perm-0 branch, as the engine). The net below put the DS map's
        // pickup agent, and the norn it carries, under the meso floor for good. PhysicsCore without collisions
        // (bacteria, attr 144) gets no net either: live, such an agent falls out of every room (room -1) and past the map's
        // bottom (y > 100000 after 10 s), and the bacteria script checks `room` itself.
        if ((a.Attr & 64) == 0) return;
        if (a.Y > FloorY - a.H + 1 || a.X < MinX - 1 || a.X > Width - a.W + 1 || Map.RoomAt(a.CentreX, a.CentreY) == null)
        {   // out of the rooms: cannot happen with the engine's walls, but never lose an agent. The floor under the agent
            // itself, else the top one: from the top, a toy a norn dropped in the DS meso went to metaroom 0
            double nx = a.X, ny = a.Y;
            a.X = Math.Clamp(a.X, MinX + 1, Width - a.W);
            double under = Map.FloorUnder(a.CentreX, a.Y);
            a.Y = (under < FloorY ? under : Map.FloorUnder(a.CentreX, StartY)) - a.H;
            Placement.ShiftPassengers(a, a.X - nx, a.Y - ny);
            a.Vx = a.Vy = 0; a.Moving = false;
        }
    }

    /// <param name="plane">a fixed plane instead of the draw (a NEWC'd creature: SetupDefaults' 100 until its body is built).</param>
    public void Add(Agent a, int? plane = null)
    {
        a.Plane = a.NormalPlane = plane ?? (a.Kind == Kind.Creature ? UniqueCreaturePlane(a.Id) : MadePlane(a));
        Agents.Add(a); _byId[a.Id] = a;
    }

    // --- planes (display only: the page's draw order and the head-'?' notch 5) ---------------
    /// <summary>The plane of an agent no script made (NEW: and a load set theirs afterwards).</summary>
    static int MadePlane(Agent a) => a.Kind switch
    {
        Kind.Hand => int.MaxValue,                     // the save's hand entity plane
        Kind.Egg => a.Parent != 0 ? 2000 : 5000,       // laid: DS creatureBreeding.cos:646; egg layer: plne 5000 on landing (Norn Egg layer.cos:488)
        _ => 0,
    };

    /// <summary>AgentManager::UniqueCreaturePlane @004A05D0: 1000-3000 at random (RandQD1's LCG),
    /// rolled again while another creature's plane is in [p, p + 8]. Only creatures in ourCreatureCollection count:
    /// another creature still in its NEWC build is not there yet.</summary>
    int UniqueCreaturePlane(long self)
    {
        while (true)
        {
            int p = Rand(1000, 3000);
            if (!Agents.Any(o => o.Kind == Kind.Creature && o.Id != self && !o.Garbage && !NewcBuilding.Contains(o.Id)
                && o.Plane >= p && o.Plane <= p + 8))
                return p;
        }
    }

    /// <summary>The plane it is drawn at. Agent::StartCarrying sets the carried agent to the carrier's
    /// GetPlaneForCarriedAgent unless that is -1: the hand gives its plane − 100 (PointerAgent @004AADF0);
    /// a creature or compound agent has no entity at +0xB44 (null in C2E saves), so gives -1 and the
    /// agent keeps its plane. Back to its own plane once dropped (assumed, not traced).</summary>
    public int PlaneOf(Agent a) => a.Plane;
    public Agent? Get(long id) => id != 0 && _byId.TryGetValue(id, out var a) && !a.Garbage ? a : null;

    /// <summary>The scripting layer, the engine settings and the game files; null in a world with no scripting.</summary>
    public IScripting? Scripting;
    public IEngineSettings? Settings;
    public IGameFiles? Files;
    /// <summary>The world's <see cref="GameFiles"/> (null without a game folder, or with a lab world's own <see cref="Files"/>).</summary>
    public GameFiles? GameFolder => Files as GameFiles;

    /// <summary>The world's game files from that install folder (the engine makes them, a scripting layer
    /// only reads them): the ones it has if they come from the same folder, else new ones.</summary>
    public GameFiles UseGameFiles(string installDir)
    {
        if (Files is GameFiles g && g.InstallDir == installDir) return g;
        Files = g = new GameFiles(this, installDir);
        return g;
    }

    /// <summary>How agents and creatures move and collide: DS's physics by default; a lab world sets its own
    /// (see <see cref="IPhysics"/>). Named so, not <c>PhysicsCore</c>, to keep <see cref="PhysicsCore"/> the static helpers.</summary>
    public IPhysics PhysicsModel = ClassicPhysics.Instance;

    /// <summary>App+0x99, ShouldSkeletonsAnimateDoubleSpeed: the pose steps every tick, not on even ones
    /// (<see cref="RefreshFromGameVariables"/>).</summary>
    public bool SkeletonDoubleSpeed;

    /// <summary>App+0x9A: creatures draw a box round what they attend to (DSEE, or Shift+Delete with the debug keys).</summary>
    public bool ShowAttention;
    public bool HighlightAttention => ShowAttention;
    public void SetWhetherHighlighted(long agent, bool on, int r, int g, int b)
    {
        if (Get(agent) is { } a) (a.Highlighted, a.HighlightRed, a.HighlightGreen, a.HighlightBlue) = (on, r, g, b);
    }

    /// <summary>SensoryFaculty::GetCategoryIdOfClassifier @004441F0: the first of the catalogue's 40 "Agent Classifiers"
    /// that Classifier::GenericMatchForWildCard @004A4780 (family, genus, species; the entry's 0 is a wildcard) matches,
    /// else -1. The DS table: 0 = "999 999 999" (never matches), 2 g 0 → g (1..25), 3 g 0 → 25 + g (1..10),
    /// 4 g 0 → 35 + g (1..4); no entry names a species. Was 0 for no match (category 0 "self"), so scenery and other
    /// unclassified agents were candidates for category 0 in SensoryFaculty's representative search.</summary>
    public static int CategoryFor(int f, int g) => (f, g) switch
    {
        (2, >= 1 and <= 25) => g,
        (3, >= 1 and <= 10) => 25 + g,
        (4, >= 1 and <= 4) => 35 + g,
        _ => -1,
    };

    /// <summary>A category's name for the diagnostics, "-" for -1.</summary>
    public static string CategoryLabel(int c) => c >= 0 && c < CategoryNames.Length ? CategoryNames[c] : "-";

    /// <summary>The terrarium kind of an agent a script makes (its behaviour still comes from its scripts).</summary>
    public static Kind KindFor(int f, int g, int s) => (f, g) switch
    {
        (4, _) => Kind.Creature,
        (2, 3 or 8 or 11) => Kind.Fruit,
        (3, 4) => Kind.Egg,
        _ => Kind.Emitter,
    };

    /// <summary>KILL (AgentManager::KillAgent @004A1190): a creature leaves the creature list and, if it was the
    /// selected creature, NORN is cleared; then Trash; the tables forget it at the end of the tick (the kill list is
    /// emptied at the end of UpdateAllAgents).
    /// Trash (Agent @004914A0; Vehicle::Trash @004BC8C0 runs BreakLinksToOtherAgents first, before the CA): the CA out,
    /// World::RemoveMessagesAbout (to or from it), BreakLinksToOtherAgents, GenomeStore::ClearAllSlots @00425240 (each
    /// filled slot's genome file to the attic), the 100 OVs set to integer 0, the
    /// NAME map emptied, the VM stack deleted, then +0xB7C (garbage; the genome files are only listed for the attic,
    /// CaosHost.MoveFilesToAttic moves them). Ports break their links at ~Agent (C2EWorld.Tick.cs, PortBundle::KillAllConnections). Not ported: the
    /// Presence (+0xCAC, rotation, dormant), image/sound/camera floating list (presentation); the class overrides
    /// (SkeletalCreature/Creature/CreatureAgent: skeleton and faculties freed, CompoundAgent: parts freed) only free.</summary>
    public void Kill(Agent a)
    {
        if (a.Id == SelectedCreature) SetSelectedCreature(0);
        Sounds.StopControlledSound(a, false);
        bool vehicle = a.Vehicle != null;
        if (vehicle) BreakLinksToOtherAgents(a);
        Cameras.RemoteList.RemoveAll(e => e.Agent == a.Id);   // CompoundAgent::Trash deletes its parts (cameras unlisted)
        Automata.Trash(a);
        Scripting?.Forget(a);
        Messages.RemoveAll(m => m.To == a.Id || m.From == a.Id);
        BreakLinksToOtherAgents(a);
        // GenomeStore::ClearAllSlots @00425240: a creature's own genome (slot 0) and children, an agent's slots
        if (a.Kind == Kind.Creature && Creatures.TryGetValue(a.Id, out var dead))
        {
            MarkGenomeFileForAttic(dead.State.Moniker);
            foreach (var child in dead.Children) MarkGenomeFileForAttic(child.Moniker);
        }
        if (a.Egg != null) MarkGenomeFileForAttic(a.Egg.Moniker);
        foreach (var slot in a.Slots?.Values.ToList() ?? []) MarkGenomeFileForAttic(slot.Moniker);
        a.Script?.Kill();
        a.Carrier = 0;
        a.Garbage = true;
    }

    /// <summary>Agent::BreakLinksToOtherAgents @00494590 (vtable +0x34): ports (dormant); carried → its own
    /// TryToBeDropped(itself, 0, 0, forced); carrying (+0xB78) → the carried agent's TryToBeDropped(it, 0, 0, forced);
    /// DetachFloatingWith (its FREL link), then each agent floating with it detaches (FREL back to the camera).
    /// Vehicle::BreakLinksToOtherAgents @004BCAF0 first drops each valid passenger the same way (invalid ones erased).</summary>
    void BreakLinksToOtherAgents(Agent a)
    {
        var zero = EngineValue.Zero;
        if (a.Vehicle is Cabin cab)
        {
            foreach (long id in cab.Passengers.ToList())
                if (Get(id) is Agent p && !p.Garbage) Carrying.TryToBeDropped(p, a, zero, zero, true);
            cab.Passengers.Clear();
        }
        if (Get(a.Carrier) is Agent { Garbage: false }) Carrying.TryToBeDropped(a, a, zero, zero, true);
        if (Get(Carrying.CarryingOf(a)) is Agent held && held.Carrier == a.Id) Carrying.TryToBeDropped(held, a, zero, zero, true);
        if (a.Script != null)
        {
            a.FloatWith = 0;
            foreach (var x in Agents) if (x.Script != null && x.FloatWith == a.Id) x.FloatWith = 0;
        }
    }

    /// <summary>App+0x13D/+0x13F/+0x13E/+0x115 as CAOS WOLF bits 1/2/4/8 (App::EorWolfValues @00555E50: (bits AND a) EOR
    /// b, the new value returned). App::App sets +0x13D = 1, the rest 0. App::UpdateApp @0054E000 renders the main
    /// camera after TaskSwitcher when bit 1 or 4 is set, then clears bit 4 (a one-off). DS keeps them in the App, not
    /// the world; ours saves them with the world.</summary>
    public int Wolf = 1;
    public int EorWolf(int and, int eor)
    {
        Wolf = (Wolf & and ^ eor) & 15;
        return Wolf;
    }
}
