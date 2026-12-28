namespace Anima.C2E.Physics;

/// <summary>A creature's collision shape (GetCreaturePoints): the feet A (left) and B (right), and the top's y.</summary>
public readonly record struct CreatureShape((double X, double Y) FootA, (double X, double Y) FootB, double Top);
