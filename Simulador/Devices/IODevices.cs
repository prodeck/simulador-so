using Sim.Core;
using Sim.Processes;

namespace Sim.Devices;

public class IORequest
{
    public IORequest(int requestId, SimThread requestingThread, bool isBlocking, string operationType, int units)
    {
        RequestId = requestId;
        RequestingThread = requestingThread;
        IsBlocking = isBlocking;
        OperationType = operationType;
        Units = units;
    }

    public int RequestId { get; }
    public SimThread RequestingThread { get; }
    public bool IsBlocking { get; }
    public string OperationType { get; }
    public int Units { get; }
    public long SubmitTime { get; set; } = -1;
    public long StartTime { get; set; } = -1;
}

/// <summary>Política de seleção de requisições de um dispositivo (FCFS é o mínimo exigido).</summary>
public interface IIORequestPolicy
{
    string Name { get; }
    /// <summary>Remove e devolve a próxima requisição da fila.</summary>
    IORequest SelectNext(Queue<IORequest> queue);
}

public class FCFSRequestPolicy : IIORequestPolicy
{
    public string Name => "FCFS";
    public IORequest SelectNext(Queue<IORequest> queue) => queue.Dequeue();
}

/// <summary>Recebe a "interrupção simulada" gerada quando um dispositivo conclui uma requisição.</summary>
public interface IIoCompletionListener
{
    void OnIoCompleted(IODevice device, IORequest request);
}

/// <summary>
/// Dispositivo com fila própria, estado (ocupado/livre) e tempo de serviço configurável.
/// Ao concluir uma requisição, agenda um evento IO_COMPLETION (interrupção simulada).
/// </summary>
public abstract class IODevice
{
    private readonly Queue<IORequest> _requestQueue = new();
    private readonly SimulationEngine _engine;
    private readonly IIoCompletionListener _listener;
    private readonly IIORequestPolicy _policy;
    private IORequest _current;

    protected IODevice(string deviceId, int serviceTime, SimulationEngine engine,
                       IIoCompletionListener listener, IIORequestPolicy policy)
    {
        DeviceId = deviceId;
        ServiceTime = serviceTime;
        _engine = engine;
        _listener = listener;
        _policy = policy;
    }

    public string DeviceId { get; }
    public int ServiceTime { get; }
    public bool IsBusy { get; private set; }
    public int QueueLength => _requestQueue.Count;
    public long BusyTime { get; private set; }
    public int CompletedCount { get; private set; }

    public abstract string Type { get; }

    /// <summary>Calcula a duração do serviço e chama BeginService().</summary>
    public abstract void ProcessRequest(IORequest request);

    public void Submit(IORequest request)
    {
        request.SubmitTime = _engine.CurrentClock;
        _requestQueue.Enqueue(request);
        StartNextIfIdle();
    }

    private void StartNextIfIdle()
    {
        if (IsBusy || _requestQueue.Count == 0) return;
        IORequest r = _policy.SelectNext(_requestQueue);
        IsBusy = true;
        _current = r;
        r.StartTime = _engine.CurrentClock;
        ProcessRequest(r);
    }

    protected void BeginService(IORequest r, long duration)
    {
        _engine.ScheduleEvent(new Event(_engine.CurrentClock + duration, EventType.IO_COMPLETION, r,
            "conclusão de E/S em " + DeviceId, () =>
            {
                BusyTime += duration;
                IORequest done = CompleteRequest();
                _listener.OnIoCompleted(this, done);
                StartNextIfIdle();
            }));
    }

    public IORequest CompleteRequest()
    {
        IORequest r = _current;
        _current = null;
        IsBusy = false;
        CompletedCount++;
        return r;
    }
}

/// <summary>Dispositivo de bloco (ex.: disco): o tempo de serviço é proporcional ao número de blocos transferidos.</summary>
public class BlockDevice : IODevice
{
    public BlockDevice(string id, int serviceTime, SimulationEngine engine, IIoCompletionListener l, IIORequestPolicy p)
        : base(id, serviceTime, engine, l, p) { }

    public override string Type => "BLOCK";

    public override void ProcessRequest(IORequest request) => BeginService(request, (long)ServiceTime * request.Units);
}

/// <summary>Dispositivo de caractere (ex.: terminal): tempo de serviço fixo por requisição.</summary>
public class CharacterDevice : IODevice
{
    public CharacterDevice(string id, int serviceTime, SimulationEngine engine, IIoCompletionListener l, IIORequestPolicy p)
        : base(id, serviceTime, engine, l, p) { }

    public override string Type => "CHAR";

    public override void ProcessRequest(IORequest request) => BeginService(request, ServiceTime);
}
