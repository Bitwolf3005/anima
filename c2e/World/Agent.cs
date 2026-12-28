namespace Anima.C2E.World;

/// <summary>
/// Anything in the world: the hand, a creature's body or any other agent. Positions are
/// in world pixels, y down, (X, Y) the top left corner, as the engine has them. Family, genus
/// and species follow the catalogue's "Agent Classifiers", so the category is the classic one.
/// </summary>
public sealed partial class Agent : IAgent
{
    public long Id;
    long IAgent.Id => Id;
    int IAgent.Family => Family;
    int IAgent.Genus => Genus;
    int IAgent.Species => Species;
    public Kind Kind;
    public int Family, Genus, Species, Category;
    /// <summary>Agent profile (+0xC90 time as a 64-bit timer count, +0xC98 turns taken), cleared by DBG: CPRO.</summary>
    public long ProfTime;
    public int ProfCalls;
    public double X, Y;
    /// <summary>Velocity, pixels per tick (engine floats; see <see cref="PhysicsCore"/>).</summary>
    public double Vx, Vy;
    /// <summary>+C14, CAOS WALL: the last wall the engine (GetLastWallHit)'s physics hit (0 LEFT, 1 RGHT, 2 _UP_, 3 DOWN), -1 none yet.</summary>
    public int Wall = -1;
    /// <summary>How the engine moves it (CAOS ACCG, AERO, ELAS, FRIC, PERM), stored as the engine
    /// stores them: accg, 1 - aero/100, elas/100, 1 - fric/100. Set with <see cref="SetPhysics"/>.</summary>
    public double Accg, Aero = 1, Elas, Fric = 1;
    /// <summary>ELAS, AERO, FRIC and ACCG as the physics seam takes them.</summary>
    public Motion Motion => new(Elas, Aero, Fric, Accg);
    /// <summary>The CAOS integers behind them (+C04 AERO, +BF0 ELAS, +BF4 FRIC; the r-values read these).</summary>
    public int AeroN, ElasN, FricN;
    /// <summary>+A98, CAOS IMSK: the input event mask (no input events here; stored for the r-value).</summary>
    public int Imsk;
    /// <summary>+A94: the dash phase of the port lines drawn on it. Display only, not saved.</summary>
    public uint PortPhase;
    public int Perm = 50;
    /// <summary>+0xBC0, CAOS DCOR: draw the core box (display only).</summary>
    public bool ShowCore;
    /// <summary>Agent::SetAlteredBoundingBox @0048B1D0 (CAOS CORE): +0xC70/74/78/7C as the engine's Box (sorted pairs of the four
    /// arguments), all 0 until set (also saved and loaded as such). The core position is (x + <see cref="CoreB"/>,
    /// y + <see cref="CoreA"/>) (GetCorePosOf @0048B340), the core size (+0xC68, +0xC6C) the box's (C - B, D - A) while one is
    /// set; SetWidth/SetHeight @0048B260/@0048B2D0 write it (= W, H) only while the box is all zero, so without a box the core is
    /// the agent's own box. (After CORE 0 0 0 0 the core size is 0 until the next resize, as in the engine.)</summary>
    public float CoreA, CoreB, CoreC, CoreD;
    public bool HasCoreBox => CoreA != 0 || CoreB != 0 || CoreC != 0 || CoreD != 0;
    public float CoreOffX => CoreB;
    public float CoreOffY => CoreA;
    /// <summary>+0xC68, +0xC6C stored as the engine does: written by <see cref="W"/>/<see cref="H"/> while the box is all zero
    /// and by <see cref="SetCoreBox"/>; saved.</summary>
    public float CoreW, CoreH;
    /// <summary>Agent::SetAlteredBoundingBox @0048B1D0: the box and the core size (C - B, D - A).</summary>
    public void SetCoreBox(float a, float b, float c, float d)
    {
        (CoreA, CoreB, CoreC, CoreD) = (a, b, c, d);
        CoreW = c - b; CoreH = d - a;
    }
    double _w, _h;
    /// <summary>Agent::SetWidth/SetHeight @0048B260/@0048B2D0: always store W/H; store the core size only while the box is all zero.</summary>
    public double W { get => _w; set { _w = value; if (!HasCoreBox) CoreW = (float)value; } }
    public double H { get => _h; set { _h = value; if (!HasCoreBox) CoreH = (float)value; } }
    /// <summary>Agent::GetCorePosOf @0048B340 for an agent position.</summary>
    public (float x, float y) CorePosOf(float x, float y) => (x + CoreB, y + CoreA);
    /// <summary>The core box as the engine tests a location with it: (core x, core y, core width, core height) for position (x, y).</summary>
    public (float x, float y, float w, float h) CoreRect(float x, float y) => (x + CoreB, y + CoreA, CoreW, CoreH);
    /// <summary>+0xAFC PortBundle (PRT: INEW/ONEW; null until the first port).</summary>
    public PortBundle? Ports;
    /// <summary>The engine moves it each tick (not CAOS FALL 0): set by a velocity or a release,
    /// cleared when it comes to rest.</summary>
    /// A creature: falling, +0xC10 = 0 (SkeletalCreature::HandleMovementWhenAutonomous moves it).
    public bool Moving;

