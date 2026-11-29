using System.Text;
using Sim.Memory;
using Sim.Processes;
using static Sim.Tests.T;
using static Sim.Tests.TS;

namespace Sim.Tests;

public static class MemoryTests
{
    private static string Belady()
    {
        var sb = new StringBuilder("PROCESS 1 ARRIVAL 0 PRIORITY 1 SPACE 1000\n");
        foreach (int p in new[] { 1, 2, 3, 4, 1, 2, 5, 1, 2, 3, 4, 5 }) sb.Append(" MEM ").Append(p * 100).Append('\n');
        return sb.Append("ENDPROCESS\n").ToString();
    }

    private static long Faults(string repl, int frames)
    {
        var c = Cfg("fcfs"); c.PageSize = 100; c.Frames = frames; c.Replacement = repl;
        return Run(c, Belady()).Summary.PageFaults;
    }

    public static void All()
    {
        Section("Memória paginada: tradução, falta de página, FIFO");

        Test("tradução: endereço virtual -> página/deslocamento -> endereço físico", () =>
        {
            var m = new MemoryManager(256, 4, new FIFOReplacement());
            var p = new Process(1, 0, 1, 2048);
            m.RegisterProcess(p);
            AssertEquals(-1L, m.TranslateAddress(p, 700), "página ausente");
            m.LoadPage(p, 2);                     // 700 / 256 = página 2, deslocamento 188
            AssertEquals(188L, m.TranslateAddress(p, 700), "moldura 0, deslocamento 188");
            AssertTrue(p.PCB.PageTable.GetEntry(2).IsPresent, "bit de presença");
            AssertEquals(0, p.PCB.PageTable.GetEntry(2).FrameNumber, "moldura registrada");
        });

        Test("acerto x falta são contabilizados", () =>
        {
            var m = new MemoryManager(100, 2, new FIFOReplacement());
            var p = new Process(1, 0, 1, 1000);
            m.RegisterProcess(p);
            AssertTrue(!m.Access(p, 150).Hit, "primeira referência é falta");
            m.LoadPage(p, 1);
            AssertTrue(m.Access(p, 150).Hit, "segunda referência é acerto");
            AssertEquals(1L, m.Faults, "faltas");
            AssertEquals(1L, m.Hits, "acertos");
        });

        Test("endereço fora do espaço de endereçamento é rejeitado", () =>
        {
            var m = new MemoryManager(100, 2, new FIFOReplacement());
            var p = new Process(1, 0, 1, 1000);
            m.RegisterProcess(p);
            AssertThrows<InvalidAddressException>(() => m.Access(p, 1000), "limite");
            AssertThrows<InvalidAddressException>(() => m.Access(p, -1), "negativo");
        });

        Test("FIFO: vítima é a página carregada há mais tempo, mesmo que tenha sido acessada depois", () =>
        {
            var m = new MemoryManager(100, 2, new FIFOReplacement());
            var p = new Process(1, 0, 1, 1000);
            m.RegisterProcess(p);
            m.LoadPage(p, 0); m.LoadPage(p, 1);
            m.Access(p, 0);                       // acerto na página 0 não altera a ordem FIFO
            var r = m.LoadPage(p, 2);
            AssertTrue(r.Replaced && r.VictimPage == 0, "vítima deve ser a página 0");
            AssertTrue(!p.PCB.PageTable.GetEntry(0).IsPresent, "tabela da vítima atualizada");
            AssertEquals(1L, m.Replacements, "substituições");
        });

        Test("LRU: vítima é a menos recentemente usada", () =>
        {
            var m = new MemoryManager(100, 2, new LRUReplacement());
            var p = new Process(1, 0, 1, 1000);
            m.RegisterProcess(p);
            m.LoadPage(p, 0); m.LoadPage(p, 1);
            m.Access(p, 0);
            var r = m.LoadPage(p, 2);
            AssertEquals(1, r.VictimPage, "vítima deve ser a página 1");
        });

        Test("falta de página bloqueia a thread e a carga a devolve ao estado pronto (log)", () =>
        {
            var c = Cfg("fcfs"); c.PageFaultTime = 5;
            var log = Run(c, "PROCESS 1 ARRIVAL 0 PRIORITY 1\n MEM 0\n CPU 1\nENDPROCESS\n").Logger.Lines;
            int fault = IndexOf(log, "PAGE_FAULT");
            int block = IndexOf(log, "BLOCK", "RUNNING->BLOCKED");
            int loaded = IndexOf(log, "t=000005", "PAGE_LOADED");
            int unblock = IndexOf(log, "t=000005", "UNBLOCK", "BLOCKED->READY");
            AssertTrue(fault >= 0 && block > fault && loaded > block && unblock > loaded, "sequência falta -> bloqueio -> carga -> pronto");
        });

        Test("falta com CPU livre: enquanto uma thread espera a página, outra executa", () =>
        {
            var c = Cfg("fcfs"); c.PageFaultTime = 10;
            string w = "PROCESS 1 ARRIVAL 0 PRIORITY 1\n MEM 0\nENDPROCESS\nPROCESS 2 ARRIVAL 0 PRIORITY 1\n CPU 6\nENDPROCESS\n";
            var r = Run(c, w);
            AssertTrue(Find(r.Logger.Lines, "DISPATCH", "P2.T1") != null, "P2 usa a CPU durante a falta de P1");
            AssertEquals(11L, r.Summary.Makespan, "P1: 10 (carga) + 1 (acesso)");
        });

        Test("Belady com FIFO (3 molduras = 9 faltas, 4 molduras = 10 faltas)", () =>
        {
            AssertEquals(9L, Faults("fifo", 3), "FIFO 3");
            AssertEquals(10L, Faults("fifo", 4), "FIFO 4 (anomalia)");
        });

        Test("LRU não sofre a anomalia (3 = 10 faltas, 4 = 8 faltas)", () =>
        {
            AssertEquals(10L, Faults("lru", 3), "LRU 3");
            AssertEquals(8L, Faults("lru", 4), "LRU 4");
        });

        Test("término do processo libera suas molduras", () =>
        {
            var r = Run(Cfg("fcfs"), "PROCESS 1 ARRIVAL 0 PRIORITY 1\n MEM 0\n MEM 300\nENDPROCESS\n");
            foreach (var f in r.Kernel.MemoryManager.Frames) AssertTrue(f.IsFree, $"moldura {f.FrameId} deveria estar livre");
            AssertTrue(Find(r.Logger.Lines, "recursos liberados: 2 moldura(s)") != null, "log informa a liberação");
        });

        Test("referência inválida encerra a thread com erro registrado", () =>
        {
            var r = Run(Cfg("fcfs"), "PROCESS 1 ARRIVAL 0 PRIORITY 1 SPACE 512\n MEM 9999\n CPU 5\nENDPROCESS\n");
            AssertTrue(Find(r.Logger.Lines, "ERRO", "fora do espaço") != null, "erro no log");
            AssertEquals(1, r.Summary.FinishedProcesses, "processo é finalizado");
        });
    }
}
