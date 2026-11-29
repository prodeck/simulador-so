using Sim.Core;
using Sim.Cpu;
using Sim.Devices;
using Sim.Fs;
using Sim.Memory;
using Sim.Processes;
using ThreadState = Sim.Processes.ThreadState;

namespace Sim.Os;

/// <summary>
/// "Sistema operacional" simulado: liga clock/eventos, escalonador, CPU, memória, dispositivos e arquivos.
/// Toda mudança de estado passa por ChangeThreadState(), que valida a transição e a registra no log
/// junto com o evento que a causou.
/// </summary>
public class Kernel : IIoCompletionListener
{
    public const string Disk = "DISK";
    public const string Tty = "TTY";
    public static readonly string[] DeviceNames = { Disk, Tty };

    private readonly SimConfig _config;
    private readonly SimulationEngine _engine;
    private readonly Logger _logger;
    private readonly MetricsManager _metrics;
    private readonly Scheduler _scheduler = new();
    private readonly CPU _cpu;
    private readonly MemoryManager _memory;
    private readonly FileSystem _fileSystem;
    private readonly Dictionary<string, IODevice> _devices = new();
    private readonly List<IODevice> _deviceList = new();
    private readonly List<Process> _processes = new();
    private readonly Dictionary<string, List<SimThread>> _pendingLoads = new();
    private readonly int _quantum;
    private bool _reschedulePending;
    private int _nextRequestId = 1;

    public Kernel(SimConfig config, SimulationEngine engine, Logger logger, MetricsManager metrics)
    {
        _config = config;
        _engine = engine;
        _logger = logger;
        _metrics = metrics;
        ISchedulerPolicy policy = CreatePolicy(config);
        _scheduler.Policy = policy;
        _quantum = policy.Quantum;
        _cpu = new CPU(config.ContextSwitchCost);
        IPageReplacementPolicy repl = config.Replacement == "lru" ? new LRUReplacement() : new FIFOReplacement();
        _memory = new MemoryManager(config.PageSize, config.Frames, repl);
        _fileSystem = new FileSystem(config.DiskBlocks, config.BlockSize, () => engine.CurrentClock);
        AddDevice(new BlockDevice(Disk, config.BlockDeviceTime, engine, this, new FCFSRequestPolicy()));
        AddDevice(new CharacterDevice(Tty, config.CharDeviceTime, engine, this, new FCFSRequestPolicy()));
    }

    private void AddDevice(IODevice d) { _devices[d.DeviceId] = d; _deviceList.Add(d); }

    private static ISchedulerPolicy CreatePolicy(SimConfig c) => c.Policy switch
    {
        "fcfs" => new FCFSPolicy(),
        "rr" => new RoundRobinPolicy(c.Quantum),
        "priority" => new PriorityPolicy(false),
        "priority-preemptive" => new PriorityPolicy(true),
        _ => throw new ArgumentException("política desconhecida: " + c.Policy)
    };

    // acesso para testes
    public Scheduler Scheduler => _scheduler;
    public CPU CpuUnit => _cpu;
    public MemoryManager MemoryManager => _memory;
    public FileSystem FileSystem => _fileSystem;
    public IReadOnlyList<IODevice> Devices => _deviceList;
    public List<Process> Processes => _processes;

    // ------------------------------------------------------------------ execução

    public MetricsManager.Summary Run(List<Process> workload)
    {
        _logger.Comment("SIMULADOR DIDÁTICO DE SISTEMAS OPERACIONAIS");
        _logger.Comment("config: " + _config.Describe());
        _logger.Comment("política de escalonamento: " + _scheduler.Policy.Name
            + " | substituição de páginas: " + _memory.ReplacementPolicy.Name
            + " | E/S: FCFS por dispositivo | arquivos: alocação encadeada");
        int threadCount = workload.Sum(p => p.Threads.Count);
        _logger.Comment($"carga: {workload.Count} processo(s), {threadCount} thread(s)");
        _logger.Comment("formato: clock | tipo do evento | objetos | descrição");

        var sorted = workload.OrderBy(p => p.ArrivalTime).ThenBy(p => p.Pid).ToList();
        foreach (Process p in sorted)
        {
            _processes.Add(p);
            _memory.RegisterProcess(p);
            Process proc = p;
            Schedule(p.ArrivalTime, EventType.ARRIVAL, p, "chegada de " + p.Label, () => OnArrival(proc));
        }

        _engine.Run();

        foreach (Process p in _processes)
        {
            if (!p.IsFinished)
                throw new SimulationException($"a simulação terminou com o processo {p.Label} não finalizado (possível bloqueio permanente)");
        }
        long makespan = _engine.CurrentClock;
        MetricsManager.Summary s = _metrics.Finish(makespan, _processes, _deviceList, _memory, _cpu);
        Log(EventType.SYSTEM, "-", "simulação concluída");
        return s;
    }

