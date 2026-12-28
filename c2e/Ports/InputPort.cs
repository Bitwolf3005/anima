namespace Anima.C2E.Ports;

/// <summary>InputPort (0x3C bytes): +0x30 message number, +0x34 countdown (Signal sets 200, HandleConnections takes 20 off per
/// tick down to 0), +0x38 the OutputPort it listens to.</summary>
public sealed class InputPort : Port
{
    public int Message;
    public int Countdown;
    public OutputPort? From;

    /// <summary>InputPort::ConnectToOutputPort @004A76E0: disconnects first, then is appended to the output's listener list.</summary>
    public void Connect(OutputPort o)
    {
        Disconnect();
        From = o;
        o.Listeners.Add(this);
    }

    /// <summary>InputPort::DisconnectFromOutputPort @004A7750.</summary>
    public void Disconnect()
    {
        if (From == null) return;
        From.Listeners.Remove(this);
        From = null;
    }
}
