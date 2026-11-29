using Sim.Fs;
using Sim.Processes;
using static Sim.Tests.T;
using static Sim.Tests.TS;

namespace Sim.Tests;

public static class FileSystemTests
{
    private const int RW = 6;

    public static void All()
    {
        Section("Sistema de arquivos");

        Test("criar, abrir, escrever, ler, fechar e remover", () =>
        {
            var fs = new FileSystem(16, 64, () => 0L);
            var p = new Process(1, 0, 1, 100);
            fs.Mkdir("/a");
            fs.CreateFile("/a/x.txt", RW);
            var fd = fs.Open(p.PCB, "/a/x.txt", RW);
            AssertEquals(3, fd.DescriptorId, "primeiro descritor local");
            AssertEquals(100, fs.Write(p.PCB, fd.DescriptorId, 100), "escrita");
            fs.Close(p.PCB, fd.DescriptorId);
            var fd2 = fs.Open(p.PCB, "/a/x.txt", FileSystemNode.PermRead);
            AssertEquals(60, fs.Read(p.PCB, fd2.DescriptorId, 60), "leitura parcial");
            AssertEquals(40, fs.Read(p.PCB, fd2.DescriptorId, 60), "leitura limitada ao tamanho");
            AssertEquals(0, fs.Read(p.PCB, fd2.DescriptorId, 10), "fim do arquivo");
            fs.Close(p.PCB, fd2.DescriptorId);
            fs.Remove("/a/x.txt");
            AssertTrue(fs.Lookup("/a/x.txt") == null, "arquivo removido");
            AssertEquals(16, fs.FreeBlocks(), "blocos devolvidos");
        });

        Test("alocação encadeada: 100 bytes com blocos de 64 (60 úteis) usam 2 blocos", () =>
        {
            var fs = new FileSystem(16, 64, () => 0L);
            var p = new Process(1, 0, 1, 100);
            FileNode f = fs.CreateFile("/f", RW);
            int fd = fs.Open(p.PCB, "/f", RW).DescriptorId;
            fs.Write(p.PCB, fd, 100);
            AssertEquals(2, f.Fcb.AllocatedBlocks.Count, "blocos alocados");
            AssertEquals(14, fs.FreeBlocks(), "blocos livres");
        });

        Test("descritores são locais ao processo e usam entradas distintas da tabela global", () =>
        {
            var fs = new FileSystem(16, 64, () => 0L);
            var a = new Process(1, 0, 1, 100);
            var b = new Process(2, 0, 1, 100);
            fs.CreateFile("/f", RW);
            var fa = fs.Open(a.PCB, "/f", RW);
            var fb = fs.Open(b.PCB, "/f", RW);
            AssertEquals(fa.DescriptorId, fb.DescriptorId, "mesmo número local em processos diferentes");
            AssertTrue(fa.GlobalTableIndex != fb.GlobalTableIndex, "entradas globais diferentes");
            AssertEquals(2, fs.GlobalTable.Size, "tabela global");
            fs.Close(a.PCB, fa.DescriptorId);
            AssertEquals(1, fs.GlobalTable.Size, "fechar libera a associação");
        });

        Test("operações inválidas são detectadas", () =>
        {
            var fs = new FileSystem(4, 64, () => 0L);
            var p = new Process(1, 0, 1, 100);
            fs.CreateFile("/ro", FileSystemNode.PermRead);
            fs.Mkdir("/d");
            fs.CreateFile("/d/y", RW);
            AssertThrows<FsException>(() => fs.Read(p.PCB, 3, 1), "leitura sem abrir");
            AssertThrows<FsException>(() => fs.Remove("/nao/existe"), "remover inexistente");
            AssertThrows<FsException>(() => fs.Open(p.PCB, "/ro", RW), "abrir para escrita arquivo somente leitura");
            AssertThrows<FsException>(() => fs.Open(p.PCB, "/d", RW), "abrir diretório como arquivo");
            AssertThrows<FsException>(() => fs.Remove("/d"), "remover diretório não vazio");
            AssertThrows<FsException>(() => fs.CreateFile("/d/y", RW), "criar duplicado");
            AssertThrows<FsException>(() => fs.CreateFile("/zz/w", RW), "pai inexistente");
            AssertThrows<FsException>(() => fs.CreateFile("relativo", RW), "caminho relativo");
            var ro = fs.Open(p.PCB, "/ro", FileSystemNode.PermRead);
            AssertThrows<FsException>(() => fs.Write(p.PCB, ro.DescriptorId, 1), "escrever em descritor somente leitura");
            AssertThrows<FsException>(() => fs.Remove("/ro"), "remover arquivo aberto");
            fs.Close(p.PCB, ro.DescriptorId);
            AssertThrows<FsException>(() => fs.Close(p.PCB, ro.DescriptorId), "fechar duas vezes");
            AssertThrows<FsException>(() => fs.Read(p.PCB, ro.DescriptorId, 1), "leitura de arquivo fechado");
        });

        Test("disco cheio é detectado sem corromper o arquivo", () =>
        {
            var fs = new FileSystem(2, 64, () => 0L); // 2 blocos x 60 úteis = 120 bytes
            var p = new Process(1, 0, 1, 100);
            FileNode f = fs.CreateFile("/f", RW);
            int fd = fs.Open(p.PCB, "/f", RW).DescriptorId;
            fs.Write(p.PCB, fd, 120);
            AssertThrows<FsException>(() => fs.Write(p.PCB, fd, 1), "sem blocos livres");
            AssertEquals(120, f.Size, "tamanho preservado");
        });

        Test("listar o conteúdo de um diretório e instantes lógicos", () =>
        {
            long clock = 0;
            var fs = new FileSystem(8, 64, () => clock);
            clock = 3; fs.Mkdir("/d");
            clock = 7; FileNode f = fs.CreateFile("/d/a", RW);
            AssertEquals(new List<string> { "a (0 bytes)" }, fs.ListDirectory("/d"), "listagem");
            AssertEquals(7L, f.CreationTime, "criação");
            var p = new Process(1, 0, 1, 10);
            int fd = fs.Open(p.PCB, "/d/a", RW).DescriptorId;
            clock = 12; fs.Write(p.PCB, fd, 5);
            AssertEquals(12L, f.ModificationTime, "modificação");
        });

        Test("no simulador: erros de arquivo são registrados no log e contados, e o término fecha descritores", () =>
        {
            string w = "PROCESS 1 ARRIVAL 0 PRIORITY 1\n FILE CREATE /a RW\n FILE OPEN /a RW AS f\n FILE WRITE f 10\n FILE READ g 5\n ENDPROCESS\n";
            var r = Run(Cfg("fcfs"), w);
            AssertEquals(1, r.Summary.FsErrors, "erros detectados");
            AssertTrue(Find(r.Logger.Lines, "FILE_ERROR", "OPERAÇÃO INVÁLIDA") != null, "erro no log");
            AssertTrue(Find(r.Logger.Lines, "fechamento automático") != null, "descritor fechado no término");
            AssertEquals(0, r.Kernel.FileSystem.GlobalTable.Size, "tabela global vazia ao final");
        });
    }
}
