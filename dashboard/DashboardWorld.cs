using Anima.C2E.Life.Hosts;

namespace Anima.Dashboard;

/// <summary>
/// The empty world, plus a hand (agent <see cref="Hand"/>, the sender of the dashboard's pokes,
/// so that pats and slaps teach) and a log of what the creature asks of the world. Logging
/// only records: every answer is the empty world's.
/// </summary>
sealed class DashboardWorld : EmptyWorld
{
    public const long Hand = 2;
    public Func<uint> Clock = () => 0;
    public readonly List<(long Id, long Seq, uint Tick, string Text)> Log = new();
    readonly List<(string Text, int Count)> _base = new();
    long _seq, _id;

    /// <summary>Called with each script request; the dashboard names it.</summary>
    public Func<int, int, int, int, string>? DescribeScript;

    /// <summary>Adds a line; a repeat of one of the last few lines only counts up (the
    /// creature asks for the same scripts every update).</summary>
    public void Add(string text)
    {
        for (int k = Log.Count - 1; k >= 0 && k >= Log.Count - 4; k--)
            if (_base[k].Text == text)
            {
                int n = _base[k].Count + 1;
                _base[k] = (text, n);
                Log[k] = (Log[k].Id, ++_seq, Clock(), $"{text} (x{n})");
                return;
            }
        Log.Add((++_id, ++_seq, Clock(), text));
        _base.Add((text, 1));
        if (Log.Count > 500) { Log.RemoveRange(0, Log.Count - 500); _base.RemoveRange(0, _base.Count - 500); }
    }

    public override bool IsPointerAgent(long agent) => agent == Hand;
    public override long GetPointer() => Hand;
    public override int GetCategoryIdOfAgent(long agent) => agent == Hand ? 1 : base.GetCategoryIdOfAgent(agent);

    public override void Aged(Creature c) { base.Aged(c); Add($"aged to stage {c.Life.Stage}"); }
    public override void Died(Creature c) { base.Died(c); Add("died"); }
    public override void FireScript(Creature c, int eventNo) { base.FireScript(c, eventNo); Add($"fired script {eventNo}"); }
    public override void Say(Creature c, string text) { base.Say(c, text); Add($"says \"{text}\""); }
    public override void Shout(Creature c, string text, int a, int b) => Add($"shouts \"{text}\"");
    public override void HearSentence(Creature c, long from, string sentence, int verb, int noun)
    {
        if (sentence.Length > 0) Add($"hears \"{sentence}\" from {from}");
    }

    public override int ExecuteScriptForClassifier(Creature c, int family, int genus, int species, int eventNo)
    {
        Add(DescribeScript?.Invoke(family, genus, species, eventNo) ?? $"script {family} {genus} {species} {eventNo}");
        return base.ExecuteScriptForClassifier(c, family, genus, species, eventNo);
    }
}
