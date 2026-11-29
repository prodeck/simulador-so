using System.Globalization;
using System.Text;
using Sim.Cpu;
using Sim.Devices;
using Sim.Memory;
using Sim.Processes;

namespace Sim.Core;

/// <summary>
/// Coleta contadores durante a simulação e calcula as métricas ao final.
/// Definições (iguais para todas as políticas):
///  - retorno   = finalização - chegada;
///  - espera    = soma dos intervalos na fila de prontos (da entrada na fila até o despacho);
///  - resposta  = primeira execução de instruções na CPU (após a troca de contexto) - chegada;
///  - utilização da CPU = tempo de carga útil / tempo total; sobrecarga e ociosidade são informadas à parte;
///  - para processos: espera = soma das esperas de suas threads; resposta = menor resposta entre as threads.
/// </summary>
public class MetricsManager
{
    /// <summary>Resultado de uma execução.</summary>
    public class Summary
    {
        public long Makespan, CpuBusy, CpuOverhead, CpuIdle;
        public double CpuUtilization, OverheadFraction, IdleFraction;
        public int ContextSwitches, Preemptions, FinishedProcesses, TotalProcesses, FsErrors;
        public double AvgTurnaround, AvgWaiting, AvgResponse, Throughput;
        public long MemReferences, MemHits, PageFaults, PageLoads, Replacements;
        public double PageFaultRate;
        public Dictionary<string, double> DeviceUtilization = new();
        public Dictionary<string, int> DeviceServed = new();
        public Dictionary<string, long> DeviceBusy = new();
        public string Text;
    }

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly Dictionary<EventType, int> _eventCounts = new();
    private int _preemptions;
    private int _fsErrors;

    public Summary Last { get; private set; }

    public void RecordEvent(Event e) => _eventCounts[e.Type] = _eventCounts.GetValueOrDefault(e.Type) + 1;
    public void RecordPreemption() => _preemptions++;
    public void RecordFsError() => _fsErrors++;
    public int GetEventCount(EventType t) => _eventCounts.GetValueOrDefault(t);

    private static string Pct(double v) => (v * 100.0).ToString("F2", Inv) + "%";
    private static string Num(double v) => v.ToString("F2", Inv);

