using Sim.Processes;

namespace Sim.Fs;

/// <summary>
/// Sistema de arquivos hierárquico em memória, com alocação ENCADEADA de blocos.
/// Cada bloco reserva PointerSize bytes para o ponteiro do próximo bloco, logo
/// a capacidade útil por bloco é (blockSize - PointerSize).
/// </summary>
public class FileSystem
{
    public const int PointerSize = 4;

    private readonly int _totalBlocks;
    private readonly bool[] _used;
    private readonly Func<long> _clock;
    private int _nextFileId = 1;

    public FileSystem(int totalBlocks, int blockSize, Func<long> clock)
    {
        _totalBlocks = totalBlocks;
        BlockSize = blockSize;
        _used = new bool[totalBlocks];
        _clock = clock;
        Root = new DirectoryNode("/", clock(), FileSystemNode.PermRead | FileSystemNode.PermWrite);
    }

    public int BlockSize { get; }
    public DirectoryNode Root { get; }
    public GlobalOpenFileTable GlobalTable { get; } = new();

    // ---------- caminhos ----------
    private static List<string> Split(string path)
    {
        if (path == null || !path.StartsWith("/"))
            throw new FsException("o caminho deve ser absoluto (iniciar com '/'): " + path);
        var parts = new List<string>();
        foreach (string s in path.Split('/'))
        {
            if (s.Length == 0) continue;
            if (s == "." || s == "..") throw new FsException("'.' e '..' não são suportados: " + path);
            parts.Add(s);
        }
        return parts;
    }

    public FileSystemNode Lookup(string path)
    {
        FileSystemNode cur = Root;
        foreach (string part in Split(path))
        {
            if (cur is not DirectoryNode dir)
                throw new FsException($"'{cur.Name}' não é um diretório (caminho {path})");
            cur = dir.GetChild(part);
            if (cur == null) return null;
        }
        return cur;
    }

    private FileSystemNode CreateNode(string path, bool isDir, int perms)
    {
        List<string> parts = Split(path);
        if (parts.Count == 0) throw new FsException("o diretório raiz já existe");
        DirectoryNode parent = Root;
        for (int i = 0; i < parts.Count - 1; i++)
        {
            FileSystemNode n = parent.GetChild(parts[i]);
            if (n == null) throw new FsException($"diretório pai inexistente: {parts[i]} (caminho {path})");
            if (!n.IsDirectory) throw new FsException($"'{parts[i]}' não é um diretório (caminho {path})");
            parent = (DirectoryNode)n;
        }
        string name = parts[parts.Count - 1];
        if (parent.GetChild(name) != null) throw new FsException("já existe: " + path);
        long now = _clock();
        FileSystemNode node = isDir
            ? new DirectoryNode(name, now, perms)
            : new FileNode(name, now, perms, new FileControlBlock(_nextFileId++));
        parent.AddChild(node);
        parent.Touch(now);
        return node;
    }

    // ---------- operações ----------
    public DirectoryNode Mkdir(string path) =>
        (DirectoryNode)CreateNode(path, true, FileSystemNode.PermRead | FileSystemNode.PermWrite);

    public FileNode CreateFile(string path, int perms) => (FileNode)CreateNode(path, false, perms);

    public FileDescriptor Open(ProcessControlBlock pcb, string path, int mode)
    {
        FileSystemNode n = Lookup(path);
        if (n == null) throw new FsException("caminho inexistente: " + path);
        if (n.IsDirectory) throw new FsException("é um diretório, não um arquivo: " + path);
        if ((mode & ~n.Permissions) != 0)
            throw new FsException($"permissão negada em {path} (acesso incompatível com as permissões do arquivo)");
        int idx = GlobalTable.RegisterOpen((FileNode)n);
        var fd = new FileDescriptor(pcb.AllocateDescriptorId(), idx, mode);
        pcb.OpenFileTable[fd.DescriptorId] = fd;
        return fd;
    }

    private static FileDescriptor Descriptor(ProcessControlBlock pcb, int fdId)
    {
        if (!pcb.OpenFileTable.TryGetValue(fdId, out FileDescriptor fd))
            throw new FsException($"descritor {fdId} inválido (arquivo fechado ou nunca aberto)");
        return fd;
    }

