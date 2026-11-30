using System.Text;
using Sim.Core;
using Sim.Experiments;
using Sim.Workload;

namespace Sim;

/// <summary>
/// Interface de linha de comando.
///   run         --workload arquivo|gen:tipo:N [opções]       executa uma simulação
///   generate    --type cpu|io|mixed --processes N --seed S   gera uma carga reprodutível
///   experiments [arquivo.md]                                 reproduz os experimentos do relatório
/// Códigos de saída: 0 = ok, 1 = falha na simulação, 2 = parâmetro ou carga inválidos.
/// </summary>
public static class Program
{
    private const string Usage =
@"Uso:
  dotnet run --project Simulador -- run --workload <arquivo | gen:cpu|io|mixed:N> [opções]
  dotnet run --project Simulador -- generate --type cpu|io|mixed --processes N [--seed S] [--out arquivo]
  dotnet run --project Simulador -- experiments [docs/experimentos.md]
  dotnet run --project Simulador -- serve [porta]        painel web ao vivo (http://localhost:5000)

Opções do comando run (valores padrão entre parênteses):
  --policy fcfs|rr|priority|priority-preemptive   política de escalonamento (fcfs)
  --quantum N            quantum do Round Robin (4)
  --cs-cost N            custo da troca de contexto (1)
  --page-size N          tamanho da página em bytes (256)
  --frames N             número de molduras (8)
  --replacement fifo|lru substituição de páginas (fifo)
  --block-time N         tempo de serviço do dispositivo de bloco DISK, por bloco (6)
  --char-time N          tempo de serviço do dispositivo de caractere TTY (2)
  --fault-time N         tempo de atendimento de uma falta de página (5)
  --disk-blocks N        blocos do disco simulado (256)
  --block-size N         bytes por bloco do disco simulado (512)
  --seed N               semente (registrada no log; usada em gen:...) (42)
  --max-time N           limite de tempo simulado (proteção) (5000000)
  --log-file arquivo     grava log + métricas em arquivo
  --no-log               não imprime o log na tela (só as métricas)
  --help                 mostra esta ajuda";

    public static int Main(string[] args)
    {
        var utf8 = new UTF8Encoding(false);
        var stdout = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true };
        var stderr = new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true };
        return Run(args, stdout, stderr);
    }

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        try
        {
            if (args.Length == 0 || args[0] == "--help" || args[0] == "-h" || args[0] == "help")
            {
                output.WriteLine(Usage);
                return args.Length == 0 ? 2 : 0;
            }
            switch (args[0])
            {
                case "generate": return Generate(args, output);
                case "run": return RunSimulation(args, output);
                case "experiments":
                    ExperimentRunner.Execute(args.Length > 1 ? args[1] : null, output);
                    return 0;
                case "serve":
                    Sim.Web.Server.Run(args.Length > 1 && int.TryParse(args[1], out int port) ? port : 5000, output);
                    return 0;
                default:
                    throw new ConfigException($"comando desconhecido: '{args[0]}' (use run, generate, experiments ou serve)");
            }
        }
        catch (Exception e) when (e is ConfigException || e is WorkloadException)
        {
            error.WriteLine("Erro: " + e.Message);
            error.WriteLine("(use --help para ver as opções)");
            return 2;
        }
        catch (SimulationException e)
        {
            error.WriteLine("Falha na simulação: " + e.Message);
            return 1;
        }
        catch (IOException e)
        {
            error.WriteLine("Erro de E/S: " + e.Message);
            return 2;
        }
    }

    private static Dictionary<string, string> Options(string[] args, ISet<string> flags)
    {
        var m = new Dictionary<string, string>();
        for (int i = 1; i < args.Length; i++)
        {
            string a = args[i];
            if (!a.StartsWith("--")) throw new ConfigException($"argumento inesperado: '{a}'");
            string key = a.Substring(2);
            if (flags.Contains(key)) { m[key] = "true"; continue; }
            if (i + 1 >= args.Length) throw new ConfigException($"falta o valor de {a}");
            m[key] = args[++i];
        }
        return m;
    }

    private static long Num(string key, string v)
    {
        if (!long.TryParse(v, out long n)) throw new ConfigException($"--{key} deve ser um número inteiro (recebido '{v}')");
        return n;
    }

    private static int IntNum(string key, string v)
    {
        long n = Num(key, v);
        if (n > int.MaxValue || n < int.MinValue) throw new ConfigException($"--{key} fora do intervalo permitido");
        return (int)n;
    }

    public static SimConfig ParseConfig(string[] args)
    {
        var o = Options(args, new HashSet<string> { "no-log" });
        var c = new SimConfig();
        foreach (var kv in o)
        {
            string k = kv.Key, v = kv.Value;
            switch (k)
            {
                case "workload": c.Workload = v; break;
                case "policy": c.Policy = v.ToLowerInvariant(); break;
                case "quantum": c.Quantum = IntNum(k, v); break;
                case "cs-cost": c.ContextSwitchCost = IntNum(k, v); break;
                case "page-size": c.PageSize = IntNum(k, v); break;
                case "frames": c.Frames = IntNum(k, v); break;
                case "replacement": c.Replacement = v.ToLowerInvariant(); break;
                case "block-time": c.BlockDeviceTime = IntNum(k, v); break;
                case "char-time": c.CharDeviceTime = IntNum(k, v); break;
                case "fault-time": c.PageFaultTime = IntNum(k, v); break;
                case "disk-blocks": c.DiskBlocks = IntNum(k, v); break;
                case "block-size": c.BlockSize = IntNum(k, v); break;
                case "seed": c.Seed = Num(k, v); break;
                case "max-time": c.MaxTime = Num(k, v); break;
                case "log-file": c.LogFile = v; break;
                case "no-log": c.PrintLog = false; break;
                default: throw new ConfigException("opção desconhecida: --" + k);
            }
        }
        c.Validate();
        return c;
    }

    private static int RunSimulation(string[] args, TextWriter output)
    {
        SimConfig cfg = ParseConfig(args);

        string text, source;
        if (cfg.Workload.StartsWith("gen:"))
        {
            string[] p = cfg.Workload.Split(':');
            if (p.Length != 3) throw new ConfigException("use --workload gen:<cpu|io|mixed>:<N>");
            int n = IntNum("workload (N)", p[2]);
            text = WorkloadGenerator.Generate(p[1], n, cfg.Seed);
            source = $"{cfg.Workload}(seed={cfg.Seed})";
        }
        else
        {
            if (!File.Exists(cfg.Workload)) throw new ConfigException("arquivo de carga não encontrado ou ilegível: " + cfg.Workload);
            text = File.ReadAllText(cfg.Workload, Encoding.UTF8);
            source = cfg.Workload;
        }

        Simulation.Result r = Simulation.Run(cfg, text, source);

        if (cfg.PrintLog)
        {
            r.Logger.WriteTo(output);
            output.WriteLine();
        }
        output.Write(r.Summary.Text);
        if (cfg.LogFile != null)
        {
            r.Logger.WriteToFile(cfg.LogFile, "\n" + r.Summary.Text);
            output.WriteLine($"\n(log e métricas gravados em {cfg.LogFile})");
        }
        return 0;
    }

    private static int Generate(string[] args, TextWriter output)
    {
        var o = Options(args, new HashSet<string>());
        foreach (string k in o.Keys)
        {
            if (k != "type" && k != "processes" && k != "seed" && k != "out")
                throw new ConfigException("opção desconhecida para generate: --" + k);
        }
        string type = o.GetValueOrDefault("type", "mixed");
        int n = IntNum("processes", o.GetValueOrDefault("processes", "6"));
        long seed = Num("seed", o.GetValueOrDefault("seed", "42"));
        string text = WorkloadGenerator.Generate(type, n, seed);
        if (o.TryGetValue("out", out string outFile))
        {
            File.WriteAllText(outFile, text, new UTF8Encoding(false));
            output.WriteLine("carga gravada em " + outFile);
        }
        else
        {
            output.Write(text);
        }
        return 0;
    }
}
