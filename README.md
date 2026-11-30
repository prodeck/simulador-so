# Simulador didático de Sistemas Operacionais (C# / .NET 8)

Simulador orientado a eventos discretos (clock lógico): processos, threads, escalonamento de CPU,
memória paginada, entrada/saída e sistema de arquivos. Sem pacotes NuGet externos.

## Requisitos
- .NET SDK 8.0 ou superior (`dotnet --version`). Se tiver só o SDK 9/10, funciona (`RollForward=Major`);
  se preferir, altere `TargetFramework` nos dois `.csproj`.

## Compilação e execução
Todos os comandos a partir da **raiz do repositório** (as cargas são lidas de `workloads/`).
```
dotnet build Simulador
dotnet run --project Simulador -- run --workload workloads/mixed.txt --policy rr --quantum 4 --cs-cost 1 --frames 4
dotnet run --project Simulador -- run --workload workloads/cpu_bound.txt --policy priority-preemptive --no-log
dotnet run --project Simulador -- run --workload workloads/memory_belady.txt --page-size 100 --frames 3 --replacement fifo
dotnet run --project Simulador -- run --workload gen:mixed:8 --seed 7 --policy fcfs --log-file saida.log
dotnet run --project Simulador -- generate --type io --processes 6 --seed 5 --out workloads/gerada.txt
```
(O `--` separa os argumentos do `dotnet` dos do simulador.) Acentos errados no terminal do Windows: `chcp 65001`.

### Parâmetros (`run`)
| Opção | Significado (padrão) |
|---|---|
| `--workload` | arquivo de carga, ou `gen:cpu\|io\|mixed:N` (gera N processos com `--seed`) — obrigatório |
| `--policy` | `fcfs`, `rr`, `priority` (não preemptiva), `priority-preemptive` (fcfs) |
| `--quantum` | quantum do RR (4) |
| `--cs-cost` | custo da troca de contexto (1) |
| `--page-size` / `--frames` | tamanho da página em bytes (256) / nº de molduras (8) |
| `--replacement` | `fifo` ou `lru` (extensão) (fifo) |
| `--block-time` / `--char-time` | tempo de serviço do disco `DISK` (por bloco) (6) / do terminal `TTY` (2) |
| `--fault-time` | tempo de atendimento de falta de página (5) |
| `--disk-blocks` / `--block-size` | blocos e bytes por bloco do disco simulado (256 / 512) |
| `--seed` | semente, registrada no log (42) |
| `--max-time` | limite de tempo simulado, proteção contra laços (5000000) |
| `--log-file` | grava log + métricas em arquivo (só ao fim, sem arquivo parcial) |
| `--no-log` | imprime apenas as métricas |

Parâmetro inválido ⇒ mensagem objetiva em `stderr` e **código de saída 2**, sem executar nem gravar nada. Falha da simulação ⇒ 1. Sucesso ⇒ 0.

## Formato da carga (texto, validado com `arquivo:linha: mensagem`)
```
# comentário
PROCESS <pid> ARRIVAL <t> PRIORITY <p> [SPACE <bytes>]   # menor número = maior prioridade; SPACE padrão 65536
  <operações>                      # processo com uma thread (thread implícita, tid 1)
ENDPROCESS

PROCESS 3 ARRIVAL 3 PRIORITY 2     # processo com várias threads
  THREAD 1
    <operações>
  ENDTHREAD
  THREAD 2 ... ENDTHREAD
ENDPROCESS
```
| Operação | Efeito |
|---|---|
| `CPU n` | surto de CPU de n unidades |
| `MEM addr` | referência ao endereço virtual (decimal ou `0x..`); 1 unidade de CPU se a página estiver presente; falta de página bloqueia a thread |
| `IO DISK\|TTY BLOCKING [unidades]` | E/S bloqueante: a thread vai a BLOCKED até a interrupção de conclusão |
| `IO DISK\|TTY NONBLOCKING [unidades]` | E/S não bloqueante: a thread segue; o resultado vai para a "caixa de resultados" da thread |
| `WAITIO` | recebe os resultados pendentes; se faltar algum, bloqueia (**sem espera ativa**) |
| `FILE MKDIR <caminho>` / `FILE CREATE <caminho> [R\|W\|RW]` | cria diretório / arquivo |
| `FILE OPEN <caminho> <R\|W\|RW> AS <apelido>` | abre e associa um descritor local ao processo |
| `FILE READ <apelido> <bytes>` / `FILE WRITE ...` / `FILE CLOSE <apelido>` | leitura/escrita na posição corrente; fechamento |
| `FILE DELETE <caminho>` / `FILE LIST <caminho>` | remoção / listagem |

