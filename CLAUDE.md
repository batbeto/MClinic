# Econcenter — instruções para o Claude Code

Sistema de gestão da clínica de ultrassom Econcenter (Caicó/RN).
**Antes de qualquer tarefa, carregue a skill `econcenter-regras`** (`.claude/skills/econcenter-regras/SKILL.md`):
ela tem todas as decisões aprovadas com a cliente (nada se apaga, IDs a partir de 0, códigos PAC-/AT-/LD-…,
config.ini, perfis, regras de cada tela).

## Mapa do repositório
- `src/Econcenter.Core` — regras puras (config.ini, códigos, senhas, permissões, erros de conexão). Sem banco.
- `src/Econcenter.Dados` — PostgreSQL via Npgsql: `BancoEconcenter`, teste de conexão, `Migrador`, `EscutaMudancas`.
- `src/Econcenter.Desktop` — app WPF + Blazor Hybrid (telas em `Componentes/`). Só Windows.
- `src/Econcenter.Implantador` — cria/atualiza o banco no SERVIDOR e gera o config.ini.
- `src/Econcenter.Nuvem` — link do paciente e webhooks do WhatsApp (fase 6).
- `database/migrations` — scripts V###; embutidos na DLL de Dados.
- `docs/prototipo` — protótipo aprovado pela cliente (referência de cada tela).
- `docs/ROADMAP.md` — fases, o que está pronto e o que vem a seguir.
- `installer/` — scripts Inno Setup.

## Comandos
- Compilar: `dotnet build Econcenter.sln`
- Testes: `dotnet test`
- Banco local de teste: `dotnet run --project src/Econcenter.Implantador`
- App: `dotnet run --project src/Econcenter.Desktop`

## Combinados
- Português do Brasil em nomes de domínio, telas e mensagens.
- Não trocar a stack. Não usar DELETE. Não mostrar IP na interface.
- Ao concluir uma fase, atualizar `docs/ROADMAP.md`.
