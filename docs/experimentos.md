# Resultados dos experimentos

Gerado por `ExperimentRunner` (clock lógico, semente 42, execução determinística).

## Experimento 1 — FCFS × Round Robin × Prioridades (`cpu_bound.txt`)

Constantes: custo de troca de contexto = 1, 8 molduras, página de 256 bytes, disco = 6, terminal = 2. Variável: política.

| Configuração | Retorno médio | Espera média | Resposta média | Utilização CPU | Sobrecarga | Trocas | Preempções | Throughput |
|---|---|---|---|---|---|---|---|---|
| FCFS | 85.20 | 59.20 | 39.20 | 95.1% | 4.9% | 6 | 0 | 0.0410 |
| RR (q=4) | 107.00 | 76.40 | 8.00 | 80.0% | 20.0% | 29 | 23 | 0.0345 |
| Prioridades não preemptiva | 75.80 | 49.80 | 44.40 | 95.1% | 4.9% | 6 | 0 | 0.0410 |
| Prioridades preemptiva | 68.60 | 42.00 | 33.60 | 92.8% | 7.2% | 9 | 3 | 0.0400 |

## Experimento 1 — FCFS × Round Robin × Prioridades (`mixed.txt`)

Constantes: custo de troca de contexto = 1, 8 molduras, página de 256 bytes, disco = 6, terminal = 2. Variável: política.

| Configuração | Retorno médio | Espera média | Resposta média | Utilização CPU | Sobrecarga | Trocas | Preempções | Throughput |
|---|---|---|---|---|---|---|---|---|
| FCFS | 63.00 | 44.60 | 12.40 | 76.1% | 17.0% | 15 | 0 | 0.0568 |
| RR (q=4) | 74.60 | 51.60 | 8.60 | 68.4% | 23.5% | 23 | 8 | 0.0510 |
| Prioridades não preemptiva | 61.00 | 41.00 | 17.40 | 69.8% | 16.7% | 16 | 0 | 0.0521 |
| Prioridades preemptiva | 58.80 | 37.20 | 13.80 | 62.6% | 19.6% | 21 | 6 | 0.0467 |

## Experimento 2 — efeito do quantum no Round Robin (`cpu_bound.txt`)

Constantes: custo de troca de contexto = 1, demais parâmetros padrão. Variável: quantum.

| Configuração | Retorno médio | Espera média | Resposta média | Utilização CPU | Sobrecarga | Trocas | Preempções | Throughput |
|---|---|---|---|---|---|---|---|---|
| FCFS (referência) | 85.20 | 59.20 | 39.20 | 95.1% | 4.9% | 6 | 0 | 0.0410 |
| RR q=1 | 172.00 | 126.40 | 3.60 | 52.7% | 47.3% | 104 | 98 | 0.0227 |
| RR q=2 | 131.00 | 95.00 | 5.20 | 67.4% | 32.6% | 56 | 50 | 0.0291 |
| RR q=4 | 107.00 | 76.40 | 8.00 | 80.0% | 20.0% | 29 | 23 | 0.0345 |
| RR q=8 | 94.80 | 66.80 | 16.00 | 87.9% | 12.1% | 16 | 10 | 0.0379 |
| RR q=16 | 93.20 | 66.40 | 27.20 | 92.1% | 7.9% | 10 | 4 | 0.0397 |
| RR q=32 | 85.20 | 59.20 | 39.20 | 95.1% | 4.9% | 6 | 0 | 0.0410 |

Mesma comparação com custo de troca de contexto = 0 (isola o efeito do quantum sobre a ordem de execução):

| Configuração | Retorno médio | Espera média | Resposta média | Utilização CPU | Sobrecarga | Trocas | Preempções | Throughput |
|---|---|---|---|---|---|---|---|---|
| RR q=1, custo 0 | 86.60 | 61.80 | 1.20 | 100.0% | 0.0% | 104 | 98 | 0.0431 |
| RR q=4, custo 0 | 84.80 | 60.00 | 6.00 | 100.0% | 0.0% | 29 | 23 | 0.0431 |
| RR q=16, custo 0 | 86.40 | 61.60 | 25.20 | 100.0% | 0.0% | 10 | 4 | 0.0431 |

## Experimento 3a — memória: FIFO × LRU e número de molduras (`memory_belady.txt`)

Constantes: página de 100 bytes, tempo de atendimento de falta = 5, 12 referências (1,2,3,4,1,2,5,1,2,3,4,5). Variáveis: molduras e política.

| Molduras | FIFO faltas | FIFO taxa | LRU faltas | LRU taxa | Tempo total FIFO | Tempo total LRU |
|---|---|---|---|---|---|---|
| 1 | 12 | 100.0% | 12 | 100.0% | 72 | 72 |
| 2 | 12 | 100.0% | 12 | 100.0% | 72 | 72 |
| 3 | 9 | 75.0% | 10 | 83.3% | 57 | 62 |
| 4 | 10 | 83.3% | 8 | 66.7% | 62 | 52 |
| 5 | 5 | 41.7% | 5 | 41.7% | 37 | 37 |
| 6 | 5 | 41.7% | 5 | 41.7% | 37 | 37 |

## Experimento 3b — memória com várias threads (`mixed.txt`, RR q=4)

| Molduras | Faltas FIFO | Substituições FIFO | Faltas LRU | Substituições LRU | Makespan FIFO | Makespan LRU |
|---|---|---|---|---|---|---|
| 2 | 11 | 8 | 11 | 8 | 102 | 102 |
| 3 | 11 | 6 | 11 | 6 | 102 | 102 |
| 4 | 9 | 3 | 8 | 3 | 100 | 98 |
| 6 | 8 | 0 | 8 | 0 | 98 | 98 |
| 8 | 8 | 0 | 8 | 0 | 98 | 98 |

## Experimento 3c — entrada e saída: tempo de serviço do disco (`io_bound.txt`)

Constantes: custo de troca = 1, terminal = 2. Variáveis: tempo do disco e política (FCFS × RR q=4).

| Tempo do disco | Política | Utilização CPU | Utilização DISK | Utilização TTY | Makespan | Retorno médio |
|---|---|---|---|---|---|---|
| 2 | fcfs | 60.0% | 48.9% | 17.8% | 45 | 39.00 |
| 2 | rr | 60.0% | 48.9% | 17.8% | 45 | 39.00 |
| 6 | fcfs | 38.6% | 94.3% | 11.4% | 70 | 55.40 |
| 6 | rr | 38.6% | 94.3% | 11.4% | 70 | 55.40 |
| 12 | fcfs | 19.9% | 97.1% | 5.9% | 136 | 104.60 |
| 12 | rr | 19.9% | 97.1% | 5.9% | 136 | 104.60 |

