namespace Sim.Processes;

/// <summary>
/// TCB. Campos e função no simulador:
///  - State: estado da thread; LogicalPC: índice da próxima operação do programa;
///  - Registers: R0 = unidades de CPU executadas, R1 = último endereço referenciado, R2 = operações concluídas;
///  - LogicalStack: quadros lógicos ("main()", tratador de falta de página, espera de E/S).
/// </summary>
public class ThreadControlBlock
{
    public ThreadControlBlock()
    {
        Registers["R0"] = 0;
        Registers["R1"] = 0;
        Registers["R2"] = 0;
    }

    public ThreadState State { get; set; } = ThreadState.NEW;
    public long LogicalPC { get; set; }
    public Dictionary<string, int> Registers { get; } = new();
    public Stack<string> LogicalStack { get; } = new();

    public void AddToRegister(string name, int delta) => Registers[name] = Registers.GetValueOrDefault(name) + delta;
}