    // ------------------------------------------------------------------ utilitários

    private Event Schedule(long time, EventType type, object target, string desc, Action action)
    {
        var e = new Event(time, type, target, desc, action);
        _engine.ScheduleEvent(e);
        return e;
    }

    private long Now() => _engine.CurrentClock;

    private void Log(EventType type, string objects, string details) => _logger.Log(Now(), type, objects, details);

    /// <summary>Valida a transição, atualiza thread e processo e registra UMA linha de log com a causa.</summary>
    private void ChangeThreadState(SimThread t, ThreadState to, EventType cause, string detail)
    {
        ThreadState prev = t.TCB.State;
        if (!prev.CanGoTo(to))
            throw new SimulationException($"transição ilegal de {t.Label}: {prev} -> {to} (causa {cause})");
        t.TCB.State = to;
        Process p = t.Process;
        ProcessState pf = p.PCB.State;
        ProcessState pt = p.DeriveState();
        string procPart = "";
        if (pf != pt)
        {
            if (!pf.CanGoTo(pt))
                throw new SimulationException($"transição ilegal de {p.Label}: {pf} -> {pt} (causa {cause})");
            p.PCB.State = pt;
            procPart = $"; {p.Label} {pf}->{pt}";
        }
        Log(cause, t.Label, $"{prev}->{to}{procPart} | {detail}");
    }

    private void MakeReady(SimThread t, EventType cause, string detail)
    {
        ChangeThreadState(t, ThreadState.READY, cause, detail);
        t.ReadySince = Now();
        _scheduler.AddReadyThread(t);
    }

    /// <summary>Pede uma reavaliação da CPU no fim do instante corrente (depois de todos os outros eventos do instante).</summary>
    private void RequestReschedule()
    {
        if (_reschedulePending) return;
        _reschedulePending = true;
        Schedule(Now(), EventType.RESCHEDULE, null, "reavaliar CPU", () =>
        {
            _reschedulePending = false;
            Reschedule();
        });
    }

    // ------------------------------------------------------------------ chegada e despacho

    private void OnArrival(Process p)
    {
        Log(EventType.ARRIVAL, p.Label, $"processo chegou (prioridade={p.Priority}, threads={p.Threads.Count}, espaço={p.AddressSpaceSize} bytes)");
        foreach (SimThread t in p.Threads)
            MakeReady(t, EventType.ADMISSION, "admitida; entra na fila de prontos");
        RequestReschedule();
    }

    private void Reschedule()
    {
        if (_cpu.IsRunning && _scheduler.HasReady)
        {
            SimThread cand = _scheduler.Peek();
            SimThread running = _cpu.CurrentThread;
            if (_scheduler.Policy.ShouldPreempt(running, cand))
            {
                PreemptRunning($"preempção por prioridade: {cand.Label} (prio {cand.Priority}) supera {running.Label} (prio {running.Priority})");
            }
        }
        if (_cpu.IsIdle && _scheduler.HasReady)
            Dispatch(_scheduler.Schedule());
    }

    private void Dispatch(SimThread next)
    {
        next.AddWaitingTime(Now() - next.ReadySince);
        ChangeThreadState(next, ThreadState.RUNNING, EventType.DISPATCH,
            $"selecionada por {_scheduler.Policy.Name}; espera acumulada={next.WaitingTime}");
        SimThread last = _cpu.LastThread;
        _cpu.QuantumLeft = _quantum;
        bool sw = _cpu.Dispatch(next);
        if (sw)
        {
            Log(EventType.CONTEXT_SWITCH_START, last.Label + ">" + next.Label,
                $"troca de contexto {last.Label} -> {next.Label} (custo={_cpu.ContextSwitchCost})");
            Schedule(Now() + _cpu.ContextSwitchCost, EventType.CONTEXT_SWITCH_END, next,
                "fim da troca de contexto", () => OnSwitchEnd(next));
        }
        else
        {
            RunLoop(next);
        }
    }

    private void OnSwitchEnd(SimThread next)
    {
        Log(EventType.CONTEXT_SWITCH_END, next.Label, $"contexto de {next.Label} restaurado; CPU livre para executar");
        _cpu.FinishSwitch();
        RunLoop(next);
        RequestReschedule();
    }

