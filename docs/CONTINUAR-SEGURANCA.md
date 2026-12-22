# Segurança — onde paramos (17/12/2026)

Leia isto antes de mexer em login, sessão, permissões, banco ou instalação.

## Estado

- **Estrutura do banco:** versão 22 (`BancoEconcenter.VersaoEsperada = 22`).
- **Envio pendente:** V020, V021 e V022 vão juntas pelo `fase1-v022.bat` (atualiza os bancos de desenvolvimento, liga o TLS no PostgreSQL local, compila, roda os testes exigindo "Ignorado: 0", commit e push nas duas branches).
  - Se o envio já aconteceu, o commit se chama "Fase 1 V020-V022".
  - Se o build do Desktop ou do Implantador falhou no Windows, corrija pelo `fase1-v022.log`. Eles não compilam no Linux, então foram escritos sem compilar.
- **Testes:** 374 no total. Na nuvem passaram 373 (Linux, PostgreSQL 16, TLS VerifyFull). O da DPAPI real só roda no Windows.
- **Prova de ataques independente:** `C:\Users\Adalberto\Projects\econcenter-poc\poc.py` + `h.py`. Na nuvem, 21 de 21 ataques bloqueados.

## Histórico das auditorias hostis

| Versão | Nota do auditor | O que corrigiu |
|---|---|---|
| V014–V016 | 6,0 → 5,8 | Ciclo do laudo no banco, cadeia paciente→laudo, identidade travada |
| V017 | 3,4 | Login conferido pelo banco, sessão por código |
| V018 | 5,8 | Ligação conexão→sessão só por função; lista fechada de funções privilegiadas |
| V019 | 6,0 | Sessão presa ao endereço; colunas de senha e de código fechadas |
| V020 | 4,5 (preliminar) | Credencial por computador (DPAPI + desafio); login SCRAM; contador de erros em sequência |
| V021 | — | Desafio de uso único mesmo com ROLLBACK; usuários com privilégio mínimo; pool sem identidade; revogar derruba conexões |
| V020+V021 | REPROVADO (3 P1) | Auditoria feita pelo próprio autor, com PoC: `Econcenter-auditoria-hostil-V020-V021.md` |
| V022 | aguardando auditor independente | RLS por sessão provada; TLS VerifyFull; celulares, usuários e senha só por funções; bloqueio por origem; papel de cópia |

## Como a segurança funciona hoje (resumo para quem chega)

1. **Login:** `econ.login_parametros` + `econ.desafio()` → o app manda `K xor HMAC(SHA256(K), "econ-login|"+desafio)`, com K = PBKDF2 da senha (210 mil voltas). O banco só guarda SHA256(K).
2. **Computador:**
   - Cada instalação tem um segredo de 32 bytes em `C:\ProgramData\Econcenter\dispositivo.dat` (DPAPI da máquina). O banco guarda só o SHA-256.
   - Toda conexão nova chama `econ.usar_sessao(código)`. Se essa conexão ainda não provou o computador, recebe um desafio e responde com `econ.provar_sessao`.
3. **Identidade:** `econ.usuario_atual()` (privilegiada) é a única fonte. Ela exige pid + início do processo + marca aleatória gravada pelo banco + `econ.vinculo` da sessão do PostgreSQL. O Npgsql limpa essa variável ao devolver a conexão ao pool.
4. **RLS:** todas as tabelas de `econ` exigem sessão provada. As exceções de leitura são `versao_banco` e `configuracoes` (tela de entrada). Gravar `seguranca.*` exige `cfg_users`.
5. **Funções privilegiadas liberadas ao app:** lista fechada em `papeis_e_permissoes.sql`. O teste `Funcoes_privilegiadas_do_app_sao_so_as_da_lista` lê o catálogo e falha se aparecer outra.
6. **Bloqueio por senha errada:** contador em sequência (não volta com ROLLBACK), por pessoa e por origem (computador onde a pessoa já entrou tem contador próprio; o resto divide o "x"). Fica entre 3 e 10 erros e no mínimo 5 minutos.
7. **TLS:**
   - O Implantador gera a autoridade da clínica e o `server.crt` (só nomes, sem IP), liga o SSL e põe `hostnossl … reject` no pg_hba.
   - O app usa VerifyFull com `servidor-ca.crt` ao lado do config.ini.
   - Detalhes de implantação: `docs/IMPLANTACAO-V022.md`.
8. **Cópia de segurança:** papel `econcenter_copia` (só leitura, sem BYPASSRLS). A senha vem de `econ.credencial_copia()` com sessão provada; o `pg_dump` roda com `--enable-row-security -n econ`.

## Ao criar tabela ou função nova (obrigatório)

- **Tabela nova:** na migração, `ENABLE ROW LEVEL SECURITY` + política `p_sessao` (copie o bloco da V022). O `papeis_e_permissoes.sql` cria sozinho a política `p_copia`. O teste `P1_02_toda_tabela_tem_rls_e_politica` falha se esquecer.
- **Função privilegiada (SECURITY DEFINER):** `SET search_path = econ, pg_temp`, conferir quem pede (`econ.usuario_atual()` + `econ.usuario_pode`) e só depois entrar na lista fechada.
- **Gravação sensível** (senha, bloqueio, celular, computador): por função, nunca por UPDATE direto do app.

## Pendências (em ordem)

1. Rodar o `fase1-v022.bat` e conferir o log (ver "Estado" acima).
2. Mandar `Econcenter-auditoria-V022.md` + `Econcenter-testes-V022.txt` + `poc.py`/`h.py` ao auditor independente.
3. Cópias de segurança no servidor (tarefa agendada do Windows), em vez de depender de alguém logado; tira do app a senha do papel de cópia.
4. Políticas por permissão nas tabelas mais sensíveis (hoje o RLS só exige sessão).
5. Tela Configurações → Computadores (listar e revogar; hoje só por `econ.revogar_dispositivo`).
6. Decisões da cliente: bloqueio de tela depois de alguns minutos parado.
7. Credencial própria no celular (hoje depende do dono logado no PC da ponte); avaliar Argon2id.
8. Clínica já em uso: Implantador no servidor → `servidor-ca.crt` em cada PC → atualizar o app, no mesmo dia.
