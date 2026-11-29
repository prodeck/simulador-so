#!/bin/sh
cd "$(dirname "$0")/.." && dotnet run --project Simulador -- experiments docs/experimentos.md
