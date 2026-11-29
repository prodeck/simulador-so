using Sim.Fs;
using Sim.Memory;

namespace Sim.Processes;

/// <summary>
/// PCB. Campos e função no simulador:
///  - State: estado do processo (derivado das threads); Priority; CreationTime (instante de chegada);
///  - LogicalPC: total de unidades de CPU executadas pelo processo; Registers: cópia do contexto da última thread executada;
///  - PageTable: espaço de endereçamento lógico; Threads: relação de threads;
///  - OpenFileTable: descritores abertos (locais ao processo); handles: apelidos usados na carga para os descritores.
/// </summary>
public class ProcessControlBlock
{
    private readonly Dictionary<string, int> _handles = new();
    private int _nextDescriptorId = 3; // 0, 1 e 2 reservados (convenção Unix)

    public ProcessControlBlock(long creationTime, int priority, List<SimThread> threads)
    {
        CreationTime = creationTime;
        Priority = priority;
        Threads = threads;
    }

    public ProcessState State { get; set; } = ProcessState.NEW;
    public int Priority { get; }
    public long CreationTime { get; }
    public long LogicalPC { get; private set; }
    public Dictionary<string, int> Registers { get; } = new();
    public PageTable PageTable { get; set; }
    public List<SimThread> Threads { get; }
    public Dictionary<int, FileDescriptor> OpenFileTable { get; } = new();

    public void AddInstructions(long n) => LogicalPC += n;

    public void CopyRegisters(Dictionary<string, int> source)
    {
        Registers.Clear();
        foreach (var kv in source) Registers[kv.Key] = kv.Value;
    }

    public int AllocateDescriptorId() => _nextDescriptorId++;

    public void BindHandle(string handle, int fd) => _handles[handle] = fd;
    public int? FdOfHandle(string handle) => _handles.TryGetValue(handle, out int fd) ? fd : null;
    public void UnbindHandle(string handle) => _handles.Remove(handle);
    public void ClearHandles() => _handles.Clear();
}