    // ------------------------------------------------------------------ execução da thread

    /// <summary>Executa operações instantâneas até alcançar uma que consuma CPU (agenda a fatia) ou que bloqueie/termine a thread.</summary>
    private void RunLoop(SimThread t)
    {
        while (true)
        {
            Operation op = t.CurrentOp;
            if (op == null)
            {
                Terminate(t, "todas as operações concluídas");
                return;
            }
            if (t.FirstRunTime < 0) t.FirstRunTime = Now();

            switch (op.Kind)
            {
                case OpKind.CPU:
                    break;
                case OpKind.MEM:
                    if (!op.IsApplied && !ApplyMem(t, (Operation.Mem)op)) return;
                    break;
                case OpKind.FILE:
                    if (!op.IsApplied) ApplyFile(t, (Operation.FileOp)op);
                    break;
                case OpKind.IO:
                    if (!ApplyIo(t, (Operation.Io)op)) return;
                    continue;
                case OpKind.WAITIO:
                    if (!ApplyWaitIo(t)) return;
                    continue;
                default:
                    throw new SimulationException("operação desconhecida: " + op.Kind);
            }

            int len = _quantum > 0 ? Math.Min(op.Remaining, _cpu.QuantumLeft) : op.Remaining;
            Event e = Schedule(Now() + len, EventType.SLICE_END, t, "fim de fatia de " + t.Label, () => OnSliceEnd(t, len));
            _cpu.BeginSlice(Now(), e);
            return;
        }
    }

    private void AccountExecution(SimThread t, Operation op, int len)
    {
        op.Consume(len);
        _cpu.AddBusy(len);
        t.AddCpuTime(len);
        t.TCB.AddToRegister("R0", len);
        t.Process.PCB.AddInstructions(len);
        t.Process.PCB.CopyRegisters(t.TCB.Registers);
    }

    private void OnSliceEnd(SimThread t, int len)
    {
        Operation op = t.CurrentOp;
        AccountExecution(t, op, len);
        _cpu.EndSlice();
        if (_quantum > 0) _cpu.QuantumLeft -= len;
        if (op.Remaining == 0) t.Advance();

        if (!t.HasMoreOps)
        {
            Terminate(t, "todas as operações concluídas");
            return;
        }
        if (_quantum > 0 && _cpu.QuantumLeft <= 0)
        {
            Log(EventType.QUANTUM_EXPIRATION, t.Label, $"quantum de {_quantum} esgotado");
            if (_scheduler.HasReady)
            {
                PreemptRunning($"fim de quantum ({_scheduler.Policy.Name})");
                return;
            }
            _cpu.QuantumLeft = _quantum; // ninguém esperando: continua com nova fatia, sem troca
        }
        RunLoop(t);
    }

    /// <summary>Retira a thread corrente da CPU e a devolve à fila de prontos.</summary>
    private void PreemptRunning(string reason)
    {
        SimThread t = _cpu.CurrentThread;
        if (_cpu.HasPendingSlice)
        {
            Event pending = _cpu.SliceEvent;
            long elapsed = Now() - _cpu.SliceStart;
            pending.Cancel();
            _cpu.EndSlice();
            if (elapsed > 0) AccountExecution(t, t.CurrentOp, (int)elapsed);
        }
        _cpu.Preempt();
        _metrics.RecordPreemption();
        MakeReady(t, EventType.PREEMPTION, reason);
        RequestReschedule();
    }

    private void BlockCurrent(SimThread t, string detail)
    {
        _cpu.Release();
        ChangeThreadState(t, ThreadState.BLOCKED, EventType.BLOCK, detail);
        RequestReschedule();
    }

    private void Terminate(SimThread t, string reason)
    {
        t.FinishTime = Now();
        _cpu.Release();
        ChangeThreadState(t, ThreadState.TERMINATED, EventType.TERMINATION, reason);
        Process p = t.Process;
        if (p.IsFinished)
        {
            p.FinishTime = Now();
            int frames = _memory.ReleaseProcess(p.Pid);
            int closed = CloseFilesOf(p);
            Log(EventType.TERMINATION, p.Label, $"processo finalizado; recursos liberados: {frames} moldura(s), {closed} arquivo(s) fechado(s)");
        }
        RequestReschedule();
    }

    private int CloseFilesOf(Process p)
    {
        int n = p.PCB.OpenFileTable.Count;
        if (n > 0) Log(EventType.FILE_CLOSE, p.Label, $"fechamento automático de {n} descritor(es) aberto(s)");
        return _fileSystem.CloseAll(p.PCB);
    }

