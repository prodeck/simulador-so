using System.Collections.Specialized;
using System.Net;
using System.Text;
using System.Text.Json;
using Sim.Core;
using Sim.Workload;

namespace Sim.Web;

/// <summary>Servidor local (HttpListener, sem pacotes): roda simulações e testes sob demanda para o painel web.</summary>
public static class Server
{
    private const string Dir = "workloads";

    public static void Run(int port, TextWriter output)
    {
        string url = $"http://localhost:{port}/";
        var l = new HttpListener();
        l.Prefixes.Add(url);
        l.Start();
        output.WriteLine($"Painel ao vivo em {url}  (Ctrl+C para encerrar; execute a partir da raiz do repositório)");
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        while (true)
        {
            var ctx = l.GetContext();
            try { Handle(ctx); }
            catch (Exception e) { Send(ctx, 500, JsonSerializer.Serialize(new { error = e.Message })); }
        }
    }

    private static void Send(HttpListenerContext c, int code, string body, string type = "application/json; charset=utf-8")
    {
        byte[] b = Encoding.UTF8.GetBytes(body);
        c.Response.StatusCode = code;
        c.Response.ContentType = type;
        c.Response.ContentLength64 = b.Length;
        c.Response.OutputStream.Write(b, 0, b.Length);
        c.Response.Close();
    }

    private static int I(NameValueCollection q, string k, int d) => int.TryParse(q[k], out int v) ? v : d;

    private static Simulation.Result RunWith(NameValueCollection q, Action<SimConfig> tweak)
    {
        string name = Path.GetFileName(q["workload"] ?? "mixed.txt");
        string file = Path.Combine(Dir, name);
        if (!File.Exists(file)) throw new ConfigException("carga não encontrada: " + name);
        var c = new SimConfig { Workload = name, Policy = (q["policy"] ?? "fcfs").ToLowerInvariant(), Replacement = (q["repl"] ?? "fifo").ToLowerInvariant() };
        c.Quantum = I(q, "quantum", 4); c.ContextSwitchCost = I(q, "cs", 1); c.Frames = I(q, "frames", 8);
        c.PageSize = I(q, "page", 256); c.BlockDeviceTime = I(q, "block", 6); c.CharDeviceTime = I(q, "char", 2);
        c.PageFaultTime = I(q, "fault", 5);
        tweak?.Invoke(c);
        return Simulation.Run(c, File.ReadAllText(file), name);
    }

    private static object Pack(string nome, MetricsManager.Summary s) => new
    {
        nome, makespan = s.Makespan, retorno = s.AvgTurnaround, espera = s.AvgWaiting, resposta = s.AvgResponse,
        cpu = s.CpuUtilization * 100, sobrecarga = s.OverheadFraction * 100, trocas = s.ContextSwitches,
        preempcoes = s.Preemptions, throughput = s.Throughput, faltas = s.PageFaults
    };

    private static void Handle(HttpListenerContext c)
    {
        var q = c.Request.QueryString;
        try
        {
            switch (c.Request.Url.AbsolutePath)
            {
                case "/":
                    Send(c, 200, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html")), "text/html; charset=utf-8");
                    return;
                case "/api/workloads":
                    Send(c, 200, JsonSerializer.Serialize(Directory.GetFiles(Dir, "*.txt").Select(Path.GetFileName).OrderBy(x => x).ToList()));
                    return;
                case "/api/run":
                {
                    var r = RunWith(q, null);
                    Send(c, 200, JsonSerializer.Serialize(new { text = string.Join("\n", r.Logger.Lines) + "\n\n" + r.Summary.Text }));
                    return;
                }
                case "/api/compare":
                {
                    var list = new List<object>();
                    foreach (string pol in new[] { "fcfs", "rr", "priority", "priority-preemptive" })
                        list.Add(Pack(pol, RunWith(q, cfg => cfg.Policy = pol).Summary));
                    Send(c, 200, JsonSerializer.Serialize(list));
                    return;
                }
                case "/api/quantum":
                {
                    var list = new List<object>();
                    foreach (int n in new[] { 1, 2, 4, 8, 16, 32 })
                        list.Add(Pack("q=" + n, RunWith(q, cfg => { cfg.Policy = "rr"; cfg.Quantum = n; }).Summary));
                    Send(c, 200, JsonSerializer.Serialize(list));
                    return;
                }
                case "/api/checks":
                    Send(c, 200, JsonSerializer.Serialize(SelfCheck.RunAll()));
                    return;
                default:
                    Send(c, 404, JsonSerializer.Serialize(new { error = "não encontrado" }));
                    return;
            }
        }
        catch (Exception e) when (e is ConfigException || e is WorkloadException || e is SimulationException)
        {
            Send(c, 400, JsonSerializer.Serialize(new { error = e.Message }));
        }
    }
}
