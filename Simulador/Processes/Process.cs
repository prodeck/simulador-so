namespace Sim.Processes;

/// <summary>Processo simulado: identificador único, PCB e uma ou mais threads.</summary>
public class Process
{
    public Process(int pid, long arrivalTime, int priority, long addressSpaceSize)
    {
        Pid = pid;
        ArrivalTime = arrivalTime;
        Priority = priority;
        AddressSpaceSize = addressSpaceSize;
        PCB = new ProcessControlBlock(arrivalTime, priority, Threads);
    }

    public int Pid { get; }
    public long ArrivalTime { get; }
    public int Priority { get; }              // menor valor numérico = maior prioridade
    public long AddressSpaceSize { get; }     // bytes do espaço de endereçamento lógico
    public List<SimThread> Threads { get; } = new();
    public ProcessControlBlock PCB { get; }
    public long FinishTime { get; set; } = -1;
    public string Label => "P" + Pid;

    public void AddThread(SimThread t) => Threads.Add(t);

    public bool IsFinished => Threads.Count > 0 && Threads.All(t => t.TCB.State == ThreadState.TERMINATED);

    /// <summary>Estado do processo derivado do estado das suas threads.</summary>
    public ProcessState DeriveState()
    {
        if (IsFinished) return ProcessState.TERMINATED;
        bool ready = false, blocked = false;
        foreach (SimThread t in Threads)
        {
            switch (t.TCB.State)
            {
                case ThreadState.RUNNING: return ProcessState.RUNNING;
                case ThreadState.READY: ready = true; break;
                case ThreadState.BLOCKED: blocked = true; break;
            }
        }
        if (ready) return ProcessState.READY;
        if (blocked) return ProcessState.BLOCKED;
        return ProcessState.NEW;
    }

    public override string ToString() => Label;
}
