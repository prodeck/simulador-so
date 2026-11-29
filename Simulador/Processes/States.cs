namespace Sim.Processes;

public enum ThreadState { NEW, READY, RUNNING, BLOCKED, TERMINATED }

public enum ProcessState { NEW, READY, RUNNING, BLOCKED, TERMINATED }

public static class StateExtensions
{
    /// <summary>Transições legais do ciclo de vida de uma thread.</summary>
    public static bool CanGoTo(this ThreadState current, ThreadState to) => current switch
    {
        ThreadState.NEW => to == ThreadState.READY,
        ThreadState.READY => to == ThreadState.RUNNING,
        ThreadState.RUNNING => to == ThreadState.READY || to == ThreadState.BLOCKED || to == ThreadState.TERMINATED,
        ThreadState.BLOCKED => to == ThreadState.READY,
        _ => false
    };

    /// <summary>Transições legais do estado de um processo (derivado do estado de suas threads).</summary>
    public static bool CanGoTo(this ProcessState current, ProcessState to) => current switch
    {
        ProcessState.NEW => to == ProcessState.READY,
        ProcessState.READY => to == ProcessState.RUNNING,
        ProcessState.RUNNING => to == ProcessState.READY || to == ProcessState.BLOCKED || to == ProcessState.TERMINATED,
        ProcessState.BLOCKED => to == ProcessState.READY,
        _ => false
    };
}
