namespace Sim.Processes;

public enum OpKind { CPU, MEM, IO, WAITIO, FILE }

public enum FileAction { MKDIR, CREATE, OPEN, READ, WRITE, CLOSE, DELETE, LIST }

/// <summary>
/// Uma operação do "programa" de uma thread (lida do arquivo de carga).
/// Operações com Remaining > 0 consomem CPU; as demais (E/S, WAITIO) são instantâneas.
/// </summary>
public abstract class Operation
{
    public int Remaining { get; protected set; }
    public bool IsApplied { get; private set; }

    public abstract OpKind Kind { get; }
    public abstract string Describe();

    public void Consume(int ticks) => Remaining = Math.Max(0, Remaining - ticks);
    public void MarkApplied() => IsApplied = true;

    /// <summary>Surto de CPU.</summary>
    public class Cpu : Operation
    {
        public Cpu(int ticks) { Remaining = ticks; }
        public override OpKind Kind => OpKind.CPU;
        public override string Describe() => "CPU " + Remaining;
    }

    /// <summary>Referência à memória (consome 1 unidade de CPU quando a página está presente).</summary>
    public class Mem : Operation
    {
        public Mem(long address) { Address = address; Remaining = 1; }
        public long Address { get; }
        public override OpKind Kind => OpKind.MEM;
        public override string Describe() => "MEM " + Address;
    }

    /// <summary>Solicitação de E/S, bloqueante ou não.</summary>
    public class Io : Operation
    {
        public Io(string device, bool blocking, int units) { Device = device; IsBlocking = blocking; Units = units; }
        public string Device { get; }
        public bool IsBlocking { get; }
        public int Units { get; }
        public override OpKind Kind => OpKind.IO;
        public override string Describe() => "IO " + Device + (IsBlocking ? " BLOCKING" : " NONBLOCKING");
    }

    /// <summary>Espera (sem espera ativa) pelo resultado das E/S não bloqueantes pendentes.</summary>
    public class WaitIo : Operation
    {
        public override OpKind Kind => OpKind.WAITIO;
        public override string Describe() => "WAITIO";
    }

    /// <summary>Operação sobre o sistema de arquivos (custa 1 unidade de CPU).</summary>
    public class FileOp : Operation
    {
        public FileOp(FileAction action, string path, string handle, int mode, int bytes)
        {
            Action = action; Path = path; Handle = handle; Mode = mode; Bytes = bytes;
            Remaining = 1;
        }
        public FileAction Action { get; }
        public string Path { get; }
        public string Handle { get; }
        public int Mode { get; }
        public int Bytes { get; }
        public override OpKind Kind => OpKind.FILE;
        public override string Describe() =>
            "FILE " + Action + (Path != null ? " " + Path : "") + (Handle != null ? " " + Handle : "")
            + (Bytes > 0 ? " " + Bytes : "");
    }
}
