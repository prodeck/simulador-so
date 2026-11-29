using Sim.Cpu;
using Sim.Processes;
using static Sim.Tests.T;
using static Sim.Tests.TS;

namespace Sim.Tests;

public static class SchedulingTests
{
    private static SimThread MkThread(int pid, int tid, int prio)
    {
        var p = new Process(pid, 0, prio, 4096);
        return new SimThread(tid, p, new List<Operation> { new Operation.Cpu(1) });
    }

    private const string Two = "PROCESS 1 ARRIVAL 0 PRIORITY 3\n CPU 10\nENDPROCESS\nPROCESS 2 ARRIVAL 4 PRIORITY 1\n CPU 3\nENDPROCESS\n";

    public static void All()
    {
        Section("Escalonamento: ordenação das filas, quantum, prioridades");

        Test("FCFS seleciona pela ordem de entrada na fila de prontos", () =>
        {
            var s = new Scheduler { Policy = new FCFSPolicy() };
            SimThread a = MkThread(1, 1, 5), b = MkThread(2, 1, 1), c = MkThread(3, 1, 3);
            s.AddReadyThread(a); s.AddReadyThread(b); s.AddReadyThread(c);
            AssertTrue(ReferenceEquals(a, s.Schedule()), "1o");
            AssertTrue(ReferenceEquals(b, s.Schedule()), "2o");
            AssertTrue(ReferenceEquals(c, s.Schedule()), "3o");
            AssertTrue(!s.HasReady, "fila deve esvaziar");
        });

        Test("Prioridades: menor valor primeiro; empate pela ordem de entrada", () =>
        {
            var s = new Scheduler { Policy = new PriorityPolicy(false) };
            SimThread a = MkThread(1, 1, 3), b = MkThread(2, 1, 1), c = MkThread(3, 1, 1), d = MkThread(4, 1, 2);
            s.AddReadyThread(a); s.AddReadyThread(b); s.AddReadyThread(c); s.AddReadyThread(d);
            AssertTrue(ReferenceEquals(b, s.Schedule()), "prio 1 (entrou antes)");
            AssertTrue(ReferenceEquals(c, s.Schedule()), "prio 1 (entrou depois)");
            AssertTrue(ReferenceEquals(d, s.Schedule()), "prio 2");
            AssertTrue(ReferenceEquals(a, s.Schedule()), "prio 3");
        });

        Test("peek não remove da fila", () =>
        {
            var s = new Scheduler { Policy = new FCFSPolicy() };
            SimThread a = MkThread(1, 1, 1);
            s.AddReadyThread(a);
            AssertTrue(ReferenceEquals(a, s.Peek()), "peek");
            AssertEquals(1, s.Size, "tamanho após peek");
        });

        Test("troca da política em tempo de configuração, sem alterar código", () =>
        {
            foreach (string p in new[] { "fcfs", "rr", "priority", "priority-preemptive" })
            {
                var r = Run(Cfg(p), Small);
                AssertEquals(3, r.Summary.FinishedProcesses, "processos concluídos com " + p);
            }
        });

        Test("RoundRobin rejeita quantum inválido", () =>
            AssertThrows<ArgumentException>(() => new RoundRobinPolicy(0), "quantum 0"));

        Test("RR: término de quantum gera QUANTUM_EXPIRATION e PREEMPTION quando há outro pronto", () =>
        {
            var c = Cfg("rr"); c.Quantum = 2;
            var r = Run(c, "PROCESS 1 ARRIVAL 0 PRIORITY 1\n CPU 5\nENDPROCESS\nPROCESS 2 ARRIVAL 0 PRIORITY 1\n CPU 5\nENDPROCESS\n");
            var log = r.Logger.Lines;
            AssertTrue(Count(log, "QUANTUM_EXPIRATION") >= 4, "quantum deve expirar várias vezes");
            AssertTrue(Find(log, "PREEMPTION", "P1.T1", "RUNNING->READY") != null, "P1 deve ser preemptada");
            AssertTrue(r.Summary.Preemptions >= 4, "preempções contabilizadas");
        });

        Test("RR: sozinha na CPU, a thread continua após o quantum sem troca de contexto", () =>
        {
            var c = Cfg("rr"); c.Quantum = 2;
            var r = Run(c, "PROCESS 1 ARRIVAL 0 PRIORITY 1\n CPU 7\nENDPROCESS\n");
            AssertEquals(0, r.Summary.ContextSwitches, "sem trocas");
            AssertEquals(0, r.Summary.Preemptions, "sem preempções");
            AssertEquals(7L, r.Summary.Makespan, "tempo total");
            AssertTrue(Count(r.Logger.Lines, "QUANTUM_EXPIRATION") >= 3, "quantum expira mesmo sem preempção");
        });

        Test("Prioridades preemptiva: processo mais prioritário toma a CPU na chegada", () =>
        {
            var r = Run(Cfg("priority-preemptive"), Two);
            var p1 = r.Kernel.Processes[0];
            var p2 = r.Kernel.Processes[1];
            AssertEquals(7L, p2.FinishTime, "P2 termina em 7 (preemptou em 4)");
            AssertEquals(13L, p1.FinishTime, "P1 termina em 13");
            AssertEquals(1, r.Summary.Preemptions, "uma preempção");
            AssertEquals(0L, p2.Threads[0].WaitingTime, "P2 não espera");
            AssertEquals(3L, p1.Threads[0].WaitingTime, "P1 espera 3");
        });

        Test("Prioridades NÃO preemptiva: o mais prioritário espera o término da execução corrente", () =>
        {
            var r = Run(Cfg("priority"), Two);
            AssertEquals(10L, r.Kernel.Processes[0].FinishTime, "P1 não é interrompida");
            AssertEquals(13L, r.Kernel.Processes[1].FinishTime, "P2 só roda depois");
            AssertEquals(0, r.Summary.Preemptions, "nenhuma preempção");
        });

        Test("troca de contexto: contagem e custo acumulado; CPU não executa carga durante a troca", () =>
        {
            var c = Cfg("rr"); c.Quantum = 2; c.ContextSwitchCost = 3;
            var r = Run(c, "PROCESS 1 ARRIVAL 0 PRIORITY 1\n CPU 4\nENDPROCESS\nPROCESS 2 ARRIVAL 0 PRIORITY 1\n CPU 4\nENDPROCESS\n");
            // P1[0-2] troca(2-5) P2[5-7] troca(7-10) P1[10-12] troca(12-15) P2[15-17]
            AssertEquals(3, r.Summary.ContextSwitches, "trocas");
            AssertEquals(9L, r.Summary.CpuOverhead, "sobrecarga total");
            AssertEquals(8L, r.Summary.CpuBusy, "carga útil");
            AssertEquals(17L, r.Summary.Makespan, "tempo total = útil + sobrecarga");
            AssertTrue(Find(r.Logger.Lines, "CONTEXT_SWITCH_START", "custo=3") != null, "início da troca registrado");
            AssertTrue(Find(r.Logger.Lines, "t=000005", "CONTEXT_SWITCH_END") != null, "fim da troca em t=5");
        });

        Test("empate determinístico: chegadas simultâneas respeitam pid", () =>
        {
            string w = "PROCESS 2 ARRIVAL 0 PRIORITY 1\n CPU 2\nENDPROCESS\nPROCESS 1 ARRIVAL 0 PRIORITY 1\n CPU 2\nENDPROCESS\n";
            var log = Run(Cfg("fcfs"), w).Logger.Lines;
            int i1 = IndexOf(log, "DISPATCH", "P1.T1");
            AssertTrue(i1 >= 0 && i1 < IndexOf(log, "DISPATCH", "P2.T1"), "P1 deve ser despachado antes de P2 (mesma chegada, pid menor)");
        });

        Test("threads: bloqueio de uma thread libera a CPU para outra thread do mesmo processo", () =>
        {
            string w = "PROCESS 1 ARRIVAL 0 PRIORITY 1\n THREAD 1\n  CPU 1\n  IO DISK BLOCKING\n  CPU 1\n ENDTHREAD\n THREAD 2\n  CPU 5\n ENDTHREAD\nENDPROCESS\n";
            var log = Run(Cfg("fcfs"), w).Logger.Lines;
            int block = IndexOf(log, "BLOCK", "P1.T1");
            int t2 = IndexOf(log, "DISPATCH", "P1.T2");
            AssertTrue(block >= 0 && t2 > block, "T2 deve ser despachada após T1 bloquear");
            AssertTrue(Find(log, "P1.T1", "RUNNING->BLOCKED; P1 RUNNING->READY") != null, "processo fica READY pois T2 está pronta");
        });
    }
}
