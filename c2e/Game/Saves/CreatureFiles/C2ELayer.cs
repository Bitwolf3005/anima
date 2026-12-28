using Anima.C2E.Caos;

namespace Anima.C2E.Game;

/// <summary>Plugs the C2E layer into one world: the DS-file ops into its CAOS bindings. Called where
/// DS worlds are made (<see cref="SaveImport"/>, the session's world builder and save loader); a world without it gets
/// no PRAY EXPO/IMPO. Idempotent per world.</summary>
public sealed class C2ELayer : ICaosLayer
{
    static readonly C2ELayer Instance = new();
    C2ELayer() { }

    public static C2EWorld Use(C2EWorld w)
    {
        if (w.Layers.Contains(Instance)) return w;
        w.Layers.Add(Instance);
        if (w.Caos is { } c) CreatureFileBindings.Register(c.Vm, c);   // its VM is already made: add the ops now
        return w;
    }

    void ICaosLayer.Register(CaosVm vm, C2ECaos h) => CreatureFileBindings.Register(vm, h);
}
