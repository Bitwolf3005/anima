using Anima.C2E.Life.Faculties;

namespace Anima.C2E.World;

/// <summary>The creatures' side of World::TaskMusic (Engine/Presentation/TaskMusic.cs): MusicFaculty's mood, threat
/// and hatching tests, read over the creatures on screen.</summary>
public sealed partial class C2EWorld
{
    /// <summary>MusicFaculty::Mood's drive weights (@005E3424, drives 0..13).</summary>
    static readonly int[] MoodWeights = { -4, -1, -1, -1, -1, -1, -1, 0, -1, -1, -2, 0, -1, 4 };

    /// <summary>AgentManager::CalculateMoodAndThreat @004A0F20: over the creatures on screen (Visibility), selectable
    /// by the user and not hatching: the mean mood and threat (0 with none) and the lowest health (ATP × 255, 255 with
    /// none).</summary>
    internal partial (float mood, float threat, int health) MoodAndThreat()
    {
        float mood = 0, threat = 0;
        int count = 0, health = 0xff;
        foreach (var (id, c) in Creatures)
        {
            if (Get(id) is not { Garbage: false } a || !Visible(a) || !SelectableByUser(a)) continue;
            // MusicFaculty::Hatching @004415B0: dreaming and not yet born
            if (c.Life.State == LifeState.Dreaming && !c.Life.Born) continue;
            mood += MoodOf(c);
            threat += (float)c.GetDriveLevel(10);   // MusicFaculty::Threat @004416A0: fear
            count++;
            health = System.Math.Min(health, (int)System.Math.Round((float)c.GetChemical(4) * 255.0));
        }
        if (count != 0) { mood /= count; threat /= count; }
        return (mood, threat, health);
    }

    /// <summary>MusicFaculty::Mood @004415E0: the weighted drives, scaled to 1 (best) .. 0; 0 when dead.</summary>
    static float MoodOf(Anima.C2E.Life.Creature c)
    {
        if (c.Life.State == LifeState.Dead) return 0;
        int sum = 0, min = 0, max = 0;
        for (int i = 0; i < MoodWeights.Length; i++)
        {
            int w = MoodWeights[i];
            sum += (int)((double)(float)c.GetDriveLevel(i) * w * -256.0);
            if (w > 0) min -= 255 * w; else max -= 255 * w;
        }
        return (float)(1.0 - (double)(sum - min) / (max - min));
    }
}
