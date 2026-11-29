namespace Sim.Memory;

public class PageTableEntry
{
    public int FrameNumber { get; set; } = -1;
    public bool IsPresent { get; set; }
    public bool IsModified { get; set; }
}

/// <summary>Tabela de páginas de um processo: indica se a página está presente e em qual moldura.</summary>
public class PageTable
{
    private readonly PageTableEntry[] _entries;

    public PageTable(int numberOfPages)
    {
        _entries = new PageTableEntry[numberOfPages];
        for (int i = 0; i < numberOfPages; i++) _entries[i] = new PageTableEntry();
    }

    public int Size => _entries.Length;

    /// <summary>Retorna a entrada da página, ou null se o número estiver fora do espaço de endereçamento.</summary>
    public PageTableEntry GetEntry(int pageNumber) =>
        pageNumber >= 0 && pageNumber < _entries.Length ? _entries[pageNumber] : null;
}

/// <summary>Moldura da memória física.</summary>
public class Frame
{
    public Frame(int frameId) { FrameId = frameId; }
    public int FrameId { get; }
    public int OccupiedByProcessId { get; private set; } = -1;
    public int PageNumber { get; private set; } = -1;
    public bool IsFree { get; private set; } = true;

    public void Occupy(int pid, int page) { OccupiedByProcessId = pid; PageNumber = page; IsFree = false; }
    public void Free() { OccupiedByProcessId = -1; PageNumber = -1; IsFree = true; }
}

public class InvalidAddressException : Exception
{
    public InvalidAddressException(string message) : base(message) { }
}
