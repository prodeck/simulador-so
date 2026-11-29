@echo off
cd /d "%~dp0\.."
dotnet run --project Simulador -- experiments docs\experimentos.md
