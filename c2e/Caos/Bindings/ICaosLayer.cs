using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

/// <summary>A world layer that adds CAOS ops: registered after the built-in ones when the world's VM
/// is made. A layer plugged in after that registers itself on the existing VM.</summary>
public interface ICaosLayer
{
    void Register(CaosVm vm, C2ECaos h);
}
