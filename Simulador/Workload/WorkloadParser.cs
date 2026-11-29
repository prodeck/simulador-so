using System.Globalization;
using System.Text;
using Sim.Processes;

namespace Sim.Workload;

public class WorkloadException : Exception
{
    public WorkloadException(string message) : base(message) { }
}

/// <summary>
/// Lê e valida a carga de trabalho (formato textual documentado no README).
/// Erros são reportados como "fonte:linha: mensagem".
/// </summary>
public class WorkloadParser
{
    public const long DefaultAddressSpace = 65536;

    private readonly string _source;
    private readonly ICollection<string> _devices;
    private int _lineNo;

    private WorkloadParser(string source, ICollection<string> devices)
    {
        _source = source;
        _devices = devices;
    }

    public static List<Process> ParseFile(string path, ICollection<string> devices) =>
        Parse(File.ReadAllText(path, Encoding.UTF8), path, devices);

    public static List<Process> Parse(string text, string source, ICollection<string> devices) =>
        new WorkloadParser(source, devices).DoParse(text);

    private WorkloadException Err(string msg) => new($"{_source}:{_lineNo}: {msg}");

    private int ParseInt(string tok, string what, int min)
    {
        if (!long.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v))
            throw Err($"{what} deve ser um número inteiro (recebido '{tok}')");
        if (v < min || v > int.MaxValue)
            throw Err($"{what} deve ser um inteiro >= {min} (recebido '{tok}')");
        return (int)v;
    }

    private List<Process> DoParse(string text)
    {
        var result = new List<Process>();
        var pids = new HashSet<int>();
        Process cur = null;
        int curStartLine = 0;
        var implicitOps = new List<Operation>();
        var tids = new HashSet<int>();
        List<Operation> threadOps = null;
        int threadId = -1;
        int threadStartLine = 0;

        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            _lineNo = i + 1;
            string line = lines[i];
            int hash = line.IndexOf('#');
            if (hash >= 0) line = line.Substring(0, hash);
            line = line.Trim();
            if (line.Length == 0) continue;
            string[] tok = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string kw = tok[0].ToUpperInvariant();

            switch (kw)
            {
                case "PROCESS":
                {
                    if (cur != null) throw Err($"PROCESS dentro de outro PROCESS (falta ENDPROCESS do processo da linha {curStartLine})");
                    if (tok.Length < 2) throw Err("uso: PROCESS <pid> ARRIVAL <t> PRIORITY <p> [SPACE <bytes>]");
                    int pid = ParseInt(tok[1], "pid", 1);
                    if (!pids.Add(pid)) throw Err("pid duplicado: " + pid);
                    long arrival = -1;
                    int priority = int.MinValue;
                    long space = DefaultAddressSpace;
                    if ((tok.Length - 2) % 2 != 0) throw Err("PROCESS espera pares chave/valor (ARRIVAL, PRIORITY, SPACE)");
                    for (int k = 2; k < tok.Length; k += 2)
                    {
                        switch (tok[k].ToUpperInvariant())
                        {
                            case "ARRIVAL": arrival = ParseInt(tok[k + 1], "ARRIVAL", 0); break;
                            case "PRIORITY": priority = ParseInt(tok[k + 1], "PRIORITY", 0); break;
                            case "SPACE": space = ParseInt(tok[k + 1], "SPACE", 1); break;
                            default: throw Err($"chave desconhecida em PROCESS: '{tok[k]}'");
                        }
                    }
                    if (arrival < 0) throw Err($"PROCESS {pid}: ARRIVAL é obrigatório");
                    if (priority == int.MinValue) throw Err($"PROCESS {pid}: PRIORITY é obrigatório");
                    cur = new Process(pid, arrival, priority, space);
                    curStartLine = _lineNo;
                    implicitOps = new List<Operation>();
                    tids = new HashSet<int>();
                    break;
                }
                case "THREAD":
                {
                    if (cur == null) throw Err("THREAD fora de um PROCESS");
                    if (threadOps != null) throw Err("THREAD dentro de outra THREAD (falta ENDTHREAD)");
                    if (implicitOps.Count > 0) throw Err("não é permitido misturar operações diretas e blocos THREAD no mesmo processo");
                    if (tok.Length != 2) throw Err("uso: THREAD <tid>");
                    threadId = ParseInt(tok[1], "tid", 1);
                    if (!tids.Add(threadId)) throw Err($"tid duplicado no processo {cur.Pid}: {threadId}");
                    threadOps = new List<Operation>();
                    threadStartLine = _lineNo;
                    break;
                }
                case "ENDTHREAD":
                {
                    if (threadOps == null) throw Err("ENDTHREAD sem THREAD");
                    if (threadOps.Count == 0) throw Err($"a thread {threadId} (linha {threadStartLine}) não possui operações");
                    _ = new SimThread(threadId, cur, threadOps);
                    threadOps = null;
                    break;
                }
                case "ENDPROCESS":
                {
                    if (cur == null) throw Err("ENDPROCESS sem PROCESS");
                    if (threadOps != null) throw Err($"falta ENDTHREAD da thread {threadId} (linha {threadStartLine})");
                    if (implicitOps.Count > 0)
                    {
                        if (tids.Count > 0) throw Err("não é permitido misturar operações diretas e blocos THREAD no mesmo processo");
                        _ = new SimThread(1, cur, implicitOps);
                    }
                    if (cur.Threads.Count == 0) throw Err($"o processo {cur.Pid} não possui threads nem operações");
                    result.Add(cur);
                    cur = null;
                    break;
                }
                default:
                {
                    if (cur == null) throw Err($"comando fora de PROCESS: '{tok[0]}'");
                    Operation op = ParseOp(tok);
                    if (threadOps != null) threadOps.Add(op);
                    else
                    {
                        if (tids.Count > 0) throw Err("não é permitido misturar operações diretas e blocos THREAD no mesmo processo");
                        implicitOps.Add(op);
                    }
                    break;
                }
            }
        }
        if (threadOps != null) throw new WorkloadException($"{_source}: ENDTHREAD ausente (thread iniciada na linha {threadStartLine})");
        if (cur != null) throw new WorkloadException($"{_source}: ENDPROCESS ausente (processo iniciado na linha {curStartLine})");
        if (result.Count == 0) throw new WorkloadException($"{_source}: a carga não define nenhum processo");
        return result;
    }

    private int ParseMode(string tok) => tok.ToUpperInvariant() switch
    {
        "R" => 4,
        "W" => 2,
        "RW" => 6,
        _ => throw Err($"modo inválido '{tok}' (use R, W ou RW)")
    };

    private Operation ParseOp(string[] t)
    {
        switch (t[0].ToUpperInvariant())
        {
            case "CPU":
                if (t.Length != 2) throw Err("uso: CPU <unidades>");
                return new Operation.Cpu(ParseInt(t[1], "duração do surto de CPU", 1));
            case "MEM":
            {
                if (t.Length != 2) throw Err("uso: MEM <endereço>");
                long addr;
                try
                {
                    addr = t[1].StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                        ? Convert.ToInt64(t[1].Substring(2), 16)
                        : long.Parse(t[1], NumberStyles.Integer, CultureInfo.InvariantCulture);
                }
                catch (Exception e) when (e is FormatException || e is OverflowException || e is ArgumentException)
                {
                    throw Err($"endereço inválido '{t[1]}'");
                }
                if (addr < 0) throw Err("endereço não pode ser negativo");
                return new Operation.Mem(addr);
            }
            case "IO":
            {
                if (t.Length < 3 || t.Length > 4) throw Err("uso: IO <dispositivo> BLOCKING|NONBLOCKING [unidades]");
                string dev = t[1].ToUpperInvariant();
                if (!_devices.Contains(dev))
                    throw Err($"dispositivo desconhecido '{t[1]}' (válidos: {string.Join(", ", _devices)})");
                string mode = t[2].ToUpperInvariant();
                if (mode != "BLOCKING" && mode != "NONBLOCKING")
                    throw Err($"modo de E/S inválido '{t[2]}' (use BLOCKING ou NONBLOCKING)");
                int units = t.Length == 4 ? ParseInt(t[3], "unidades de E/S", 1) : 1;
                return new Operation.Io(dev, mode == "BLOCKING", units);
            }
            case "WAITIO":
                if (t.Length != 1) throw Err("WAITIO não recebe argumentos");
                return new Operation.WaitIo();
            case "FILE":
                return ParseFileOp(t);
            default:
                throw Err($"comando desconhecido: '{t[0]}'");
        }
    }

    private Operation ParseFileOp(string[] t)
    {
        if (t.Length < 2) throw Err("uso: FILE <MKDIR|CREATE|OPEN|READ|WRITE|CLOSE|DELETE|LIST> ...");
        string sub = t[1].ToUpperInvariant();
        switch (sub)
        {
            case "MKDIR":
                if (t.Length != 3) throw Err("uso: FILE MKDIR <caminho>");
                return new Operation.FileOp(FileAction.MKDIR, t[2], null, 0, 0);
            case "CREATE":
            {
                if (t.Length < 3 || t.Length > 4) throw Err("uso: FILE CREATE <caminho> [R|W|RW]");
                int perms = t.Length == 4 ? ParseMode(t[3]) : 6;
                return new Operation.FileOp(FileAction.CREATE, t[2], null, perms, 0);
            }
            case "OPEN":
                if (t.Length != 6 || !t[4].Equals("AS", StringComparison.OrdinalIgnoreCase))
                    throw Err("uso: FILE OPEN <caminho> <R|W|RW> AS <apelido>");
                return new Operation.FileOp(FileAction.OPEN, t[2], t[5], ParseMode(t[3]), 0);
            case "READ":
            case "WRITE":
            {
                if (t.Length != 4) throw Err($"uso: FILE {sub} <apelido> <bytes>");
                int bytes = ParseInt(t[3], "bytes", 1);
                return new Operation.FileOp(sub == "READ" ? FileAction.READ : FileAction.WRITE, null, t[2], 0, bytes);
            }
            case "CLOSE":
                if (t.Length != 3) throw Err("uso: FILE CLOSE <apelido>");
                return new Operation.FileOp(FileAction.CLOSE, null, t[2], 0, 0);
            case "DELETE":
                if (t.Length != 3) throw Err("uso: FILE DELETE <caminho>");
                return new Operation.FileOp(FileAction.DELETE, t[2], null, 0, 0);
            case "LIST":
                if (t.Length != 3) throw Err("uso: FILE LIST <caminho>");
                return new Operation.FileOp(FileAction.LIST, t[2], null, 0, 0);
            default:
                throw Err($"operação de arquivo desconhecida: '{t[1]}'");
        }
    }
}