    public Agent SetPhysics(double accg, int aero, int elas, int fric)
    {
        var p = new PhysBody().Set(accg, aero, elas, fric);
        (Accg, Aero, Elas, Fric) = (p.Accg, p.Aero, p.Elas, p.Fric);
        (AeroN, ElasN, FricN) = (aero, elas, fric);
        return this;
    }
    /// <summary>Agent::Agent's defaults, stored directly (not through the CAOS formulas): ACCG 0.3f, AERO 0 / 1.0,
    /// ELAS 100 / 1.0, FRIC 100 / 0.0, PERM 50.</summary>
    public Agent SetCtorPhysics()
    {
        (Accg, Aero, Elas, Fric, Perm) = (PhysicsCore.F(0.3), 1, 1, 0, 50);
        (AeroN, ElasN, FricN) = (0, 100, 100);
        return this;
    }
    /// <summary>CAOS BHVR: what a creature may do to it (1 activate 1, 2 activate 2,
    /// 4 deactivate, 8 hit, 16 eat, 32 pick up).</summary>
    public int Bhvr;
    /// <summary>CAOS ATTR (16 invisible).</summary>
    public int Attr;
    /// <summary>Agent+0xCAC Presence (rotation physics, ATTR 1024/2048); the engine builds it in Agent::Init, ours on first use.</summary>
    public Presence Rot => _rot ??= new Presence(this);
    Presence? _rot;
    /// <summary>The presence block as Agent::Write saves it (a fresh one while <see cref="Rot"/> is unused).</summary>
    public byte[] PresenceBytes()
    {
        using var m = new MemoryStream();
        using (var o = new BinaryWriter(m)) (_rot ?? new Presence(this)).Write(o);
        return m.ToArray();
    }
    /// <summary>The plane it is drawn at now (PLNE's r-value, GetPlane): the one it was made with (NEW: SIMP/COMP's last
    /// argument; a creature's unique plane), changed by a carrier (GetPlaneForCarriedAgent). Higher planes draw in front.</summary>
    public int Plane;
    /// <summary>The normal plane (SimpleAgent +0xCB8, CompoundAgent +0xCC8, SkeletalCreature +0x13AC; GetNormalPlane):
    /// what PLNE sets and what StopCarrying puts the plane back to.</summary>
    public int NormalPlane;
    public long Carrier;
    public bool Garbage;
    /// <summary>Agent+0xB7D: KILL OWNR (Command_KILL @00451AE0) only sets this and stops the scripts; UpdateAllAgents
    /// then skips the agent's Update and runs KillAgent after its turn. Saved: Agent::Write/Read keep it
    /// (WorldFile v38; SaveImport reads the export's "dying").</summary>
    public bool Dying;
    /// <summary>Agent+0xA8C clear (the live flag; Agent::Init sets it): PAUS 1, or a run error the player chose to pause
    /// on. UpdateAllAgents @0049FD60 then skips the agent's whole turn (no Update, and a dying one isn't killed),
    /// ExecuteScriptOnAllAgents @0049FFB0 skips it, TaskHandleMessages @0051F6F0 drops messages to it, and Agent::Update
    /// @0048F260 runs no VM step for it. Saved (Agent::Write/Read; WorldFile v57; SaveImport reads raw "live_a8c").</summary>
    public bool Paused;
    /// <summary>Agent+0xC81, MIRA (Agent/CompoundAgent::DrawMirrored @00494B50/004A6430). Saved (c80_c5c[1]; WorldFile v71).</summary>
    public bool Mirrored;
    /// <summary>The debug highlight box (SetWhetherHighlighted @0041B2B0, set by a creature's attention while App+9A is
    /// on): Agent+0x18 and the colour +1C/+20/+24. Saved (x18; WorldFile v76).</summary>
    public bool Highlighted;
    public int HighlightRed, HighlightGreen, HighlightBlue;
    /// <summary>Agent+0xC80: a box was drawn last update, so the next one resets the image's lines first.</summary>
    public bool HighlightDrawn;
    /// <summary>Agent+0xC4C: never put anywhere yet (Agent::Init sets it; MarkValidPositionNow @004937D0, called by
    /// MVSF, MVTO/FLTO, MVFT and a pick-up, clears it). Agent::Update then skips movement and collisions, and a
    /// creature its walk, pose, pregnancy and air quality; SetAttributes skips its ATTR 64 location test. Set by NEW:
    /// (SIMP/COMP/VHCL) and for unborn creatures (NEWC to the hatch script's MVSF); a save carries it.</summary>
    public bool InvalidPosition;
    /// <summary>Agent+0xB6C == 2 (floating), stored: set only by Agent::SetMovementStatus @004936E0 from SetAttributes
    /// (ATTR 32 while autonomous) and StopCarrying (ATTR 32); NEW: with ATTR 32 does not float. A carried agent's
    /// status (3/4) comes from <see cref="Carrier"/> and overrides it.</summary>
    public bool Floating;
    /// <summary>Agent+0xBD4/+0xBD8: the float-relative position (to the FREL agent, else the main camera's view
    /// position), set when it starts floating and by FloatTo; -9876 (0xC61A5000) from Agent::Init.</summary>
    public float FloatX = -9876f, FloatY = -9876f;
    /// <summary>Its place in the main camera's floating list (Camera +0xAC vector; Agent::SetMovementStatus @004936E0
    /// push_backs it on becoming status 2, removes it on leaving): Camera::Update notifies them in this order.</summary>
    public long FloatSeq;
    /// <summary>Agent+0xA90: how many times Agent::Update @0048D5B0 ran on it (0 at construction, incremented first
    /// thing, saved). A creature's faculties run when it is ≡ Creature+E30 (mod 4), its pose steps when it is even.</summary>
    public int UpdateCount;
    /// <summary>The controlled sound: +0x298 channel (-1 none), +0x29C name ("" none), +0x2A0 loop. The engine saves
    /// the last two.</summary>
    public int SoundSlot = -1;
    /// <summary>The voice's catalogue tag (VOIC, VOIS, first words); "" for the C2E save's voice, if any.</summary>
    public string VoiceName = "";
    public string SoundName = "";
    public bool SoundLoop;
    /// <summary>Agent+0xC58/+0xC5C: the width and height Agent::Update @0048F260 saw last tick (-1 from Agent::Init,
    /// saved). A change on an ATTR 64 agent re-tests its location ("invalid map error").</summary>
    public float LastW = -1f, LastH = -1f;
    /// <summary>Unused since the hand-written egg went; still in the world file.</summary>
    public long HatchEgg;
    int _ca = -1;
    float _caRate;
    /// <summary>The cellular automaton (smell) it adds to its room each update, -1 none (Agent +c2c). Setting a
    /// new value is Agent::SetEmission @0048F040: only a change (of CA or rate) sets <see cref="CaState"/> 2.</summary>
    public int Ca { get => _ca; set { if (value != _ca) { _ca = value; CaState = 2; } } }
    /// <summary>The EMIT amount (Agent +c30; CAOS EMIT; 10 x the room's gain of it goes into the room).</summary>
    public float CaRate { get => _caRate; set { if (value != _caRate) { _caRate = value; CaState = 2; } } }
    /// <summary>Agent +c48, Agent::HandleCA @0048F0C0's state: 0 nothing, 1 emitting, 2 changed (SetEmission, a
    /// load of a navigable emitter). Saved.</summary>
    public int CaState;
    /// <summary>On a DS map: what the agent currently has in the rooms' smell field (Agent +c38,
    /// +c40, +c3c in Agent::HandleCA @0048F0C0), taken out again when it moves or changes. +c44 (the
    /// applied CA is navigable) is <c>EmitRoom >= 0</c>: +c3c is only set for a navigable CA.</summary>
    public int EmitCa = -1, EmitRoom = -1;
    public float EmitRate;
    /// <summary>Sets <see cref="Ca"/>/<see cref="CaRate"/> without marking a change (loading).</summary>
    public void LoadEmission(int ca, float rate, int state) { _ca = ca; _caRate = rate; CaState = state; }
    /// <summary>A native egg's timer.</summary>
    public int Timer;
    /// <summary>Non-zero for a laid egg (its plane).</summary>
    public long Parent;
    /// <summary>A scripted agent: part 0's pose. An egg: its pose (0-3 growing, 4 hatched, the shell still lying
    /// there), the sex the child will have (1 male, 2 female) and the genome slot laid into it.</summary>
    public int Pose, EggSex;
    public Anima.C2E.Life.Faculties.ChildSlot? Egg;
    /// <summary>A non-creature agent's genome store slots other than 1 (GENE LOAD/CROS: the egg layer's 9 and 10); slot 1 is <see cref="Egg"/>.</summary>
    public Dictionary<int, Anima.C2E.Life.Faculties.ChildSlot>? Slots;
    public Anima.C2E.Life.Faculties.ChildSlot? GetSlot(int slot) =>
        slot == 1 ? Egg : Slots != null && Slots.TryGetValue(slot, out var s) ? s : null;
    public void SetSlot(int slot, Anima.C2E.Life.Faculties.ChildSlot? s)
    {
        if (slot == 1) Egg = s;
        else if (s == null) Slots?.Remove(slot);
        else (Slots ??= new())[slot] = s;
    }

