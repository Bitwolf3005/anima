namespace Anima.C2E.Caos;

public sealed partial class AgentScripts
{
    /// <summary>TICK period and counter, then the machines bottom to top. Errors are not kept.</summary>
    public void Save(BinaryWriter o)
    {
        o.Write(TimerPeriod); o.Write(TimerCount);
        o.Write(stack.Count);
        foreach (var vm in stack) vm.Save(o);
    }

    public void Load(BinaryReader i, Func<int, ICaosAgent?> find)
    {
        TimerPeriod = i.ReadInt32(); TimerCount = i.ReadInt32();
        int n = i.ReadInt32();
        stack.RemoveRange(1, stack.Count - 1);
        while (stack.Count < n) stack.Add(new CaosMachine(World));
        foreach (var vm in stack) vm.Load(i, find);
    }
}
