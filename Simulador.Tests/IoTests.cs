using static Sim.Tests.T;
using static Sim.Tests.TS;

namespace Sim.Tests;

public static class IoTests
{
    public static void All()
    {
        Section("Entrada e saída: bloqueio, interrupção, filas por dispositivo");

        Test("E/S bloqueante tira a thread da CPU e a conclusão a devolve ao estado pronto", () =>
        {
            var c = Cfg("fcfs"); c.BlockDeviceTime = 6;
            string w = "PROCESS 1 ARRIVAL 0 PRIORITY 1\n CPU 2\n IO DISK BLOCKING\n CPU 1\nENDPROCESS\nPROCESS 2 ARRIVAL 0 PRIORITY 1\n CPU 10\nENDPROCESS\n";
            var log = Run(c, w).Logger.Lines;
            int req = IndexOf(log, "IO_REQUEST", "P1.T1");
            int blk = IndexOf(log, "BLOCK", "P1.T1");
            int p2 = IndexOf(log, "DISPATCH", "P2.T1");
            int irq = IndexOf(log, "t=000008", "IO_COMPLETION", "interrupção");
            int back = IndexOf(log, "t=000008", "UNBLOCK", "P1.T1", "BLOCKED->READY");
            AssertTrue(req >= 0 && blk > req, "requisição e bloqueio");
            AssertTrue(p2 > blk, "outra thread usa a CPU durante a E/S");
            AssertTrue(irq >= 0 && back > irq, "interrupção seguida do retorno à fila de prontos");
        });

        Test("thread bloqueada não consome CPU (CPU ociosa durante a E/S)", () =>
        {
            var c = Cfg("fcfs"); c.BlockDeviceTime = 6;
            var r = Run(c, "PROCESS 1 ARRIVAL 0 PRIORITY 1\n CPU 2\n IO DISK BLOCKING\n CPU 1\nENDPROCESS\n");
            AssertEquals(3L, r.Summary.CpuBusy, "só 3 unidades de CPU útil");
            AssertEquals(6L, r.Summary.CpuIdle, "6 unidades ociosas durante a E/S");
            AssertEquals(9L, r.Summary.Makespan, "2 + 6 + 1");
        });

        Test("cada dispositivo tem fila FCFS própria; tempos de serviço distintos", () =>
        {
            var c = Cfg("fcfs"); c.BlockDeviceTime = 5; c.CharDeviceTime = 1;
            string w = "PROCESS 1 ARRIVAL 0 PRIORITY 1\n IO DISK BLOCKING\nENDPROCESS\n"
                     + "PROCESS 2 ARRIVAL 0 PRIORITY 1\n IO DISK BLOCKING\nENDPROCESS\n"
                     + "PROCESS 3 ARRIVAL 0 PRIORITY 1\n IO TTY BLOCKING\nENDPROCESS\n";
            var p = Run(c, w).Kernel.Processes;
            AssertEquals(5L, p[0].FinishTime, "P1 atendido primeiro no disco");
            AssertEquals(10L, p[1].FinishTime, "P2 espera na fila do disco");
            AssertEquals(1L, p[2].FinishTime, "P3 usa o TTY em paralelo");
        });

        Test("dispositivo de bloco: tempo proporcional às unidades; caractere: fixo", () =>
        {
            var c = Cfg("fcfs"); c.BlockDeviceTime = 3; c.CharDeviceTime = 2;
            var r = Run(c, "PROCESS 1 ARRIVAL 0 PRIORITY 1\n IO DISK BLOCKING 4\n IO TTY BLOCKING 4\nENDPROCESS\n");
            AssertEquals(14L, r.Summary.Makespan, "3*4 no disco + 2 no terminal");
        });

        Test("E/S não bloqueante: a thread prossegue e recebe o resultado por WAITIO", () =>
        {
            var c = Cfg("fcfs"); c.CharDeviceTime = 4;
            var r = Run(c, "PROCESS 1 ARRIVAL 0 PRIORITY 1\n IO TTY NONBLOCKING\n CPU 6\n WAITIO\n CPU 1\nENDPROCESS\n");
            var log = r.Logger.Lines;
            AssertTrue(Find(log, "BLOCK", "P1.T1") == null, "não deve bloquear: a E/S terminou durante a CPU");
            AssertTrue(Find(log, "WAITIO", "sem bloquear") != null, "resultado recebido sem bloqueio");
            AssertEquals(7L, r.Summary.Makespan, "CPU 6 + CPU 1, E/S sobreposta");
        });

        Test("WAITIO bloqueia (sem espera ativa) quando a E/S ainda não terminou", () =>
        {
            var c = Cfg("fcfs"); c.CharDeviceTime = 10;
            var r = Run(c, "PROCESS 1 ARRIVAL 0 PRIORITY 1\n IO TTY NONBLOCKING\n CPU 2\n WAITIO\n CPU 1\nENDPROCESS\n");
            var log = r.Logger.Lines;
            AssertTrue(Find(log, "BLOCK", "WAITIO") != null, "WAITIO deve bloquear");
            AssertTrue(Find(log, "t=000010", "UNBLOCK") != null, "desbloqueia na conclusão");
            AssertEquals(3L, r.Summary.CpuBusy, "a CPU só executa a carga útil (sem espera ativa)");
            AssertEquals(11L, r.Summary.Makespan, "10 (E/S) + 1");
        });
    }
}
