namespace Anima.Engine;

/// <summary>
/// A hosted world's requests to the program around it, handled between ticks: save, quit, load another
/// world, tick at another rate. How they are carried out is the world model's business (C2E: App::UpdateApp).
/// </summary>
public interface IWorldRequests
{
    /// <summary>The current world; a <see cref="WorldRequest.Loaded"/> replaces it.</summary>
    IWorld World { get; }
    /// <summary>The rate the world asks for, in ticks per second.</summary>
    double TicksPerSecond { get; }
    /// <summary>Carry out what is pending and say what is left for the caller.</summary>
    WorldRequest Handle();
}