    /// <summary>Its scripting side (made when a script first touches it), and whether it was made by
    /// scripts (NEW: from a .cos, or a C2E save's agent); false for the hand and creatures' bodies.</summary>
    public IAgentScript? Script;
    public bool Scripted;

    // Engine state, not on ScriptedAgent: none of it needs a scripting language.
    public readonly SortedDictionary<int, ImagePart> Parts = [];
    public void AddPart(int part, ImagePart p)
    {
        if (Parts.ContainsKey(part)) throw new EngineError(0x76, $"part {part} already exists", part);
        Parts[part] = p;
    }
    public ImagePart Part(int n) => Parts.TryGetValue(n, out var p) ? p
        : throw new EngineError(EngineError.InvalidTarget, $"agent {(int)Id} ({Family} {Genus} {Species}) has no part {n} (parts {string.Join(",", Parts.Keys)})");
    /// <summary>LINE on a creature: its image's lines (an agent's are on <see cref="ImagePart.Lines"/>).</summary>
    public List<DrawnLine>? Lines;
    /// <summary>RNGE (Command_RNGE @004562E0, +0xC50): how far ESEE looks. New agents get 500 (the constructor's 0x43FA0000).</summary>
    public float Range = 500f;
    /// <summary>Made by NEW: SIMP: one image, and the part number is ignored (SimpleAgent::ShowPose @004B4300 etc.).</summary>
    public bool Simple;
    /// <summary>Agent+0xC54, pixel-perfect hit testing for a simple agent (default on; TRAN, Agent::SetPixelPerfectTesting
    /// @0048BF00; saved, raw.c54): Agent::HitTest @00493260 then also tests the image's solid pixels.</summary>
    public bool PixelPerfect = true;
    /// <summary>PUPT (AddAPointWhereIPickAgentsUp) and PUHL (AddAPointWhereYouCanPickMeUp): pose → point
    /// relative to the agent. DS's vectors (+0xB38, +0xB28) hold one point per image of the primary entity (its +0x44,
    /// the NEW: count; InitialisePickupPointsAndHandles @0048C780, Simple/CompoundAgent constructors), each (-1, -1) =
    /// unset (@0060EE68); pose -1 sets every one. A key of -1 is only in worlds saved before that (read as every pose).</summary>
    public readonly Dictionary<int, (int X, int Y)> PickupPoints = [], HandlePoints = [];

