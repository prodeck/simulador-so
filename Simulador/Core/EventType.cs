namespace Sim.Core;

/// <summary>
/// Tipos de evento. Os primeiros passam pela fila de eventos; os demais são usados só no log.
/// Os nomes ficam em MAIÚSCULAS porque são impressos como estão no log.
/// Desempate no mesmo instante (menor Order primeiro): troca concluída, depois tudo que entra
/// na fila de prontos (chegadas, E/S, páginas), depois fim de fatia e, por último, RESCHEDULE.
/// </summary>
public enum EventType
{
    CONTEXT_SWITCH_END, ARRIVAL, IO_COMPLETION, PAGE_LOADED, SLICE_END, RESCHEDULE,
    ADMISSION, DISPATCH, QUANTUM_EXPIRATION, CONTEXT_SWITCH_START, PREEMPTION,
    BLOCK, UNBLOCK, IO_REQUEST, PAGE_FAULT, MEM_ACCESS, PAGE_REPLACED,
    FILE_OPEN, FILE_CLOSE, FILE_OP, FILE_ERROR, TERMINATION, SYSTEM
}

public static class EventTypeExtensions
{
    public static int Order(this EventType t) => t switch
    {
        EventType.CONTEXT_SWITCH_END => 0,
        EventType.ARRIVAL => 1,
        EventType.IO_COMPLETION => 2,
        EventType.PAGE_LOADED => 3,
        EventType.SLICE_END => 4,
        EventType.RESCHEDULE => 9,
        _ => 5
    };
}
