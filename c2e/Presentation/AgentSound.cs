namespace Anima.C2E.Presentation;

/// <summary>The agents' sound effects and controlled sounds (SNDE, SNDQ, SNDC, SNDL, STPC, FADE) against the
/// camera's view. Cut out of <see cref="C2EWorld"/>.</summary>
public sealed class AgentSounds(C2EWorld w)
{
    /// <summary>theSoundManager: set by a host that plays sound, else null.</summary>
    public SoundManager? Manager;

    /// <summary>Agent::SoundLevels @0048E980: the agent's position against the camera's view, as DirectSound's
    /// volume (0 within half a view of the centre's box, -5000 a view further) and pan.</summary>
    (int volume, int pan) SoundLevels(Agent a)
    {
        if (w.Cameras.Rect is not [int l, int t, int r, int b]) return (0, 0);
        int x = (int)Math.Round((float)a.X), y = (int)Math.Round((float)a.Y);
        int vw = r - l, h = b - t;
        int dx = x - (r + l) / 2, dy = y - (b + t) / 2;
        if (vw == 0 || h == 0) return (-5000, 0);
        int pan = Math.Clamp((int)Math.Round((float)(dx * 5000.0 / vw)), -10000, 10000);
        int hw = (int)Math.Round(vw * 0.5f), hh = (int)Math.Round(h * 0.5f);
        dx = Math.Max(0, Math.Abs(dx) - hw);
        dy = Math.Max(0, Math.Abs(dy) - hh);
        return (Math.Max(-5000, dx * -5000 / vw - dy * 5000 / h), pan);
    }

    /// <summary>Agent::SoundEffect @004917A0 (SNDE, SNDQ): only an agent on screen is heard.</summary>
    public void SoundEffect(Agent a, string name, int delay)
    {
        if (Manager == null || !w.Visible(a)) return;
        var (volume, pan) = SoundLevels(a);
        Manager.PlayEffect(name, delay, volume, pan);
    }

    /// <summary>Agent::ControlledSound @00491800 (SNDC, SNDL). Off screen a loop is remembered, to start when the
    /// agent is seen.</summary>
    public void ControlledSound(Agent a, string name, bool loop)
    {
        if (Manager == null) return;
        int slot = -1;
        if (w.Visible(a))
        {
            var (volume, pan) = SoundLevels(a);
            if ((slot = Manager.StartControlled(name, volume, pan, loop)) < 0) return;
        }
        else if (!loop) return;
        if (a.SoundSlot >= 0) Manager.StopControlled(a.SoundSlot, true);
        (a.SoundSlot, a.SoundName, a.SoundLoop) = (slot, name, loop);
    }

    /// <summary>Agent::StopControlledSound @004918D0 (STPC, FADE, Trash).</summary>
    public void StopControlledSound(Agent a, bool fade)
    {
        if (a.SoundSlot >= 0) Manager?.StopControlled(a.SoundSlot, fade);
        (a.SoundSlot, a.SoundName, a.SoundLoop) = (-1, "", false);
    }

    /// <summary>Agent::HandleSound @00490D10, every fifth Agent::Update: follow the agent, drop the channel off
    /// screen, restart a loop seen again.</summary>
    internal void HandleSound(Agent a)
    {
        if (Manager == null || a.SoundName.Length == 0) return;
        if (a.SoundSlot < 0)
        {
            if (!w.Visible(a)) return;
            var (volume, pan) = SoundLevels(a);
            a.SoundSlot = Manager.StartControlled(a.SoundName, volume, pan, a.SoundLoop);
        }
        else if (Manager.Finished(a.SoundSlot))
        {
            Manager.StopControlled(a.SoundSlot, false);
            (a.SoundSlot, a.SoundName) = (-1, "");
        }
        else if (w.Visible(a))
        {
            var (volume, pan) = SoundLevels(a);
            Manager.UpdateControlled(a.SoundSlot, volume, pan);
        }
        else
        {
            Manager.StopControlled(a.SoundSlot, false);
            a.SoundSlot = -1;
            if (!a.SoundLoop) a.SoundName = "";
        }
    }
}
