
namespace Anima.C2E.Files;

/// <summary>The game's files the engine reads: sprite images, the catalogue, genome files (the engine's <see cref="GameFiles"/>).</summary>
public interface IGameFiles
{
    SpriteFile.Frame[] Sprite(string name);
    Dictionary<string, List<string>>? Catalogue { get; }
    /// <summary>The game's main folder (Docking Station).</summary>
    string InstallDir { get; }
    /// <summary>GenomeStore::FileExists @00426A90: a .gen file of that moniker in a genetics folder.</summary>
    bool GenomeFileExists(string moniker);
    /// <summary>The moniker's .gen file goes to the attic when the world is saved.</summary>
    void MarkGenomeForAttic(string moniker);
    /// <summary>A new genome's .gen file in the world's genetics folder.</summary>
    void WriteGenome(string moniker, byte[] genome);
}
