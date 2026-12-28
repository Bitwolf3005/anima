namespace Anima.Host;

/// <summary>One thing to draw, in world coordinates: a gallery frame with its top-left at X, Y, or (no sprite) a box.</summary>
readonly record struct Item(int Plane, string? Sprite, int Frame, int X, int Y, int W = 0, int H = 0, uint Colour = 0,
                    Tint? Tint = null, bool Flip = false, Picture? Own = null, int Alpha = 0, DrawnLine? Line = null,
                    CameraView? View = null, bool Shy = false);
