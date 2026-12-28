namespace Anima.Host;

/// <summary>The host's own output policy, with DS's values as defaults. The audio format the mixer writes is fixed:
/// interleaved stereo signed 16 bit, as DS's primary buffer (SoundManager::RestoreSoundManager @00532B50 sets
/// 2 channels, 16 bit, 22050 Hz). Samples are resampled by Mixer, so the rate itself can change.</summary>
sealed class HostSettings
{
    /// <summary>DS's full screen is an 800x600 display mode (DisplayEngine::DoChangeScreenMode @00474390); ours keeps
    /// the desktop's mode and scales that picture to it. Also the picture size before a main camera exists.</summary>
    public const int FullScreenW = 800, FullScreenH = 600;

    /// <summary>Output rate in Hz (DS: 22050, its primary buffer).</summary>
    public int AudioRate { get; init; } = 22050;
    /// <summary>Stereo frames mixed per pass.</summary>
    public int AudioBlock { get; init; } = 512;
    /// <summary>How much sound to keep queued, in ms (Present comes every 50 ms at DS's frame rate).</summary>
    public int AudioQueueMs { get; init; } = 150;
    /// <summary>The window thread's sleep between passes, in ms.</summary>
    public int PassDelayMs { get; init; } = 10;
    /// <summary>The window title; the tick and "paused" follow it.</summary>
    public string Title { get; init; } = "Creatures host";

    /// <summary>The queue target in bytes (stereo S16: 4 bytes a frame).</summary>
    public int AudioQueueBytes => AudioRate * 4 * AudioQueueMs / 1000;
}
