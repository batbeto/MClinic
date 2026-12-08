# Econcenter — instruções para o Claude Code

Sistema de gestão da clínica de ultrassom Econcenter (Caicó/RN).
**Antes de qualquer tarefa, carregue a skill `econcenter-regras`** (`.claude/skills/econcenter-regras/SKILL.md`):
ela tem todas as decisões aprovadas com a cliente (nada se apaga, IDs a partir de 0, códigos PAC-/AT-/LD-…,
config.ini, perfis, regras de cada tela).

## Biblioteca central (antes de desenvolver qualquer coisa)
Código reutilizável de todos os projetos em `C:\Users\Adalberto\Projects\biblioteca` (catálogo no `README.md` de lá).
Antes de criar uma funcionalidade, procure lá: se existir, reutilize ou adapte por parâmetro; se não existir,
desenvolva de forma genérica e proponha em `CANDIDATOS.md` — só entra na biblioteca com aprovação do Adalberto.
O Econcenter é a origem da 1ª versão: não reescreva o que já funciona aqui só para usar a biblioteca.

## Marina (assistente de voz) — plano em partes
O desenvolvimento da Marina está quebrado em partes pequenas, **uma por sessão**: `docs/plano/COMECE-AQUI.md`.
Para continuar, use o comando **`/proxima-parte`** (ele lê `docs/plano/STATUS.md`, faz uma parte e atualiza o STATUS).
`/status-marina` mostra onde estamos. Só a Parte 00 pode ser feita antes da aprovação da cliente.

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

## Ambiente de desenvolvimento (PC do Adalberto)
- PostgreSQL 16 do projeto na **porta 5433** (a 5432 já é usada por outro PostgreSQL desta máquina — não mexer nele).
- Ao rodar o Implantador aqui, usar `--porta 5433`; o config.ini gerado já sai com Porta=5433.
- Na clínica, o SERVIDOR pode usar 5432 (padrão). Nunca fixar porta no código: sempre ler do config.ini.

## Comandos
- Compilar: `dotnet build Econcenter.sln`
- Testes: `dotnet test` (os de integração usam o banco `econcenter_teste`; sem ele, são pulados)
- Banco local de teste: `dotnet run --project src/Econcenter.Implantador -- --host localhost --porta 5433`
- Os dois bancos de desenvolvimento de uma vez (`econcenter` + `econcenter_teste`): `powershell -ExecutionPolicy Bypass -File tools/implantar-dev.ps1`
- App: `dotnet run --project src/Econcenter.Desktop`

## Combinados
- Português do Brasil em nomes de domínio, telas e mensagens.
- Não trocar a stack. Não usar DELETE. Não mostrar IP na interface.
- Ao concluir uma fase, atualizar `docs/ROADMAP.md`.
