namespace Sim.Memory;

/// <summary>Política de substituição de páginas substituível (FIFO é o requisito; LRU é extensão).</summary>
public interface IPageReplacementPolicy
{
    string Name { get; }
    /// <summary>Uma página foi carregada na moldura.</summary>
    void OnPageLoaded(int frameId);
    /// <summary>Uma referência atingiu a página residente na moldura (acerto).</summary>
    void OnPageAccessed(int frameId);
    /// <summary>A moldura foi liberada (término de processo).</summary>
    void OnFrameFreed(int frameId);
    /// <summary>Escolhe e retira a moldura vítima.</summary>
    int SelectVictimFrame(Frame[] physicalFrames);
}

/// <summary>FIFO: a vítima é a moldura carregada há mais tempo. Acertos não alteram a ordem.</summary>
public class FIFOReplacement : IPageReplacementPolicy
{
    private readonly LinkedList<int> _fifo = new();

    public string Name => "FIFO";
    public void OnPageLoaded(int frameId) => _fifo.AddLast(frameId);
    public void OnPageAccessed(int frameId) { /* FIFO ignora acessos */ }
    public void OnFrameFreed(int frameId) => _fifo.Remove(frameId);

    public int SelectVictimFrame(Frame[] physicalFrames)
    {
        if (_fifo.Count == 0) throw new InvalidOperationException("FIFO sem moldura candidata");
        int v = _fifo.First.Value;
        _fifo.RemoveFirst();
        return v;
    }
}

/// <summary>LRU (extensão): a vítima é a moldura menos recentemente referenciada.</summary>
public class LRUReplacement : IPageReplacementPolicy
{
    private readonly LinkedList<int> _order = new(); // início = menos recente

    public string Name => "LRU";
    public void OnPageLoaded(int frameId) { _order.Remove(frameId); _order.AddLast(frameId); }
    public void OnPageAccessed(int frameId) { _order.Remove(frameId); _order.AddLast(frameId); }
    public void OnFrameFreed(int frameId) => _order.Remove(frameId);

    public int SelectVictimFrame(Frame[] physicalFrames)
    {
        if (_order.Count == 0) throw new InvalidOperationException("LRU sem moldura candidata");
        int v = _order.First.Value;
        _order.RemoveFirst();
        return v;
    }
}
