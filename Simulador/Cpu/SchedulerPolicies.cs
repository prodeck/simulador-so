using Sim.Processes;

namespace Sim.Cpu;

/// <summary>Política de escalonamento substituível. Mecanismo (Scheduler/CPU) e política ficam separados.</summary>
public interface ISchedulerPolicy
{
    string Name { get; }

    /// <summary>True se a política pode retirar a CPU de uma thread em execução (por quantum ou por prioridade).</summary>
    bool IsPreemptivelyDriven { get; }

    /// <summary>Duração da fatia de tempo; 0 significa "sem fatia de tempo".</summary>
    int Quantum { get; }

    /// <summary>Escolhe (sem remover) a próxima thread da fila de prontos; null se a fila estiver vazia.</summary>
    SimThread SelectNextThread(List<SimThread> readyQueue);

    /// <summary>A thread candidata (já na fila de prontos) deve tomar a CPU da thread em execução?</summary>
    bool ShouldPreempt(SimThread running, SimThread candidate);
}

internal static class Ordering
{
    /// <summary>Ordem de entrada na fila de prontos; desempate por pid e depois tid.</summary>
    public static readonly Comparison<SimThread> ArrivalOrder = (a, b) =>
    {
        int c = a.ReadySeq.CompareTo(b.ReadySeq);
        if (c != 0) return c;
        c = a.Process.Pid.CompareTo(b.Process.Pid);
        if (c != 0) return c;
        return a.Tid.CompareTo(b.Tid);
    };

    public static SimThread Min(List<SimThread> queue, Comparison<SimThread> order)
    {
        SimThread best = null;
        foreach (SimThread t in queue)
            if (best == null || order(t, best) < 0) best = t;
        return best;
    }
}

/// <summary>FCFS: atende na ordem de entrada na fila de prontos.</summary>
public class FCFSPolicy : ISchedulerPolicy
{
    public string Name => "FCFS";
    public bool IsPreemptivelyDriven => false;
    public int Quantum => 0;
    public SimThread SelectNextThread(List<SimThread> readyQueue) => Ordering.Min(readyQueue, Ordering.ArrivalOrder);
    public bool ShouldPreempt(SimThread running, SimThread candidate) => false;
}

/// <summary>Round Robin: fila FIFO com fatia de tempo (quantum) configurável.</summary>
public class RoundRobinPolicy : ISchedulerPolicy
{
    public RoundRobinPolicy(int quantum)
    {
        if (quantum < 1) throw new ArgumentException("quantum deve ser >= 1");
        Quantum = quantum;
    }

    public string Name => $"RR(q={Quantum})";
    public bool IsPreemptivelyDriven => true;
    public int Quantum { get; }
    public SimThread SelectNextThread(List<SimThread> readyQueue) => Ordering.Min(readyQueue, Ordering.ArrivalOrder);
    public bool ShouldPreempt(SimThread running, SimThread candidate) => false;
}

/// <summary>
/// Prioridades (menor valor numérico = maior prioridade). Pode ser preemptiva ou não.
/// Empate de prioridade: ordem de entrada na fila de prontos, depois pid e tid.
/// </summary>
public class PriorityPolicy : ISchedulerPolicy
{
    private static readonly Comparison<SimThread> Order = (a, b) =>
    {
        int c = a.Priority.CompareTo(b.Priority);
        return c != 0 ? c : Ordering.ArrivalOrder(a, b);
    };

    private readonly bool _isPreemptive;

    public PriorityPolicy(bool isPreemptive) { _isPreemptive = isPreemptive; }

    public string Name => _isPreemptive ? "PRIORITY(preemptiva)" : "PRIORITY(nao-preemptiva)";
    public bool IsPreemptivelyDriven => _isPreemptive;
    public int Quantum => 0;
    public SimThread SelectNextThread(List<SimThread> readyQueue) => Ordering.Min(readyQueue, Order);
    public bool ShouldPreempt(SimThread running, SimThread candidate) =>
        _isPreemptive && candidate.Priority < running.Priority;
}

/// <summary>Mantém a fila de prontos e delega a escolha à política ativa.</summary>
public class Scheduler
{
    private long _readyCounter;

    public List<SimThread> ReadyQueue { get; } = new();
    public ISchedulerPolicy Policy { get; set; }
    public bool HasReady => ReadyQueue.Count > 0;
    public int Size => ReadyQueue.Count;

    /// <summary>Insere na fila de prontos; o número de ordem registra a ordem de entrada (base do desempate).</summary>
    public void AddReadyThread(SimThread thread)
    {
        thread.ReadySeq = _readyCounter++;
        ReadyQueue.Add(thread);
    }

    /// <summary>Retorna a próxima thread sem removê-la.</summary>
    public SimThread Peek() => Policy.SelectNextThread(ReadyQueue);

    /// <summary>Seleciona e remove a próxima thread da fila de prontos.</summary>
    public SimThread Schedule()
    {
        SimThread t = Policy.SelectNextThread(ReadyQueue);
        if (t != null) ReadyQueue.Remove(t);
        return t;
    }
}
