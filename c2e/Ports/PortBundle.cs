namespace Anima.C2E.Ports;

/// <summary>Agent +0xAFC PortBundle: two vectors of port pointers, null for an unused index. ZapInputPort/ZapOutputPort
/// @004ADF00/004ADF70 delete the port and trim trailing nulls; Create* @004ADD60/004ADE30 grow with nulls and replace.</summary>
public sealed class PortBundle
{
    public readonly List<InputPort?> Inputs = new();
    public readonly List<OutputPort?> Outputs = new();

    public InputPort? GetInput(int i) => i >= 0 && i < Inputs.Count ? Inputs[i] : null;
    public OutputPort? GetOutput(int i) => i >= 0 && i < Outputs.Count ? Outputs[i] : null;

    public void CreateInput(long owner, int i, string name, string desc, float x, float y, int msg)
    {
        if (i < 0) throw new EngineError(0xF, $"PRT: INEW {i}");
        while (Inputs.Count <= i) Inputs.Add(null);
        Inputs[i]?.Disconnect();                       // ~InputPort
        Inputs[i] = new InputPort { Owner = owner, Name = name, Description = desc, X = x, Y = y, Message = msg };
    }

    public void CreateOutput(long owner, int i, string name, string desc, float x, float y)
    {
        if (i < 0) throw new EngineError(0xF, $"PRT: ONEW {i}");
        while (Outputs.Count <= i) Outputs.Add(null);
        Outputs[i]?.KillAllConnections();              // ~OutputPort
        Outputs[i] = new OutputPort { Owner = owner, Name = name, Description = desc, X = x, Y = y };
    }

    // an index past the end is unchecked in the engine (it reads beyond the vector); here it does nothing
    public void ZapInput(int i)
    {
        if (i < 0 || i >= Inputs.Count) return;
        Inputs[i]?.Disconnect();
        Inputs[i] = null;
        while (Inputs.Count > 0 && Inputs[^1] == null) Inputs.RemoveAt(Inputs.Count - 1);
    }

    public void ZapOutput(int i)
    {
        if (i < 0 || i >= Outputs.Count) return;
        Outputs[i]?.KillAllConnections();
        Outputs[i] = null;
        while (Outputs.Count > 0 && Outputs[^1] == null) Outputs.RemoveAt(Outputs.Count - 1);
    }

    /// <summary>PortBundle::KillAllConnections @004AE2C0 (an agent being destroyed).</summary>
    public void KillAllConnections()
    {
        foreach (var p in Inputs) p?.Disconnect();
        foreach (var p in Outputs) p?.KillAllConnections();
    }
}