    /// <summary>Lê até "bytes" bytes; retorna quantos foram efetivamente lidos (0 no fim do arquivo).</summary>
    public int Read(ProcessControlBlock pcb, int fdId, int bytes)
    {
        FileDescriptor fd = Descriptor(pcb, fdId);
        if ((fd.Mode & FileSystemNode.PermRead) == 0)
            throw new FsException($"descritor {fdId} aberto sem permissão de leitura");
        FileNode f = GlobalTable.Get(fd.GlobalTableIndex);
        long avail = Math.Max(0, f.Size - fd.CurrentOffset);
        int n = (int)Math.Min(bytes, avail);
        fd.Advance(n);
        return n;
    }

    /// <summary>Escreve na posição corrente, estendendo o arquivo e alocando blocos conforme necessário.</summary>
    public int Write(ProcessControlBlock pcb, int fdId, int bytes)
    {
        FileDescriptor fd = Descriptor(pcb, fdId);
        if ((fd.Mode & FileSystemNode.PermWrite) == 0)
            throw new FsException($"descritor {fdId} aberto sem permissão de escrita");
        FileNode f = GlobalTable.Get(fd.GlobalTableIndex);
        long end = fd.CurrentOffset + bytes;
        long newSize = Math.Max(f.Size, end);
        int usable = BlockSize - PointerSize;
        int needBlocks = (int)((newSize + usable - 1) / usable);
        int extra = needBlocks - f.Fcb.AllocatedBlocks.Count;
        if (extra > FreeBlocks()) throw new FsException($"disco cheio: faltam {extra - FreeBlocks()} bloco(s)");
        for (int i = 0; i < extra; i++) f.Fcb.AllocatedBlocks.Add(AllocateBlock());
        f.Fcb.FileSize = (int)newSize;
        f.Touch(_clock());
        fd.Advance(bytes);
        return bytes;
    }

    public void Close(ProcessControlBlock pcb, int fdId)
    {
        if (!pcb.OpenFileTable.Remove(fdId, out FileDescriptor fd))
            throw new FsException($"descritor {fdId} inválido (já fechado ou nunca aberto)");
        GlobalTable.UnregisterOpen(fd.GlobalTableIndex);
    }

    public void Remove(string path)
    {
        FileSystemNode n = Lookup(path);
        if (n == null) throw new FsException("caminho inexistente: " + path);
        if (ReferenceEquals(n, Root)) throw new FsException("o diretório raiz não pode ser removido");
        if (n.IsDirectory)
        {
            if (!((DirectoryNode)n).IsEmpty) throw new FsException("diretório não vazio: " + path);
        }
        else
        {
            var f = (FileNode)n;
            if (GlobalTable.IsOpen(f)) throw new FsException("arquivo em uso (aberto): " + path);
            foreach (int b in f.Fcb.AllocatedBlocks) _used[b] = false;
            f.Fcb.AllocatedBlocks.Clear();
        }
        DirectoryNode parent = n.Parent;
        parent.RemoveChild(n.Name);
        parent.Touch(_clock());
    }

    public List<string> ListDirectory(string path)
    {
        FileSystemNode n = Lookup(path);
        if (n == null) throw new FsException("caminho inexistente: " + path);
        if (!n.IsDirectory) throw new FsException("não é um diretório: " + path);
        var output = new List<string>();
        foreach (FileSystemNode c in ((DirectoryNode)n).Children)
            output.Add(c.IsDirectory ? c.Name + "/" : $"{c.Name} ({((FileNode)c).Size} bytes)");
        return output;
    }

    /// <summary>Fecha todos os descritores do processo (no término). Retorna quantos foram fechados.</summary>
    public int CloseAll(ProcessControlBlock pcb)
    {
        int n = 0;
        foreach (FileDescriptor fd in pcb.OpenFileTable.Values.ToList())
        {
            Close(pcb, fd.DescriptorId);
            n++;
        }
        pcb.ClearHandles();
        return n;
    }

    // ---------- blocos ----------
    private int AllocateBlock()
    {
        for (int i = 0; i < _totalBlocks; i++)
        {
            if (!_used[i]) { _used[i] = true; return i; }
        }
        throw new FsException("disco cheio");
    }

    public int FreeBlocks() => _used.Count(u => !u);
}
