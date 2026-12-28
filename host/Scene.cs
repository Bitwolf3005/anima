using System.Diagnostics;
using Anima.C2E.Caos;
using Anima.Engine;
using SDL;
using static SDL.SDL3;

namespace Anima.Host;

/// <summary>What one picture shows, taken on the world thread.</summary>
sealed record Scene(uint Tick, bool Running, int Left, int Top, int W, int H, string? Background, int BgX, int BgY,
                    int ScreenW, int ScreenH, List<Item> Items);
