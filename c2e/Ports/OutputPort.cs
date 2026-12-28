namespace Anima.C2E.Ports;

/// <summary>OutputPort: +0x34 a list of the InputPorts listening (in the order they connected), +0x38 their count.</summary>
public sealed class OutputPort : Port
{
    public readonly List<InputPort> Listeners = new();

    /// <summary>OutputPort::KillAllConnections @004AAB00: disconnects the first listener until none are left.</summary>
    public void KillAllConnections()
    {
        while (Listeners.Count > 0) Listeners[0].Disconnect();
    }
}
