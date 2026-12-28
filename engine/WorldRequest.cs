namespace Anima.Engine;

/// <summary>What <see cref="IWorldRequests.Handle"/> leaves for the program around the world to do.</summary>
public enum WorldRequest
{
    /// <summary>Nothing (or a save): carry on.</summary>
    None,
    /// <summary>Another world replaced this one (<see cref="IWorldRequests.World"/>).</summary>
    Loaded,
    /// <summary>End normally.</summary>
    Quit,
    /// <summary>End at once, with a failure code.</summary>
    Abort,
}
