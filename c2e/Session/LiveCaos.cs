using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;
using System.Text;
using Anima.C2E.Caos;

namespace Anima.C2E.Session;

/// <summary>
/// The engine's shared-memory CAOS server, so the original CAOS Tool and other clients of DS's server attach
/// to ours: ServerSide::Create @00561450, RequestManager::HandleIncoming @005090B0. Windows only. Requests run on the
/// world thread between ticks. One engine per game name: with DS (or another terrarium) already serving, ours doesn't.
/// </summary>
[SupportedOSPlatform("windows")]
static class LiveCaos
{
    const int Header = 0x18, BufferSize = 0x100000;

    public static void Start(WorldThread worldThread)
    {
        if (worldThread.World.Caos?.World is not { GameName: var game }) return;
        var made = new List<IDisposable>();
        T? Keep<T>(T o, bool isNew) where T : class, IDisposable
        {
            made.Add(o);
            return isNew ? o : null;
        }
        try
        {
            var mutex = Keep(new Mutex(false, game + "_mutex", out bool a), a);
            var request = Keep(new EventWaitHandle(false, EventResetMode.AutoReset, game + "_request", out bool b), b);
            var result = Keep(new EventWaitHandle(false, EventResetMode.AutoReset, game + "_result", out bool c), c);
            var map = Keep(MemoryMappedFile.CreateNew(game + "_mem", Header + BufferSize), true);
            if (mutex != null && request != null && result != null && map != null)
            {
                var view = map.CreateViewAccessor();
                view.WriteArray(0, "c2e@"u8.ToArray(), 0, 4);
                view.Write(4, Environment.ProcessId);
                view.Write(0x10, BufferSize);
                new Thread(() => Serve(worldThread, request, result, view, made)) { IsBackground = true, Name = "live caos" }.Start();
                Console.WriteLine($"live CAOS: serving as \"{game}\"");
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { }
        foreach (var o in made) o.Dispose();
        Console.WriteLine($"live CAOS: \"{game}\" is already served, not starting");
    }

    /// <summary>`alive` holds the kernel objects for as long as the thread runs.</summary>
    static void Serve(WorldThread worldThread, EventWaitHandle request, EventWaitHandle result, MemoryMappedViewAccessor view,
                      List<IDisposable> alive)
    {
        var buffer = new byte[BufferSize];
        while (request.WaitOne())
        {
            view.ReadArray(Header, buffer, 0, BufferSize);
            int length = Array.IndexOf(buffer, (byte)0);
            string text = Encoding.Latin1.GetString(buffer, 0, length < 0 ? BufferSize - 1 : length);
            string reply = "";
            int code = 1;
            try { (code, reply) = worldThread.Invoke(() => Handle(worldThread.World, text)).Result; }
            catch (AggregateException e)
            {   // HandleIncoming's catch blocks @00509CEB, @00509D7A: an empty reply, code 1
                Console.WriteLine($"live CAOS: {e.InnerException}");
            }
            var bytes = Encoding.Latin1.GetBytes(reply);
            int n = Math.Min(bytes.Length, BufferSize - 1);
            view.WriteArray(Header, bytes, 0, n);
            view.Write(Header + n, (byte)0);
            view.Write(8, code);
            view.Write(0xC, n + 1);
            result.Set();
        }
        GC.KeepAlive(alive);
    }

    /// <summary>One request on the world thread: the reply and the result code (0 OK, 1 error).</summary>
    static (int, string) Handle(C2EWorld w, string text)
    {
        var caos = w.Caos!.World;
        // the first line split on spaces and tabs, then one "\r" and one "\n"
        int p = text.AsSpan().IndexOfAny('\r', '\n');
        if (p < 0) p = text.Length;
        string[] words = text[..p].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (p < text.Length && text[p] == '\r') p++;
        if (p < text.Length && text[p] == '\n') p++;
        string source = text[p..];
        string Message(int i) => caos.Catalogue?.GetValueOrDefault("script_error") is { } l && i < l.Count ? l[i] : "";

        try
        {
            if (words is ["execute" or "iscr", ..])
            {
                var m = new CaosMachine(caos);
                string output = m.Inject(source);
                if (m.Error == null) return (0, output);
                // the reply is rewritten from its start; an unknown position leaves the marker out
                return (1, m.Error.Message + (m.ErrorSourceOffset >= 0 ? CosInstaller.FormatErrorPos(m.ErrorSourceOffset, source) : ""));
            }
            if (words is ["scrp", var f, var g, var s, var e, ..])
            {
                byte[] code = caos.Vm.Compiler.Compile(source);
                var script = new MacroScript(Atoi(f), Atoi(g), Atoi(s), Atoi(e), code, source) { AddressMap = caos.Vm.Compiler.AddressMap };
                return caos.Scriptorium.Install(script)
                    ? (0, Message(0))
                    : (1, $"{Message(1)}{script.Family} {script.Genus} {script.Species} {script.Event}{Message(2)}");
            }
            if (words is ["scrp", ..]) return (1, Message(5));
            // any other word: OK and nothing; no word at all: the engine faults into its catch block (live DS)
            return (words.Length > 0 ? 0 : 1, "");
        }
        catch (CaosException x)
        {   // the engine gives the message, a line break and FormatErrorPos
            return (1, x.Message + "\n" + CosInstaller.FormatErrorPos(Math.Clamp(x.SourceOffset, 0, source.Length), source));
        }
    }

    static int Atoi(string s)
    {
        int i = s.Length > 0 && s[0] is '-' or '+' ? 1 : 0;
        while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
        return int.TryParse(s.AsSpan(0, i), out int n) ? n : 0;
    }
}