    // ------------------------------------------------------------------ memória

    /// <summary>Retorna true se a referência foi atendida (acerto); false se a thread foi bloqueada ou encerrada.</summary>
    private bool ApplyMem(SimThread t, Operation.Mem op)
    {
        Process p = t.Process;
        MemoryManager.AccessResult r;
        try
        {
            r = _memory.Access(p, op.Address);
        }
        catch (InvalidAddressException ex)
        {
            Log(EventType.MEM_ACCESS, t.Label, "ERRO: " + ex.Message);
            Terminate(t, "encerrada por referência inválida à memória");
            return false;
        }
        t.TCB.Registers["R1"] = (int)Math.Min(int.MaxValue, op.Address);
        if (r.Hit)
        {
            Log(EventType.MEM_ACCESS, t.Label,
                $"vaddr={op.Address} -> página {r.Page}, deslocamento {r.Offset} -> moldura {r.Frame} (físico={r.PhysicalAddress}) ACERTO");
            op.MarkApplied();
            return true;
        }
        Log(EventType.PAGE_FAULT, t.Label, $"vaddr={op.Address} -> página {r.Page} ausente da memória: FALTA DE PÁGINA");
        t.TCB.LogicalStack.Push($"page_fault(p={r.Page})");
        BlockCurrent(t, $"aguardando carga da página {r.Page} ({_config.PageFaultTime} unidades)");
        string key = p.Pid + ":" + r.Page;
        if (!_pendingLoads.TryGetValue(key, out List<SimThread> waiters))
        {
            waiters = new List<SimThread>();
            _pendingLoads[key] = waiters;
            int page = r.Page;
            Schedule(Now() + _config.PageFaultTime, EventType.PAGE_LOADED, p, $"carga da página {page} de {p.Label}",
                () => OnPageLoaded(p, page));
        }
        waiters.Add(t);
        return false;
    }

    private void OnPageLoaded(Process p, int page)
    {
        MemoryManager.LoadResult lr = _memory.LoadPage(p, page);
        if (lr.Replaced)
        {
            Log(EventType.PAGE_REPLACED, p.Label,
                $"moldura {lr.Frame} cheia: vítima P{lr.VictimPid} página {lr.VictimPage} ({_memory.ReplacementPolicy.Name})");
        }
        Log(EventType.PAGE_LOADED, p.Label, $"página {page} carregada na moldura {lr.Frame}; tabela de páginas atualizada");
        string key = p.Pid + ":" + page;
        if (_pendingLoads.Remove(key, out List<SimThread> waiters))
        {
            foreach (SimThread t in waiters)
            {
                t.CurrentOp.MarkApplied(); // a referência foi atendida pela carga
                t.TCB.LogicalStack.Pop();
                MakeReady(t, EventType.UNBLOCK, $"página {page} disponível; retorna à fila de prontos");
            }
        }
        RequestReschedule();
    }

    // ------------------------------------------------------------------ entrada e saída

    /// <summary>Retorna true se a thread pode seguir executando (E/S não bloqueante); false se foi bloqueada.</summary>
    private bool ApplyIo(SimThread t, Operation.Io op)
    {
        IODevice dev = _devices[op.Device];
        var req = new IORequest(_nextRequestId++, t, op.IsBlocking, dev.Type + "_IO", op.Units);
        Log(EventType.IO_REQUEST, dev.DeviceId + " " + t.Label,
            $"req#{req.RequestId} {(op.IsBlocking ? "bloqueante" : "NÃO bloqueante")} (unidades={op.Units}, fila do dispositivo={dev.QueueLength}"
            + (dev.IsBusy ? ", dispositivo ocupado)" : ", dispositivo livre)"));
        t.Advance();
        if (op.IsBlocking)
        {
            t.TCB.LogicalStack.Push($"io({dev.DeviceId})");
            BlockCurrent(t, $"aguardando E/S req#{req.RequestId} em {dev.DeviceId}");
            dev.Submit(req);
            return false;
        }
        t.IncrementOutstandingAsync();
        dev.Submit(req);
        return true;
    }

    /// <summary>WAITIO: recebe resultados de E/S assíncronas; bloqueia (sem espera ativa) se ainda houver pendentes.</summary>
    private bool ApplyWaitIo(SimThread t)
    {
        t.Advance();
        if (t.OutstandingAsync == 0)
        {
            int n = t.DrainAsyncResults();
            Log(EventType.IO_COMPLETION, t.Label, $"WAITIO: {n} resultado(s) de E/S assíncrona recebido(s) sem bloquear");
            return true;
        }
        t.IsWaitingAsync = true;
        BlockCurrent(t, $"WAITIO: aguardando {t.OutstandingAsync} E/S não bloqueante(s)");
        return false;
    }

