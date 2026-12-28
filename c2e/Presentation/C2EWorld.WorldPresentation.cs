namespace Anima.C2E.World;

/// <summary>The world's presentation parts: lines, sounds, voices, music, and what the front end gives it. Kept in
/// Presentation/ so the world layer does not name a presentation class.</summary>
public sealed partial class C2EWorld
{
    /// <summary>The lines LINE and the highlight box draw on agents' images (<see cref="AgentLines"/>).</summary>
    public AgentLines Lines => _lines ??= new(this);
    AgentLines? _lines;

    /// <summary>The agents' sounds (<see cref="AgentSounds"/>).</summary>
    public AgentSounds Sounds => _sounds ??= new(this);
    AgentSounds? _sounds;

    /// <summary>The agents' voices and speech (<see cref="Engine.Voices"/>).</summary>
    public Voices Voices => _voices ??= new(this);
    Voices? _voices;

    /// <summary>What the MusicManager is told (<see cref="MusicState"/>).</summary>
    public MusicState MusicState => _musicState ??= new(this);
    MusicState? _musicState;

    /// <summary>The front end's bar, given by the session that runs the world (bootstrap loading). Not world state.</summary>
    public ProgressBar? Progress;

    /// <summary>A front end's renderer for SNAP: the world rect (left, top, width, height) as ARGB pixels, given by the
    /// session as <see cref="Progress"/>. Without one no photo is written. Not world state.</summary>
    public Func<int, int, int, int, uint[]>? Photographer;
}
