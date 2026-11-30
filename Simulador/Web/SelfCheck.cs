using System.Text;
using Sim.Core;

namespace Sim.Web;

/// <summary>Verificações rápidas (valores calculados à mão) executadas ao vivo pelo painel web.</summary>
public static class SelfCheck
{
    private const string Small =
        "PROCESS 1 ARRIVAL 0 PRIORITY 2\n CPU 5\n IO DISK BLOCKING\n CPU 2\nENDPROCESS\n" +
        "PROCESS 2 ARRIVAL 1 PRIORITY 1\n CPU 3\nENDPROCESS\nPROCESS 3 ARRIVAL 2 PRIORITY 3\n CPU 4\nENDPROCESS\n";

    private static Simulation.Result Go(string pol, int quantum, string w, Action<SimConfig> tweak = null)
    {
        var c = new SimConfig { Workload = "x", Policy = pol, Quantum = quantum, ContextSwitchCost = 0, BlockDeviceTime = 4 };
        tweak?.Invoke(c);
        return Simulation.Run(c, w, "x");
    }

    private static long Faults(string repl, int frames)
    {
        var sb = new StringBuilder("PROCESS 1 ARRIVAL 0 PRIORITY 1 SPACE 1000\n");
        foreach (int p in new[] { 1, 2, 3, 4, 1, 2, 5, 1, 2, 3, 4, 5 }) sb.Append(" MEM ").Append(p * 100).Append('\n');
        sb.Append("ENDPROCESS\n");
        return Go("fcfs", 4, sb.ToString(), c => { c.PageSize = 100; c.Frames = frames; c.Replacement = repl; }).Summary.PageFaults;
    }

    private static void Add(List<object> l, string nome, Func<(bool ok, string detalhe)> f)
    {
        try { var r = f(); l.Add(new { nome, ok = r.ok, detalhe = r.detalhe }); }
        catch (Exception e) { l.Add(new { nome, ok = false, detalhe = e.Message }); }
    }

    public static List<object> RunAll()
    {
        var l = new List<object>();
        Add(l, "FCFS em verify_small: tempo total 14, 3 trocas, retorno médio 10,33", () =>
        {
            var s = Go("fcfs", 4, Small).Summary;
            return (s.Makespan == 14 && s.ContextSwitches == 3 && Math.Abs(s.AvgTurnaround - 31.0 / 3) < 1e-9,
                    $"tempo total={s.Makespan}, trocas={s.ContextSwitches}, retorno={s.AvgTurnaround:F2}");
        });
        Add(l, "RR q=2 em verify_small: tempo total 18, 6 trocas, 4 preempções", () =>
        {
            var s = Go("rr", 2, Small).Summary;
            return (s.Makespan == 18 && s.ContextSwitches == 6 && s.Preemptions == 4,
                    $"tempo total={s.Makespan}, trocas={s.ContextSwitches}, preempções={s.Preemptions}");
        });
        Add(l, "Prioridade preemptiva: o processo prioritário (chega em 4) termina em 7", () =>
        {
            var r = Go("priority-preemptive", 4, "PROCESS 1 ARRIVAL 0 PRIORITY 3\n CPU 10\nENDPROCESS\nPROCESS 2 ARRIVAL 4 PRIORITY 1\n CPU 3\nENDPROCESS\n");
            long f = r.Kernel.Processes[1].FinishTime;
            return (f == 7, $"P2 terminou em {f}");
        });
        Add(l, "Belady com FIFO: 3 molduras = 9 faltas, 4 molduras = 10 (anomalia)", () =>
        {
            long a = Faults("fifo", 3), b = Faults("fifo", 4);
            return (a == 9 && b == 10, $"3 molduras={a}, 4 molduras={b}");
        });
        Add(l, "LRU: 3 molduras = 10 faltas, 4 molduras = 8 (sem anomalia)", () =>
        {
            long a = Faults("lru", 3), b = Faults("lru", 4);
            return (a == 10 && b == 8, $"3 molduras={a}, 4 molduras={b}");
        });
        Add(l, "Determinismo: duas execuções iguais geram o mesmo log e as mesmas métricas", () =>
        {
            var a = Go("rr", 2, Small, c => c.ContextSwitchCost = 1);
            var b = Go("rr", 2, Small, c => c.ContextSwitchCost = 1);
            return (a.Summary.Text == b.Summary.Text && a.Logger.Lines.SequenceEqual(b.Logger.Lines), "log e métricas idênticos");
        });
        return l;
    }
}
