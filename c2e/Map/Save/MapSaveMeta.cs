namespace Anima.C2E.Map;

/// <summary>A saved metaroom's MetaRoom +0x20 / +0x24 (the width and height as float bits), music, backgrounds and rooms.</summary>
public sealed record MapSaveMeta(int X20, int X24, string Music, string[] Backgrounds, int[] Rooms);
