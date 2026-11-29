using Sim.Core;
using Sim.Processes;

namespace Sim.Cpu;

/// <summary>Estado da CPU simulada: thread corrente, fatia em andamento, quantum restante e contadores.</summary>
public class CPU
{
    public enum CpuState { IDLE, SWITCHING, RUNNING }

    public CPU(int contextSwitchCost) { ContextSwitchCost = contextSwitchCost; }

    public CpuState State { get; private set; } = CpuState.IDLE;
    public SimThread CurrentThread { get; private set; }
    public SimThread LastThread { get; private set; }
    public int ContextSwitchCost { get; }

    public long SliceStart { get; private set; }
    public Event SliceEvent { get; private set; }
    public int QuantumLeft { get; set; }

    public long BusyTime { get; private set; }      // unidades de CPU executando carga útil
    public long OverheadTime { get; private set; }  // tempo gasto em trocas de contexto
    public int ContextSwitches { get; private set; }

    public bool IsIdle => State == CpuState.IDLE;
    public bool IsRunning => State == CpuState.RUNNING;
    public bool IsSwitching => State == CpuState.SWITCHING;
    public bool HasPendingSlice => SliceEvent != null;

    /// <summary>
    /// Entrega a CPU a uma thread. Há troca de contexto quando a thread difere da última que executou
    /// (o primeiro despacho não tem custo). Retorna true se uma troca de contexto foi iniciada.
    /// </summary>
    public bool Dispatch(SimThread thread)
    {
        bool needsSwitch = LastThread != null && LastThread != thread;
        CurrentThread = thread;
        LastThread = thread;
        if (needsSwitch)
        {
            State = CpuState.SWITCHING;
            ContextSwitches++;
            OverheadTime += ContextSwitchCost;
        }
        else
        {
            State = CpuState.RUNNING;
        }
        return needsSwitch;
    }

    public void FinishSwitch() => State = CpuState.RUNNING;

    /// <summary>Retira a thread corrente da CPU (preempção) e a devolve.</summary>
    public SimThread Preempt()
    {
        SimThread t = CurrentThread;
        Release();
        return t;
    }

    public void Release()
    {
        CurrentThread = null;
        SliceEvent = null;
        State = CpuState.IDLE;
    }

    public void BeginSlice(long now, Event e) { SliceStart = now; SliceEvent = e; }
    public void EndSlice() => SliceEvent = null;
    public void AddBusy(long ticks) => BusyTime += ticks;
}
