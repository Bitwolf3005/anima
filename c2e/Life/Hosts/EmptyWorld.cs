using System.Collections.Generic;
using Anima.C2E.Life.Faculties;

namespace Anima.C2E.Life.Hosts{
    /// <summary>
    /// The smallest host: a world with nothing in it. The creature sees nothing, stands
    /// nowhere, has no scripts to run and is never carried; its biochemistry, brain, ageing and
    /// death still run. Useful as a starting point for a real host and for tests.
    /// </summary>
    public class EmptyWorld : ICreatureHost
    {
        public readonly Dictionary<long, Creature> Creatures = new Dictionary<long, Creature>();
        public readonly List<string> Events = new List<string>();
        public float VisualRange = 500f;

        public virtual bool PrepareForAgeing(Creature c, int nextStage) => true;
        public virtual void Aged(Creature c) => Events.Add($"aged {c.State.Self} to stage {c.Life.Stage}");
        public virtual void Died(Creature c) => Events.Add($"died {c.State.Self}");
        public virtual void FireScript(Creature c, int eventNo) => Events.Add($"script {eventNo} on {c.State.Self}");

        /// <summary>No scripts: every action fails to start (nonzero).</summary>
        public virtual int ExecuteScriptForClassifier(Creature c, int family, int genus, int species, int eventNo) => 1;
        public virtual void StopAllScripts(Creature c) { }
        /// <summary>ResetAnimationString @0042F650 on the host's skeleton (the state's copy is already empty).</summary>
        public virtual void ResetAnimationString(Creature c) { }
        public virtual bool VmIsRunning(Creature c) => false;

        public virtual long GetNearestCreatureOrPointer(Creature c) => 0;
        public virtual void Say(Creature c, string text) => Events.Add($"{c.State.Self} says {text}");
        public virtual void Shout(Creature c, string text, int a, int b) { }
        public virtual void HearSentence(Creature c, long from, string sentence, int verb, int noun) { }

        /// <summary>Not in a room (so the air is fine).</summary>
        public virtual int GetHeadRoomType(Creature c) => -1;
        public virtual bool HasValidPosition(Creature c) => true;
        public virtual void SetPregnancyStage(Creature c, float progesterone) { }
        public virtual Vec2 GetNosePosition(Creature c) => default;
        public virtual double GetSensoryDistanceFromAgent(Creature c, long agent) => 0.0;
        /// <summary>No creature of the other sex: one more than the visual range.</summary>
        public virtual double DistanceToNearestCreature(Creature c, int sex, int genus) => VisualRange + 1.0;

        public virtual bool IsGarbage(long agent) => false;
        public virtual bool IsCreature(long agent) => Creatures.ContainsKey(agent);
        public virtual bool IsPointerAgent(long agent) => false;
        public virtual Creature? GetCreature(long agent) => Creatures.TryGetValue(agent, out var c) ? c : null;
        /// <summary>The creatures in the order they were added (Dictionary keeps it while
        /// none is removed).</summary>
        public virtual long[] GetCreatureCollection() => new List<long>(Creatures.Keys).ToArray();
        public virtual long GetCarrier(long agent) => 0;
        public virtual long GetCarried(long agent) => 0;
        public virtual int GetMovementStatus(long agent) => 0;
        public virtual bool IsStopped(long agent) => true;
        public virtual Vec2 GetPosition(long agent) => default;
        public virtual Vec2 GetCentre(long agent) => default;
        public virtual double GetWidth(long agent) => 0.0;
        public virtual double GetHeight(long agent) => 0.0;
        public virtual double GetCAIncrease(long agent) => 0.0;
        public virtual double GetVisualRange(long agent) => VisualRange;
        public virtual int GetFamily(long agent) => Creatures.TryGetValue(agent, out var c) ? c.State.Family : 0;
        public virtual int GetGenus(long agent) => Creatures.TryGetValue(agent, out var c) ? c.State.Genus : 0;
        public virtual int GetSpecies(long agent) => Creatures.TryGetValue(agent, out var c) ? c.State.Species : 0;
        public virtual int TestAttributes(long agent, int mask) => 0;
        public virtual Vec2 WhereShouldCreaturesPressMe(long agent) => default;
        public virtual Vec2 TrackPoint(long agent) => default;
        public virtual bool GetRoomID(long agent, out int room) { room = -1; return false; }
        public virtual bool CanSee(long viewer, long agent) => false;
        public virtual void SetWhetherHighlighted(long agent, bool on, int r, int g, int b) { }
        public virtual int GetCategoryIdOfAgent(long agent) => -1;
        public virtual int GetCategoryIdFromSmellId(int smell) => -1;
        public virtual long[] FindBySight(long viewer) => new long[0];

        public virtual long GetSelectedCreature() => 0;
        public virtual double Mood() => 0.0;
        public virtual double Threat() => 0.0;
        public virtual bool GetRoomIDForPoint(Vec2 point, out int room) { room = -1; return false; }
        public virtual float GetRoomProperty(int room, int ca) => 0f;
        public virtual float GetRoomPropertyMinusMyContribution(long agent, out bool found) { found = false; return 0f; }
        public virtual bool HighlightAttention => false;
        public virtual long GetPointer() => 0;
        public virtual long PointerIsTouching() => 0;
        public virtual string GetCategoryName(int category) => "";
        public virtual int GetGameVarInteger(string name) => 0;
        public virtual float GetGameVarFloat(string name) => 0f;
        public virtual string[] GetMonikerFriendlyNames(int genus) => new[] { "norn" };
        public virtual string GenerateUniqueIdentifier(string mumMoniker, string dadMoniker, byte[] randomBytes) =>
            Conception.StandInUniqueIdentifier(mumMoniker, dadMoniker, randomBytes);
        public virtual bool GenomeFileExists(string moniker) => false;
        public virtual void Conceived(Creature? mum, int slot, string moniker, byte[] genome, string mumMoniker,
            string dadMoniker, bool identicalTwin) { }
        public virtual void MarkGenomeFileForAttic(string moniker) { }

        /// <summary>A plain in-memory history store: events in order, no time stamps.</summary>
        public readonly Dictionary<string, List<(LifeEventType Type, string Mon1, string Mon2)>> Histories =
            new Dictionary<string, List<(LifeEventType, string, string)>>();
        public readonly Dictionary<string, (int Genus, int Mutations, int Crossovers)> HistoryGeneticData =
            new Dictionary<string, (int, int, int)>();
        public virtual void AddLifeEvent(string moniker, LifeEventType type, string mon1, string mon2)
        {
            if (!Histories.TryGetValue(moniker, out var l)) Histories[moniker] = l = new List<(LifeEventType, string, string)>();
            l.Add((type, mon1, mon2));
        }
        public virtual void SetHistoryGeneticData(string moniker, int genus, int mutations, int crossovers) =>
            HistoryGeneticData[moniker] = (genus, mutations, crossovers);
        public virtual (LifeEventType Type, string Mon1, string Mon2)? GetLifeEvent(string moniker, int index) =>
            Histories.TryGetValue(moniker, out var l) && index >= 0 && index < l.Count ? l[index] : null;
        public virtual string GetWorldUniqueIdentifier() => "";
        public virtual string GetPointerName() => "hand";
    }
}
