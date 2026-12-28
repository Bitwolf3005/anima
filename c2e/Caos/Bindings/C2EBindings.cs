using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

/// <summary>The CAOS ops over the terrarium world, one file per category in this folder.</summary>
static class C2EBindings
{
    /// <summary>The built-in ops, then those of the world's own layers (<see cref="ICaosLayer"/>; the C2E layer:
    /// PRAY EXPO/IMPO).</summary>
    public static void Register(CaosVm vm, C2ECaos h)
    {
        new Binder(vm, h).Register();
        foreach (var l in h.W.Layers.OfType<ICaosLayer>()) l.Register(vm, h);
    }
}
