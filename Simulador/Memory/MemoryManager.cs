using Sim.Processes;

namespace Sim.Memory;

/// <summary>
/// Paginação com páginas e molduras de tamanho fixo, substituição global.
/// A falta de página é atendida em duas fases: Access() detecta a falta (sem alterar tabelas)
/// e LoadPage() é chamado quando o tempo de atendimento termina.
/// </summary>
public class MemoryManager
{
    public class AccessResult
    {
        public bool Hit { get; init; }
        public int Page { get; init; }
        public long Offset { get; init; }
        public int Frame { get; init; }
        public long PhysicalAddress { get; init; }
    }

    public class LoadResult
    {
        public int Frame { get; init; }
        public int VictimPid { get; init; }   // -1 se foi usada uma moldura livre
        public int VictimPage { get; init; }
        public bool Replaced => VictimPid >= 0;
    }

    private readonly Dictionary<int, Process> _processes = new();

    public MemoryManager(int pageSize, int totalFrames, IPageReplacementPolicy policy)
    {
        PageSize = pageSize;
        TotalFrames = totalFrames;
        ReplacementPolicy = policy;
        Frames = new Frame[totalFrames];
        for (int i = 0; i < totalFrames; i++) Frames[i] = new Frame(i);
    }

    public int PageSize { get; }
    public int TotalFrames { get; }
    public Frame[] Frames { get; }
    public IPageReplacementPolicy ReplacementPolicy { get; }
    public long Hits { get; private set; }
    public long Faults { get; private set; }
    public long Loads { get; private set; }
    public long Replacements { get; private set; }
    public long References => Hits + Faults;

    /// <summary>Cria a tabela de páginas do processo conforme o tamanho do seu espaço de endereçamento.</summary>
    public void RegisterProcess(Process p)
    {
        int pages = (int)Math.Max(1, (p.AddressSpaceSize + PageSize - 1) / PageSize);
        p.PCB.PageTable = new PageTable(pages);
        _processes[p.Pid] = p;
    }

    private int PageOf(Process p, long vaddr)
    {
        if (vaddr < 0) throw new InvalidAddressException("endereço negativo: " + vaddr);
        long page = vaddr / PageSize;
        if (vaddr >= p.AddressSpaceSize || page >= p.PCB.PageTable.Size)
            throw new InvalidAddressException($"endereço {vaddr} fora do espaço de endereçamento de {p.Label} ({p.AddressSpaceSize} bytes)");
        return (int)page;
    }

    /// <summary>Traduz sem efeitos colaterais: devolve o endereço físico, ou -1 se a página não estiver presente.</summary>
    public long TranslateAddress(Process p, long vaddr)
    {
        int page = PageOf(p, vaddr);
        PageTableEntry e = p.PCB.PageTable.GetEntry(page);
        if (!e.IsPresent) return -1;
        return (long)e.FrameNumber * PageSize + vaddr % PageSize;
    }

    /// <summary>Referência à memória: contabiliza acerto ou falta. Em caso de acerto, informa a política de substituição.</summary>
    public AccessResult Access(Process p, long vaddr)
    {
        int page = PageOf(p, vaddr);
        long offset = vaddr % PageSize;
        PageTableEntry e = p.PCB.PageTable.GetEntry(page);
        if (e.IsPresent)
        {
            Hits++;
            ReplacementPolicy.OnPageAccessed(e.FrameNumber);
            return new AccessResult { Hit = true, Page = page, Offset = offset, Frame = e.FrameNumber,
                                      PhysicalAddress = (long)e.FrameNumber * PageSize + offset };
        }
        Faults++;
        return new AccessResult { Hit = false, Page = page, Offset = offset, Frame = -1, PhysicalAddress = -1 };
    }

    /// <summary>Carrega a página: usa moldura livre (menor índice) ou escolhe vítima pela política ativa.</summary>
    public LoadResult LoadPage(Process p, int page)
    {
        PageTableEntry e = p.PCB.PageTable.GetEntry(page);
        if (e.IsPresent) return new LoadResult { Frame = e.FrameNumber, VictimPid = -1, VictimPage = -1 };

        int frameId = -1;
        foreach (Frame f in Frames)
            if (f.IsFree) { frameId = f.FrameId; break; }
        int victimPid = -1, victimPage = -1;
        if (frameId < 0)
        {
            frameId = ReplacementPolicy.SelectVictimFrame(Frames);
            Frame victim = Frames[frameId];
            victimPid = victim.OccupiedByProcessId;
            victimPage = victim.PageNumber;
            PageTableEntry ve = _processes[victimPid].PCB.PageTable.GetEntry(victimPage);
            ve.IsPresent = false;
            ve.FrameNumber = -1;
            Replacements++;
        }
        Frames[frameId].Occupy(p.Pid, page);
        e.FrameNumber = frameId;
        e.IsPresent = true;
        ReplacementPolicy.OnPageLoaded(frameId);
        Loads++;
        return new LoadResult { Frame = frameId, VictimPid = victimPid, VictimPage = victimPage };
    }

    /// <summary>Libera todas as molduras do processo (término). Retorna quantas foram liberadas.</summary>
    public int ReleaseProcess(int pid)
    {
        int freed = 0;
        foreach (Frame f in Frames)
        {
            if (!f.IsFree && f.OccupiedByProcessId == pid)
            {
                PageTableEntry e = _processes[pid].PCB.PageTable.GetEntry(f.PageNumber);
                e.IsPresent = false;
                e.FrameNumber = -1;
                ReplacementPolicy.OnFrameFreed(f.FrameId);
                f.Free();
                freed++;
            }
        }
        return freed;
    }
}
