namespace Sim.Fs;

/// <summary>Operação inválida sobre o sistema de arquivos (detectada e registrada pelo simulador).</summary>
public class FsException : Exception
{
    public FsException(string message) : base(message) { }
}

/// <summary>Nó-i simplificado: nome, tipo, permissões e instantes lógicos de criação e modificação.</summary>
public abstract class FileSystemNode
{
    public const int PermRead = 4;
    public const int PermWrite = 2;

    protected FileSystemNode(string name, long now, int permissions)
    {
        Name = name;
        CreationTime = now;
        ModificationTime = now;
        Permissions = permissions;
    }

    public abstract bool IsDirectory { get; }
    public string Name { get; }
    public long CreationTime { get; }
    public long ModificationTime { get; private set; }
    public int Permissions { get; set; }
    public DirectoryNode Parent { get; internal set; }

    public void Touch(long now) => ModificationTime = now;
}

public class DirectoryNode : FileSystemNode
{
    private readonly Dictionary<string, FileSystemNode> _byName = new();
    private readonly List<FileSystemNode> _ordered = new(); // preserva a ordem de criação na listagem

    public DirectoryNode(string name, long now, int permissions) : base(name, now, permissions) { }

    public override bool IsDirectory => true;
    public IReadOnlyList<FileSystemNode> Children => _ordered;
    public bool IsEmpty => _ordered.Count == 0;

    public void AddChild(FileSystemNode node)
    {
        _byName[node.Name] = node;
        _ordered.Add(node);
        node.Parent = this;
    }

    public FileSystemNode RemoveChild(string name)
    {
        if (!_byName.TryGetValue(name, out FileSystemNode n)) return null;
        _byName.Remove(name);
        _ordered.Remove(n);
        n.Parent = null;
        return n;
    }

    public FileSystemNode GetChild(string name) => _byName.GetValueOrDefault(name);
}

/// <summary>FCB: identificador, tamanho e a cadeia de blocos de dados (alocação encadeada).</summary>
public class FileControlBlock
{
    public FileControlBlock(int fileId) { FileId = fileId; }
    public int FileId { get; }
    public List<int> AllocatedBlocks { get; } = new();
    public int FileSize { get; set; }
}

public class FileNode : FileSystemNode
{
    public FileNode(string name, long now, int permissions, FileControlBlock fcb) : base(name, now, permissions)
    {
        Fcb = fcb;
    }

    public override bool IsDirectory => false;
    public FileControlBlock Fcb { get; }
    public int Size => Fcb.FileSize;
}

/// <summary>Descritor local ao processo, associado a uma entrada da tabela global de arquivos abertos.</summary>
public class FileDescriptor
{
    public FileDescriptor(int descriptorId, int globalTableIndex, int mode)
    {
        DescriptorId = descriptorId;
        GlobalTableIndex = globalTableIndex;
        Mode = mode;
    }

    public int DescriptorId { get; }
    public int GlobalTableIndex { get; }
    public int Mode { get; }
    public long CurrentOffset { get; private set; }

    public void Advance(long n) => CurrentOffset += n;
}

/// <summary>Tabela global de arquivos abertos (compartilhada por todos os processos).</summary>
public class GlobalOpenFileTable
{
    private readonly Dictionary<int, FileNode> _openEntries = new();
    private int _nextIndex = 1;

    public int Size => _openEntries.Count;

    public int RegisterOpen(FileNode file)
    {
        int idx = _nextIndex++;
        _openEntries[idx] = file;
        return idx;
    }

    public void UnregisterOpen(int index)
    {
        if (!_openEntries.Remove(index)) throw new FsException("entrada global inexistente: " + index);
    }

    public FileNode Get(int index) => _openEntries.GetValueOrDefault(index);

    public bool IsOpen(FileNode file) => _openEntries.Values.Any(f => ReferenceEquals(f, file));
}
