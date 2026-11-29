namespace Sim.Core;

/// <summary>
/// Núcleo da simulação: mantém o clock lógico e a fila de eventos.
/// Desempate no mesmo instante: ordem do tipo (Order) e depois ordem de agendamento.
/// </summary>
public class SimulationEngine
{
    private readonly PriorityQueue<Event, Event> _eventQueue;
    private readonly long _maxClock;
    private long _sequenceCounter;
    private MetricsManager _metrics;

    public SimulationEngine(long maxClock)
    {
        _maxClock = maxClock;
        var comparer = Comparer<Event>.Create((a, b) =>
        {
            int c = a.Timestamp.CompareTo(b.Timestamp);
            if (c != 0) return c;
            c = a.Type.Order().CompareTo(b.Type.Order());
            if (c != 0) return c;
            return a.Sequence.CompareTo(b.Sequence);
        });
        _eventQueue = new PriorityQueue<Event, Event>(comparer);
    }

    public long CurrentClock { get; private set; }
    public bool IsRunning { get; private set; }
    public int PendingEvents => _eventQueue.Count;

    public void Attach(Logger logger, MetricsManager metrics) => _metrics = metrics;

    public void ScheduleEvent(Event e)
    {
        if (e.Timestamp < CurrentClock)
            throw new SimulationException($"evento agendado no passado: {e} (clock={CurrentClock})");
        e.Sequence = _sequenceCounter++;
        _eventQueue.Enqueue(e, e);
    }

    public void Run()
    {
        IsRunning = true;
        while (IsRunning && _eventQueue.Count > 0)
        {
            Event e = _eventQueue.Dequeue();
            if (e.IsCancelled) continue;
            if (e.Timestamp > _maxClock)
                throw new SimulationException($"limite de tempo simulado excedido (--max-time={_maxClock})");
            CurrentClock = e.Timestamp;
            _metrics?.RecordEvent(e);
            e.Execute();
        }
        IsRunning = false;
    }

    public void Stop() => IsRunning = false;
}
