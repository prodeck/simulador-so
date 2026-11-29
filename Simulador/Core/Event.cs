namespace Sim.Core;

/// <summary>Evento da simulação: instante lógico, tipo, objeto-alvo e ação a executar.</summary>
public class Event
{
    private readonly Action _action;

    public Event(long timestamp, EventType type, object targetObject, string description, Action action)
    {
        Timestamp = timestamp;
        Type = type;
        TargetObject = targetObject;
        Description = description;
        _action = action;
    }

    public long Timestamp { get; }
    public EventType Type { get; }
    public object TargetObject { get; }
    public string Description { get; }
    public long Sequence { get; internal set; }
    public bool IsCancelled { get; private set; }

    public void Cancel() => IsCancelled = true;

    public void Execute()
    {
        if (!IsCancelled && _action != null) _action();
    }

    public override string ToString() => $"Event[t={Timestamp}, {Type}, {Description}]";
}