Cargas em `workloads/`: `cpu_bound`, `io_bound`, `mixed` (mista), `verify_small` (verificação manual), `memory_belady`, `fs_demo`.

## Testes
```
dotnet run --project Simulador.Tests        (ou scripts/test.sh | scripts\test.bat)
```
**Resultado esperado:** `Resultado: 53 passaram, 0 falharam.` (código de saída 0).

### Verificação manual (`workloads/verify_small.txt`, com `--cs-cost 0 --block-time 4`)
| Política | Makespan | Retorno médio | Espera média | Resposta média | Trocas |
|---|---|---|---|---|---|
| `fcfs` | 14 | 10,33 | 4,33 | 3,33 | 3 |
| `rr --quantum 2` | 18 | 11,67 | 5,67 | 1,00 | 6 (4 preempções) |

```
dotnet run --project Simulador -- run --workload workloads/verify_small.txt --policy fcfs --cs-cost 0 --block-time 4
```
Belady (`memory_belady.txt`, `--page-size 100`): FIFO 3 molduras = 9 faltas, 4 molduras = 10 faltas; LRU 3 = 10, 4 = 8.

## Experimentos
`dotnet run --project Simulador -- experiments docs/experimentos.md` gera as tabelas (3 experimentos obrigatórios + LRU e E/S).

## Decisões de projeto
- **Clock lógico**: `SimulationEngine` mantém a fila de eventos; nenhuma thread real do .NET é usada (`SimThread` ≠ `System.Threading.Thread`).
- **Desempate determinístico** no mesmo instante: tipo do evento (troca concluída → chegadas/E/S/páginas → fim de fatia → reavaliação do escalonador), depois ordem de agendamento. Na fila de prontos: ordem de entrada, depois `pid`, depois `tid`.
- **Prioridades**: menor valor = maior prioridade; as duas versões (`priority` não preemptiva e `priority-preemptive`). Sem envelhecimento.
- **Troca de contexto** quando a thread despachada difere da última que executou (o primeiro despacho é gratuito); durante o custo a CPU não executa carga. Sobrecarga reportada à parte.
- **Métricas**: retorno = fim − chegada; espera = soma dos intervalos na fila de prontos; resposta = primeira execução na CPU − chegada; para processos, espera = soma das threads e resposta = mínimo entre threads.
- **Memória**: paginação com substituição global; falta bloqueia a thread por `--fault-time`; faltas concorrentes à mesma página compartilham uma carga. LRU como extensão.
- **E/S**: `DISK` (bloco, tempo = `--block-time` × unidades) e `TTY` (caractere, tempo fixo), fila FCFS por dispositivo (política substituível por `IIORequestPolicy`).
- **Arquivos**: alocação **encadeada** (4 bytes por bloco para o ponteiro). Limitações: acesso aleatório exige percorrer a cadeia; ponteiros reduzem a capacidade útil; sem `seek` (ler logo após escrever lê no fim do arquivo — use outro descritor). Operações de arquivo custam 1 unidade de CPU e não geram E/S de disco.
- Diferenças em relação ao UML preliminar: `Thread` → `SimThread`; `cpuBursts` → `program: List<Operation>`; adicionados `Kernel`, `Operation`, `IIORequestPolicy`, `Simulation`. Diagrama em `docs/diagrama-classes.puml`.
- O gerador de cargas usa `System.Random`: a mesma semente gera sempre a mesma carga.

## Estrutura
```
Simulador/{Core,Os,Processes,Cpu,Memory,Devices,Fs,Workload,Experiments,Web}   código
Simulador/wwwroot/index.html                                                painel web (extensão gráfica)
Simulador.Tests/                                                          testes
workloads/  docs/  scripts/
```

## Painel web ao vivo (extensão gráfica)
```
dotnet run --project Simulador -- serve        (abre http://localhost:5000)
```
Servidor local (sem pacotes extras) que roda o simulador a cada clique: escolha a carga e os parâmetros e veja a linha do tempo, a CPU, as filas, os dispositivos e as molduras de memória, com a explicação de cada evento ("por quê"). Os botões **Comparar políticas** e **Varrer quantum** geram gráficos com execuções reais, e **Rodar testes** executa verificações com valores calculados à mão. Execute a partir da raiz do repositório (as cargas são lidas de `workloads/`).

## Autoria

Trabalho desenvolvido por Gabriel Vinicius Mathias Alves, Nicholas Luiz Carboni e Ana Julia Martins Alves (FHO Araras), na disciplina de Sistemas Operacionais (Prof. Maurício Acconcia Dias).

O projeto não utiliza bibliotecas externas. Como ferramenta de apoio, foi utilizado o assistente de IA Claude (Anthropic) no desenvolvimento do código e dos testes e na redação do relatório. O grupo revisou o material e responde por ele.
