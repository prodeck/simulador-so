using System.Globalization;
using System.Text;
using Sim.Core;

namespace Sim.Experiments;

/// <summary>
/// Reproduz os experimentos do relatório. Em cada comparação só o parâmetro estudado varia.
/// Uso: dotnet run --project Simulador -- experiments docs/experimentos.md
/// </summary>
public static class ExperimentRunner
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly StringBuilder Out = new();

    private static string Load(string name) => File.ReadAllText(Path.Combine("workloads", name), Encoding.UTF8);

    private static MetricsManager.Summary Run(string workload, Action<SimConfig> tweak)
    {
        var c = new SimConfig { Workload = workload, Seed = 42 };
        tweak(c);
        return Simulation.Run(c, Load(workload), workload).Summary;
    }

    private static void Line(string s) => Out.Append(s).Append('\n');
    private static string F(double v) => v.ToString("F2", Inv);
    private static string P(double v) => (v * 100).ToString("F1", Inv) + "%";

    private static void SchedHeader()
    {
        Line("| Configuração | Retorno médio | Espera média | Resposta média | Utilização CPU | Sobrecarga | Trocas | Preempções | Throughput |");
        Line("|---|---|---|---|---|---|---|---|---|");
    }

    private static void SchedRow(string name, MetricsManager.Summary s)
    {
        Line($"| {name} | {F(s.AvgTurnaround)} | {F(s.AvgWaiting)} | {F(s.AvgResponse)} | {P(s.CpuUtilization)} | {P(s.OverheadFraction)} | {s.ContextSwitches} | {s.Preemptions} | {s.Throughput.ToString("F4", Inv)} |");
    }

    public static void Execute(string outFile, TextWriter output)
    {
        Out.Clear();
        Line("# Resultados dos experimentos");
        Line("");
        Line("Gerado por `ExperimentRunner` (clock lógico, semente 42, execução determinística).");
        Line("");

        foreach (string w in new[] { "cpu_bound.txt", "mixed.txt" })
        {
            Line($"## Experimento 1 — FCFS × Round Robin × Prioridades (`{w}`)");
            Line("");
            Line("Constantes: custo de troca de contexto = 1, 8 molduras, página de 256 bytes, disco = 6, terminal = 2. Variável: política.");
            Line("");
            SchedHeader();
            SchedRow("FCFS", Run(w, c => c.Policy = "fcfs"));
            SchedRow("RR (q=4)", Run(w, c => { c.Policy = "rr"; c.Quantum = 4; }));
            SchedRow("Prioridades não preemptiva", Run(w, c => c.Policy = "priority"));
            SchedRow("Prioridades preemptiva", Run(w, c => c.Policy = "priority-preemptive"));
            Line("");
        }

        const string w2 = "cpu_bound.txt";
        Line($"## Experimento 2 — efeito do quantum no Round Robin (`{w2}`)");
        Line("");
        Line("Constantes: custo de troca de contexto = 1, demais parâmetros padrão. Variável: quantum.");
        Line("");
        SchedHeader();
        SchedRow("FCFS (referência)", Run(w2, c => c.Policy = "fcfs"));
        foreach (int q in new[] { 1, 2, 4, 8, 16, 32 })
            SchedRow($"RR q={q}", Run(w2, c => { c.Policy = "rr"; c.Quantum = q; }));
        Line("");
        Line("Mesma comparação com custo de troca de contexto = 0 (isola o efeito do quantum sobre a ordem de execução):");
        Line("");
        SchedHeader();
        foreach (int q in new[] { 1, 4, 16 })
            SchedRow($"RR q={q}, custo 0", Run(w2, c => { c.Policy = "rr"; c.Quantum = q; c.ContextSwitchCost = 0; }));
        Line("");

        Line("## Experimento 3a — memória: FIFO × LRU e número de molduras (`memory_belady.txt`)");
        Line("");
        Line("Constantes: página de 100 bytes, tempo de atendimento de falta = 5, 12 referências (1,2,3,4,1,2,5,1,2,3,4,5). Variáveis: molduras e política.");
        Line("");
        Line("| Molduras | FIFO faltas | FIFO taxa | LRU faltas | LRU taxa | Tempo total FIFO | Tempo total LRU |");
        Line("|---|---|---|---|---|---|---|");
        for (int fr = 1; fr <= 6; fr++)
        {
            int frames = fr;
            var a = Run("memory_belady.txt", c => { c.PageSize = 100; c.Frames = frames; c.Replacement = "fifo"; });
            var b = Run("memory_belady.txt", c => { c.PageSize = 100; c.Frames = frames; c.Replacement = "lru"; });
            Line($"| {fr} | {a.PageFaults} | {P(a.PageFaultRate)} | {b.PageFaults} | {P(b.PageFaultRate)} | {a.Makespan} | {b.Makespan} |");
        }
        Line("");

        Line("## Experimento 3b — memória com várias threads (`mixed.txt`, RR q=4)");
        Line("");
        Line("| Molduras | Faltas FIFO | Substituições FIFO | Faltas LRU | Substituições LRU | Makespan FIFO | Makespan LRU |");
        Line("|---|---|---|---|---|---|---|");
        foreach (int fr in new[] { 2, 3, 4, 6, 8 })
        {
            var a = Run("mixed.txt", c => { c.Policy = "rr"; c.Quantum = 4; c.Frames = fr; c.Replacement = "fifo"; });
            var b = Run("mixed.txt", c => { c.Policy = "rr"; c.Quantum = 4; c.Frames = fr; c.Replacement = "lru"; });
            Line($"| {fr} | {a.PageFaults} | {a.Replacements} | {b.PageFaults} | {b.Replacements} | {a.Makespan} | {b.Makespan} |");
        }
        Line("");

        Line("## Experimento 3c — entrada e saída: tempo de serviço do disco (`io_bound.txt`)");
        Line("");
        Line("Constantes: custo de troca = 1, terminal = 2. Variáveis: tempo do disco e política (FCFS × RR q=4).");
        Line("");
        Line("| Tempo do disco | Política | Utilização CPU | Utilização DISK | Utilização TTY | Makespan | Retorno médio |");
        Line("|---|---|---|---|---|---|---|");
        foreach (int bt in new[] { 2, 6, 12 })
        {
            foreach (string pol in new[] { "fcfs", "rr" })
            {
                var s = Run("io_bound.txt", c => { c.Policy = pol; c.Quantum = 4; c.BlockDeviceTime = bt; });
                Line($"| {bt} | {pol} | {P(s.CpuUtilization)} | {P(s.DeviceUtilization["DISK"])} | {P(s.DeviceUtilization["TTY"])} | {s.Makespan} | {F(s.AvgTurnaround)} |");
            }
        }
        Line("");

        output.Write(Out.ToString());
        if (outFile != null) File.WriteAllText(outFile, Out.ToString(), new UTF8Encoding(false));
    }
}