/// <summary>
/// Gera cargas sintéticas reprodutíveis: a mesma semente produz exatamente o mesmo texto.
/// Tipos: cpu (limitada por CPU), io (limitada por E/S) e mixed (mista, com memória).
/// (O gerador de números aleatórios do .NET difere do Java: a mesma semente não gera a mesma carga nas duas versões.)
/// </summary>
public static class WorkloadGenerator
{
    public static string Generate(string type, int processes, long seed)
    {
        if (type != "cpu" && type != "io" && type != "mixed")
            throw new WorkloadException($"tipo de carga inválido: '{type}' (use cpu, io ou mixed)");
        if (processes < 1 || processes > 1000)
            throw new WorkloadException("número de processos deve estar entre 1 e 1000");
        var rnd = new Random(unchecked((int)seed));
        var sb = new StringBuilder();
        sb.Append($"# carga gerada: tipo={type} processos={processes} seed={seed}\n");
        long arrival = 0;
        for (int pid = 1; pid <= processes; pid++)
        {
            arrival += rnd.Next(4);
            int priority = 1 + rnd.Next(5);
            sb.Append($"PROCESS {pid} ARRIVAL {arrival} PRIORITY {priority} SPACE 4096\n");
            int bursts = 2 + rnd.Next(3);
            for (int b = 0; b < bursts; b++)
            {
                int cpu = type switch
                {
                    "cpu" => 8 + rnd.Next(13),
                    "io" => 1 + rnd.Next(3),
                    _ => 2 + rnd.Next(8)
                };
                sb.Append($"  CPU {cpu}\n");
                if (type == "mixed")
                {
                    int refs = 1 + rnd.Next(3);
                    for (int r = 0; r < refs; r++) sb.Append($"  MEM {rnd.Next(4096)}\n");
                }
                if (b < bursts - 1)
                {
                    bool doIo = type == "io" || type == "mixed" || rnd.Next(4) == 0;
                    if (doIo)
                    {
                        string dev = rnd.Next(2) == 0 ? "DISK" : "TTY";
                        sb.Append($"  IO {dev} BLOCKING\n");
                    }
                }
            }
            sb.Append("ENDPROCESS\n");
        }
        return sb.ToString();
    }
}
