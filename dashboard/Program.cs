using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Anima.Dashboard;
using Anima.C2E.Life.Faculties;

// A web page to watch and poke a single creature, outside any world.
//
//   dotnet anima/dashboard/bin/Release/net8.0/Anima.Dashboard.dll [options]
//     --game DIR        the Creatures Docking Station install (genome and catalogue from it)
//     --genome FILE     default: <game>/Docking Station/Genetics/norn.bondi.48.gen
//     --sex 1|2         1 male, 2 female (default 2)
//     --seed HEX        the world's random seed (default 2468ACE1)
//     --name NAME       its name, the word that wakes it (default Bondi)
//     --port N          default 5130; the page is http://localhost:N/
//     --verify TICKS    no server: check that watching changes nothing, and exit

string? game = null;   // else ANIMA_GAME or the built-in default
string? genome = null;
int sex = 2, port = 5130, verify = 0;
uint seed = 0x2468ACE1;
string name = "Bondi";
for (int i = 0; i < args.Length; i++)
{
    string Next() => args[++i];
    switch (args[i])
    {
        case "--game": game = Next(); break;
        case "--genome": genome = Next(); break;
        case "--sex": sex = int.Parse(Next()); break;
        case "--seed": seed = uint.Parse(Next(), NumberStyles.HexNumber); break;
        case "--name": name = Next(); break;
        case "--port": port = int.Parse(Next()); break;
        case "--verify": verify = int.Parse(Next()); break;
        default: Console.Error.WriteLine($"unknown option {args[i]}"); return 2;
    }
}
try { game ??= GameInstall.Default; }
catch (NoInstallException e) { Console.Error.WriteLine(e.Message); return 2; }
genome ??= Path.Combine(InstallDirs.For(GameInstall.InstallDir(game))[InstallDirs.Genetics], "norn.bondi.48.gen");
string catalogue = InstallDirs.For(GameInstall.InstallDir(game))[InstallDirs.Catalogue];
var names = new Names(Directory.Exists(catalogue) ? catalogue : null);

if (verify > 0) return Verify.Run(names, genome, sex, seed, name, verify);

var sim = new Sim(names, genome, sex, seed, name);
new Thread(sim.Loop.Loop) { IsBackground = true, Name = "creature" }.Start();

string root = Path.Combine(AppContext.BaseDirectory, "wwwroot");
var listener = new HttpListener();
listener.Prefixes.Add($"http://localhost:{port}/");
listener.Start();
Console.WriteLine($"{Path.GetFileName(genome)} as {name}: http://localhost:{port}/  (Ctrl+C to stop)");

while (true)
{
    var ctx = await listener.GetContextAsync();
    _ = Task.Run(() => Serve(ctx));
}

async Task Serve(HttpListenerContext ctx)
{
    var req = ctx.Request;
    var res = ctx.Response;
    try
    {
        string path = req.Url!.AbsolutePath;
        string body = "";
        if (req.HasEntityBody)
            using (var r = new StreamReader(req.InputStream, Encoding.UTF8)) body = await r.ReadToEndAsync();
        string? json = null;
        switch (path)
        {
            case "/api/info":
                json = await sim.Invoke(sim.Info);
                break;
            case "/api/state":
            {
                var q = req.QueryString;
                long since = long.TryParse(q["since"], out var s) ? s : -1;
                long ev = long.TryParse(q["events"], out var e) ? e : 0;
                long pk = long.TryParse(q["pokes"], out var p) ? p : 0;
                int nv = int.TryParse(q["var"], out var v) && v >= 0 && v < 8 ? v : 0;
                int[] chems = (q["chems"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => int.TryParse(x, out var c) ? c : -1).ToArray();
                json = await sim.Invoke(() => sim.State(since, chems, nv, ev, pk));
                break;
            }
            case "/api/control":
                json = await sim.Invoke(() => Control(JsonDocument.Parse(body).RootElement));
                break;
            case "/api/poke":
                json = await sim.Invoke(() => Poke(JsonDocument.Parse(body).RootElement));
                break;
            default:
            {
                string file = Path.GetFullPath(Path.Combine(root, path == "/" ? "index.html" : path.TrimStart('/')));
                if (!file.StartsWith(root) || !File.Exists(file)) { res.StatusCode = 404; break; }
                res.ContentType = file.EndsWith(".html") ? "text/html; charset=utf-8"
                                : file.EndsWith(".js") ? "text/javascript; charset=utf-8"
                                : file.EndsWith(".css") ? "text/css; charset=utf-8" : "application/octet-stream";
                byte[] data = await File.ReadAllBytesAsync(file);
                res.Headers["Cache-Control"] = "no-store";
                await res.OutputStream.WriteAsync(data);
                break;
            }
        }
        if (json != null)
        {
            res.ContentType = "application/json";
            res.Headers["Cache-Control"] = "no-store";
            await res.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(json));
        }
    }
    catch (Exception e)
    {
        res.StatusCode = 500;
        try { await res.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { error = e.Message }))); }
        catch { }
    }
    finally { try { res.Close(); } catch { } }
}

string Ok() => "{\"ok\":true}";

string Control(JsonElement r)
{
    switch (r.GetProperty("action").GetString())
    {
        case "run": sim.Running = true; break;
        case "pause": sim.Running = false; break;
        case "step":
        {
            sim.Running = false;
            int n = r.TryGetProperty("updates", out var u) ? u.GetInt32() : 1;
            for (int k = 0; k < n; k++) sim.StepUpdate();
            break;
        }
        case "speed": sim.TicksPerSecond = r.GetProperty("ticksPerSecond").GetDouble(); break;
        case "reset": sim.Running = false; sim.Reset(); break;
        default: throw new ArgumentException("unknown action");
    }
    return Ok();
}

string Poke(JsonElement r)
{
    var p = sim.Logged(sim.W.ApplyJson(r, sim.Tick, DashboardWorld.Hand));
    return JsonSerializer.Serialize(new { ok = true, seq = p.Seq });
}