    public Summary Finish(long makespan, List<Process> procs, IEnumerable<IODevice> devices, MemoryManager mem, CPU cpu)
    {
        var s = new Summary();
        s.Makespan = makespan;
        s.CpuBusy = cpu.BusyTime;
        s.CpuOverhead = cpu.OverheadTime;
        s.CpuIdle = Math.Max(0, makespan - s.CpuBusy - s.CpuOverhead);
        s.CpuUtilization = makespan > 0 ? (double)s.CpuBusy / makespan : 0;
        s.OverheadFraction = makespan > 0 ? (double)s.CpuOverhead / makespan : 0;
        s.IdleFraction = makespan > 0 ? (double)s.CpuIdle / makespan : 0;
        s.ContextSwitches = cpu.ContextSwitches;
        s.Preemptions = _preemptions;
        s.FsErrors = _fsErrors;
        s.TotalProcesses = procs.Count;

        double sumT = 0, sumW = 0, sumR = 0;
        var procTable = new StringBuilder();
        var threadTable = new StringBuilder();
        procTable.Append(string.Format("{0,-5} {1,8} {2,6} {3,8} {4,8} {5,8} {6,9} {7,6}\n",
            "PID", "chegada", "prio", "fim", "retorno", "espera", "resposta", "CPU"));
        threadTable.Append(string.Format("{0,-8} {1,8} {2,8} {3,8} {4,8} {5,9} {6,6}\n",
            "THREAD", "chegada", "fim", "retorno", "espera", "resposta", "CPU"));
        foreach (Process p in procs)
        {
            long wait = 0, cpuT = 0, firstRun = long.MaxValue;
            foreach (SimThread t in p.Threads)
            {
                wait += t.WaitingTime;
                cpuT += t.CpuTime;
                if (t.FirstRunTime >= 0) firstRun = Math.Min(firstRun, t.FirstRunTime);
                threadTable.Append(string.Format("{0,-8} {1,8} {2,8} {3,8} {4,8} {5,9} {6,6}\n",
                    t.Label, p.ArrivalTime, t.FinishTime, t.FinishTime - p.ArrivalTime, t.WaitingTime,
                    t.FirstRunTime < 0 ? -1 : t.FirstRunTime - p.ArrivalTime, t.CpuTime));
            }
            long turnaround = p.FinishTime - p.ArrivalTime;
            long response = firstRun == long.MaxValue ? 0 : firstRun - p.ArrivalTime;
            if (p.FinishTime >= 0) s.FinishedProcesses++;
            sumT += turnaround; sumW += wait; sumR += response;
            procTable.Append(string.Format("{0,-5} {1,8} {2,6} {3,8} {4,8} {5,8} {6,9} {7,6}\n",
                p.Label, p.ArrivalTime, p.Priority, p.FinishTime, turnaround, wait, response, cpuT));
        }
        int n = Math.Max(1, procs.Count);
        s.AvgTurnaround = sumT / n;
        s.AvgWaiting = sumW / n;
        s.AvgResponse = sumR / n;
        s.Throughput = makespan > 0 ? (double)s.FinishedProcesses / makespan : 0;

        s.MemReferences = mem.References;
        s.MemHits = mem.Hits;
        s.PageFaults = mem.Faults;
        s.PageLoads = mem.Loads;
        s.Replacements = mem.Replacements;
        s.PageFaultRate = s.MemReferences > 0 ? (double)s.PageFaults / s.MemReferences : 0;

        foreach (IODevice d in devices)
        {
            s.DeviceBusy[d.DeviceId] = d.BusyTime;
            s.DeviceServed[d.DeviceId] = d.CompletedCount;
            s.DeviceUtilization[d.DeviceId] = makespan > 0 ? (double)d.BusyTime / makespan : 0;
        }

        var sb = new StringBuilder();
        sb.Append("===== MÉTRICAS =====\n");
        sb.Append($"Tempo total simulado (makespan): {s.Makespan}\n");
        sb.Append($"CPU: útil={s.CpuBusy} ({Pct(s.CpuUtilization)}) | sobrecarga de troca de contexto={s.CpuOverhead} ({Pct(s.OverheadFraction)}) | ociosa={s.CpuIdle} ({Pct(s.IdleFraction)})\n");
        sb.Append($"Trocas de contexto: {s.ContextSwitches} (tempo total de sobrecarga = {s.CpuOverhead}) | Preempções: {s.Preemptions}\n");
        sb.Append($"Throughput: {s.Throughput.ToString("F4", Inv)} processos/unidade ({s.FinishedProcesses} processos em {s.Makespan})\n");
        sb.Append($"Médias por processo: retorno={Num(s.AvgTurnaround)} | espera={Num(s.AvgWaiting)} | resposta={Num(s.AvgResponse)}\n");
        sb.Append($"Memória: referências={s.MemReferences} | acertos={s.MemHits} | faltas de página={s.PageFaults} (taxa={Pct(s.PageFaultRate)}) | carregamentos={s.PageLoads} | substituições={s.Replacements}\n");
        foreach (string id in s.DeviceUtilization.Keys)
        {
            sb.Append($"Dispositivo {id}: ocupado={s.DeviceBusy[id]} (utilização={Pct(s.DeviceUtilization[id])}) | requisições atendidas={s.DeviceServed[id]}\n");
        }
        sb.Append($"Arquivos: operações inválidas detectadas={s.FsErrors}\n");
        sb.Append("\n--- por processo ---\n").Append(procTable);
        sb.Append("\n--- por thread ---\n").Append(threadTable);
        s.Text = sb.ToString();
        Last = s;
        return s;
    }

    // métodos de conveniência (UML): valores da última execução finalizada
    public double CalculateTurnaroundTime() => Last?.AvgTurnaround ?? 0;
    public double CalculateWaitingTime() => Last?.AvgWaiting ?? 0;
    public double CalculateCPUUtilization() => Last?.CpuUtilization ?? 0;
}
