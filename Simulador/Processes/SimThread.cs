namespace Sim.Processes;

/// <summary>
/// Thread simulada (unidade escalonável). Chama-se SimThread para não confundir com System.Threading.Thread:
/// nenhuma thread real do .NET é usada pelo simulador.
/// </summary>
public class SimThread
{
    private readonly List<Operation> _program;
    private int _currentOpIndex;
    private int _asyncResults;

    public SimThread(int tid, Process owner, List<Operation> program)
    {
        Tid = tid;
        Process = owner;
        _program = program;
        TCB.LogicalStack.Push("main()");
        owner.AddThread(this);
    }

    public int Tid { get; }
    public Process Process { get; }
    public ThreadControlBlock TCB { get; } = new();
    public int Priority => Process.Priority;
    public string Label => "P" + Process.Pid + ".T" + Tid;

    // contabilidade para métricas e escalonamento
    public long ReadySince { get; set; } = -1;
    public long ReadySeq { get; set; }
    public long WaitingTime { get; private set; }
    public long FirstRunTime { get; set; } = -1;
    public long FinishTime { get; set; } = -1;
    public long CpuTime { get; private set; }
    public int OutstandingAsync { get; private set; }
    public bool IsWaitingAsync { get; set; }

    public Operation CurrentOp => _currentOpIndex < _program.Count ? _program[_currentOpIndex] : null;
    public bool HasMoreOps => _currentOpIndex < _program.Count;

    /// <summary>Conclui a operação atual e avança o contador de programa lógico.</summary>
    public void Advance()
    {
        _currentOpIndex++;
        TCB.LogicalPC = _currentOpIndex;
        TCB.Registers["R2"] = _currentOpIndex;
    }

    public void AddWaitingTime(long d) => WaitingTime += d;
    public void AddCpuTime(long d) => CpuTime += d;
    public void IncrementOutstandingAsync() => OutstandingAsync++;

    /// <summary>Registra a chegada do resultado de uma E/S não bloqueante na "caixa de resultados" da thread.</summary>
    public void AsyncCompleted() { OutstandingAsync--; _asyncResults++; }

    public int DrainAsyncResults() { int n = _asyncResults; _asyncResults = 0; return n; }

    public override string ToString() => Label;
}