    /// <summary>"Interrupção" de conclusão de E/S.</summary>
    public void OnIoCompleted(IODevice device, IORequest req)
    {
        SimThread t = req.RequestingThread;
        Log(EventType.IO_COMPLETION, device.DeviceId + " " + t.Label,
            $"interrupção: req#{req.RequestId} concluída (tempo na fila+serviço={Now() - req.SubmitTime})");
        if (req.IsBlocking)
        {
            t.TCB.LogicalStack.Pop();
            MakeReady(t, EventType.UNBLOCK, "E/S concluída; retorna à fila de prontos");
            RequestReschedule();
            return;
        }
        if (t.TCB.State == ThreadState.TERMINATED)
        {
            t.AsyncCompleted();
            Log(EventType.IO_COMPLETION, t.Label, $"resultado da req#{req.RequestId} descartado: thread já finalizada");
            return;
        }
        t.AsyncCompleted();
        if (t.IsWaitingAsync && t.OutstandingAsync == 0)
        {
            t.IsWaitingAsync = false;
            int n = t.DrainAsyncResults();
            MakeReady(t, EventType.UNBLOCK, $"E/S assíncrona concluída ({n} resultado(s) entregue(s)); retorna à fila de prontos");
            RequestReschedule();
        }
    }

    // ------------------------------------------------------------------ arquivos

    private void ApplyFile(SimThread t, Operation.FileOp op)
    {
        Process p = t.Process;
        try
        {
            switch (op.Action)
            {
                case FileAction.MKDIR:
                    _fileSystem.Mkdir(op.Path);
                    Log(EventType.FILE_OP, t.Label, "MKDIR " + op.Path);
                    break;
                case FileAction.CREATE:
                    _fileSystem.CreateFile(op.Path, op.Mode);
                    Log(EventType.FILE_OP, t.Label, "CREATE " + op.Path);
                    break;
                case FileAction.OPEN:
                {
                    FileDescriptor fd = _fileSystem.Open(p.PCB, op.Path, op.Mode);
                    p.PCB.BindHandle(op.Handle, fd.DescriptorId);
                    Log(EventType.FILE_OPEN, t.Label,
                        $"OPEN {op.Path} -> fd={fd.DescriptorId} (apelido {op.Handle}, entrada global #{fd.GlobalTableIndex})");
                    break;
                }
                case FileAction.READ:
                {
                    int fd = FdOf(p, op.Handle);
                    int n = _fileSystem.Read(p.PCB, fd, op.Bytes);
                    Log(EventType.FILE_OP, t.Label, $"READ fd={fd} pediu={op.Bytes} leu={n}");
                    break;
                }
                case FileAction.WRITE:
                {
                    int fd = FdOf(p, op.Handle);
                    _fileSystem.Write(p.PCB, fd, op.Bytes);
                    Log(EventType.FILE_OP, t.Label, $"WRITE fd={fd} escreveu={op.Bytes} bytes; blocos livres={_fileSystem.FreeBlocks()}");
                    break;
                }
                case FileAction.CLOSE:
                {
                    int fd = FdOf(p, op.Handle);
                    _fileSystem.Close(p.PCB, fd);
                    p.PCB.UnbindHandle(op.Handle);
                    Log(EventType.FILE_CLOSE, t.Label, $"CLOSE fd={fd} (apelido {op.Handle})");
                    break;
                }
                case FileAction.DELETE:
                    _fileSystem.Remove(op.Path);
                    Log(EventType.FILE_OP, t.Label, "DELETE " + op.Path);
                    break;
                case FileAction.LIST:
                    Log(EventType.FILE_OP, t.Label, $"LIST {op.Path} -> [{string.Join(", ", _fileSystem.ListDirectory(op.Path))}]");
                    break;
                default:
                    throw new SimulationException("ação de arquivo desconhecida");
            }
        }
        catch (FsException ex)
        {
            _metrics.RecordFsError();
            Log(EventType.FILE_ERROR, t.Label, op.Describe() + " -> OPERAÇÃO INVÁLIDA: " + ex.Message);
        }
        op.MarkApplied();
    }

    private static int FdOf(Process p, string handle)
    {
        int? fd = p.PCB.FdOfHandle(handle);
        if (fd == null) throw new FsException($"apelido '{handle}' não está aberto (arquivo fechado ou nunca aberto)");
        return fd.Value;
    }
}