    /// <summary>The hand has no part here; its pose count is its "hand" sprite's (PointerAgent loads it), set when PUPT/PUHL reach it.</summary>
    public int HandPoses;
    int PoseCount => Parts.TryGetValue(0, out var p) ? p.Count : HandPoses;

    /// <summary>Agent::AddAPointWhereIPickAgentsUp @00493140 / AddAPointWhereYouCanPickMeUp @004930C0: false (run
    /// error 0x41) for a pose outside the vector other than -1.</summary>
    public bool SetPoint(Dictionary<int, (int X, int Y)> d, int pose, int x, int y)
    {
        if (pose >= 0 && pose < PoseCount) { d[pose] = (x, y); return true; }
        if (pose != -1) return false;
        d.Clear();
        for (int k = 0; k < PoseCount; k++) d[k] = (x, y);
        return true;
    }

    /// <summary>The point for <paramref name="pose"/> (-1: the current pose, image − base of part 0), null when out of
    /// the vector or unset (-1, -1).</summary>
    public (int X, int Y)? PointAt(Dictionary<int, (int X, int Y)> d, int pose)
    {
        if (!Parts.TryGetValue(0, out var p0)) return null;          // GetPrimaryEntity: none
        if (pose == -1) pose = p0.Pose;
        if (pose < 0 || pose >= p0.Count) return null;
        if (!d.TryGetValue(pose, out var q) && !d.TryGetValue(-1, out q)) return null;
        return q == (-1, -1) ? null : q;
    }
    /// <summary>Made by NEW: VHCL: the Vehicle part (Vehicle.obj); null for other agents.</summary>
    public Cabin? Vehicle;
    /// <summary>FREL (Agent::AttachFloatingWith @004947D0, +BDC): the agent FLTO positions are relative to; 0 is the
    /// camera. A floating agent follows it every tick (Floaters.Move).</summary>
    public long FloatWith;
    /// <summary>CLAC (Agent::SetDefaultClickAction @004944C0, +c18): the message a hand click sends; -1 none.</summary>
    public int Clac;
    /// <summary>CLIK (SetDefaultClickActionCycle @004944E0): +c1c the next of the three messages (+c20..c28), -1 no cycle.</summary>
    public int ClickState = -1;
    public readonly int[] ClickCycle = new int[3];

