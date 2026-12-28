namespace Anima.C2E.World;

/// <summary>engine-netbabel.dll's state (NET: ops). Offline: nothing is delivered; not saved.</summary>
public sealed class NetState(C2EWorld w)
{
    /// <summary>engine-netbabel.dll's static myHearingMap (NET: HEAR): channel → the agents listening. Offline nothing is
    /// delivered to them; not saved (a DLL static).</summary>
    public readonly Dictionary<string, HashSet<long>> Hearing = [];
    /// <summary>engine-netbabel.dll's static myWhoseWantedMap (NET: WHON/WHOF/WHOZ): user id → the agents that asked about
    /// the user. Not saved (a DLL static).</summary>
    public readonly Dictionary<string, HashSet<long>> WhoseWanted = [];
    /// <summary>NET: PASS nickname and password (NetHandlers' statics; the engine saves the nickname with the world, ours doesn't yet).</summary>
    public string Nickname = "", Password = "";
    /// <summary>ExecuteScriptOnAgent with FROM null (NET: WHON's answer script).</summary>
    public void AgentEvent(Agent a, int ev, EngineValue p1, EngineValue p2) => w.AgentEvent(a, ev, null, p1, p2);
}
