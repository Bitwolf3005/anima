namespace Anima.C2E.Map;

public sealed partial class WorldMap
{
    /// <summary>The movement view of a <see cref="MapBuilder"/>: indexes <see cref="Rooms"/>, which
    /// <see cref="MapEditor.Sync"/> took from the same builder (the builder's own rooms), keyed by map id, plus a copy of
    /// the builder's grid. Call again after the builder changes.</summary>
    public void Index(MapBuilder mb)
    {
        (Width, Height, Cell, Gw, Gh, HasDoorLists) = (mb.Width, mb.Height, mb.Cell, mb.Gw, mb.Gh, true);
        KeyRooms();
        Grid = mb.Grid.Select(g => g.ToList()).ToArray();
    }
}