    /// <summary>Agent::DecideClickActionByState @00494510, run by Simple and Compound ClickAction: takes the next message
    /// that isn't -1 into +c18 (the CLIK command never leaves all three -1).</summary>
    public void DecideClickAction()
    {
        if (ClickState == -1 || ClickCycle.All(c => c == -1)) return;
        do { Clac = ClickCycle[ClickState]; ClickState = (ClickState + 1) % 3; } while (Clac == -1);
    }
    /// <summary>Agent::GoBackToLastClickActionState @00494560 (a refused unforced drop).</summary>
    public void StepBackClickAction()
    {
        if (ClickState != -1) ClickState = ClickState > 0 ? ClickState - 1 : 2;
    }

    /// <summary>A C2E save's click fields: raw +c18 and +c20..c28; the export's "clac" is +c1c (unsigned in some exports).</summary>
    public void ImportClick(System.Text.Json.JsonElement j)
    {
        var raw = j.GetProperty("raw");
        Clac = (int)raw.GetProperty("clac?_c18").GetInt64();
        if (j.TryGetProperty("clac", out var state)) ClickState = (int)state.GetInt64();
        if (raw.TryGetProperty("c20", out var cycle))
            for (int k = 0; k < 3; k++) ClickCycle[k] = (int)cycle[k].GetInt64();
    }

    /// <summary>After the VM (SimpleAgent::Update @004B4230: Agent::Update, then Animate). Part 0's pose is the agent's,
    /// and its current frame's size the agent's width and height (SetWidth/SetHeight, vtable +0xB4/+0xB8, from
    /// EntityImage +0x200/+0x204, which SetCurrentBitmap sets; CompoundAgent::OwnUpdate @004A5620 the same from part 0).</summary>
    internal void Animate(Func<string, SpriteFile.Frame[]>? sprite = null, Action<ImagePart>? afterPart = null)
    {
        foreach (var p in Parts.Values) { p.Animate(); afterPart?.Invoke(p); }   // a part's Tick: CompoundPart::Tick, then its own (UIButton)
        if (!Parts.TryGetValue(0, out var p0)) return;
        Pose = p0.Pose;
        if (sprite?.Invoke(p0.Sprite) is { } fr && p0.First + p0.Image < fr.Length)
            (W, H) = (fr[p0.First + p0.Image].W, fr[p0.First + p0.Image].H);
    }


    public double CentreX => X + W / 2;
    public double CentreY => Y + H / 2;
    public double Bottom => Y + H;
}
