#!/bin/sh
# Executa todos os testes automatizados (a partir da raiz do repositório). Saída 0 = todos passaram.
cd "$(dirname "$0")/.." && dotnet run --project Simulador.Tests
