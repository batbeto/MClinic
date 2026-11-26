# Econcenter — sistema de gestão da clínica

Agenda, laudos de ultrassom, pacientes, financeiro, nota fiscal, convênios e integrações.
C# .NET 10 · WPF + Blazor Hybrid · PostgreSQL · vários computadores, um banco.

## Começar (no computador Windows de desenvolvimento)
1. Instalar: [.NET 10 SDK](https://dotnet.microsoft.com/download), [PostgreSQL 16+](https://www.postgresql.org/download/windows/), Visual Studio 2026 ou VS Code, e o Claude Code.
2. Abrir esta pasta no Claude Code e pedir: **"leia o CLAUDE.md e o docs/ROADMAP.md e comece a Fase 1"**.
3. Ou manualmente:
   ```
   dotnet restore
   dotnet test
   dotnet run --project src/Econcenter.Implantador   # cria o banco local e gera o config.ini
   dotnet run --project src/Econcenter.Desktop
   ```

## O que já foi verificado
- Scripts do banco aplicados e testados num PostgreSQL 16 real (códigos, bloqueio de exclusão, desativar/reativar, trava otimista, auditoria, busca sem acento, permissões do usuário do app, consultas do login).
- `Econcenter.Core` e `Econcenter.Nuvem` compilam; 15 testes de regras passando.
- `Dados`, `Desktop`, `Implantador` e o projeto de testes precisam do NuGet (Npgsql, WebView2) e do Windows: o primeiro `dotnet build` acontece na sua máquina.

Veja `docs/ROADMAP.md` para as fases e `CLAUDE.md` para as regras do projeto.
