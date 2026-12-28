using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder(CaosVm vm, C2ECaos h)
{
    readonly C2EWorld w = h.W;

    // the order is the registration order: a later registration of the same op wins
    public void Register()
    {
        RegisterParts();
        RegisterAttributes();
        RegisterPray();
        RegisterAgents();
        RegisterRotation();
        RegisterImages();
        RegisterMovement();
        RegisterPhysics();
        RegisterVehicles();
        RegisterGenetics();
        RegisterHistory();
        RegisterDebug();
        RegisterNewCreature();
        RegisterMap();
        RegisterPorts();
        RegisterCreatures();
        RegisterGeometry();
        RegisterBrain();
        RegisterCreatureScripts();
        RegisterSound();
        RegisterCamera();
    }
}
