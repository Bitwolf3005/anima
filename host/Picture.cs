namespace Anima.Host;

/// <summary>A decoded gallery frame: ARGB, 0 where transparent.</summary>
sealed record Picture(int W, int H, uint[] Argb);
