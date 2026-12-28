namespace Anima.C2E.Files;

/// <summary>No Docking Station install was given or found (see <see cref="GameInstall.Default"/>).</summary>
public sealed class NoInstallException() : InvalidOperationException(
    "No Docking Station install found. Pass --game <folder>, set " + GameInstall.EnvVar
    + ", or start in the install folder (the one holding machine.cfg). Use a copy of the install: runs write to its worlds.");
