namespace Anima.Host;

/// <summary>What a remote camera looks at, drawn at its item's X, Y at the item's W x H.</summary>
sealed record CameraView(int Left, int Top, int W, int H, string? Background, int BgX, int BgY)
{
    public List<Item> Items = [];
}
