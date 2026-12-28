namespace Anima.C2E.Caos;

/// <summary>RuntimeErrorDialog @00560D60: its text (the catalogue tag runtime_error), buttons and answer. The host
/// only shows the box (show: title, message, buttons -> the chosen id); the "Move camera to agent" check box is a
/// sixth button that toggles.</summary>
static class RunErrorDialog
{
    public static RunErrorChoice Ask(CaosWorld world, ICaosScripted agent, MacroScript? script, CaosRunError error,
        Func<string, string, (int Id, string Label)[], int> show)
    {
        var tag = world.Catalogue?.GetValueOrDefault("runtime_error");
        string Text(int i, string otherwise) => tag != null && i < tag.Count ? tag[i] : otherwise;

        // approx: DS's text also has the agent's catalogue name, the source around the failed command and a footer
        string message = $"{Text(4, "Runtime error in agent ")}{agent.Family} {agent.Genus} {agent.Species}  {Text(5, "unique id")} {agent.Unid}\n" +
                         (script == null ? "" : $"{Text(7, "script")} {script.Family} {script.Genus} {script.Species} {script.Event}\n") +
                         error.Message;

        // buttons 1..5 are RunErrorChoice; 6 stands in for the dialog's "Move camera to agent" check box
        const int Camera = 6;
        (int Id, string Label)[] buttons =
        {
            (1, Text(0, "Ignore")), (2, Text(1, "Freeze Agent")), (3, Text(2, "Kill Agent")),
            (4, Text(6, "Pause Game")), (5, Text(8, "Stop Script")), (Camera, Text(3, "Move camera to agent")),
        };
        bool camera = false;
        while (true)
        {
            int id = show(Text(4, "Runtime error").Trim(), message, buttons);
            if (id != Camera) { if (camera) agent.MoveCameraHere(); return id is >= 1 and <= 5 ? (RunErrorChoice)id : RunErrorChoice.StopScript; }
            camera = !camera;
            buttons[^1].Label = (camera ? "[x] " : "") + Text(3, "Move camera to agent").Replace("&", "");
        }
    }
}
