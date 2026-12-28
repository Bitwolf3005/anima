namespace Anima.Engine;

/// <summary>The engine's settings (DS keeps them as GAME variables named engine_*).</summary>
public interface IEngineSettings
{
    /// <summary>World::GetGameVar: the value, made int 0 when missing.</summary>
    EngineValue Get(string name);
    bool TryGet(string name, out EngineValue v);
    void Set(string name, EngineValue v);
}
