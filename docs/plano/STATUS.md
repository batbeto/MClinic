# Status do desenvolvimento da Marina

> Atualize este arquivo **ao fim de cada parte** (e antes de fechar uma sessão no meio de uma parte).
> É a memória entre as sessões do Claude Code.

- **Aprovação da cliente:** _pendente_ (anotar a data quando a Dra. Creuzelina aprovar)
- **Branch de desenvolvimento:** `marina/desenvolvimento` (criada na Parte 00)
- **Protótipo de referência:** branch `marina/prototipo-aprovacao`, versão de 08/12/2026 (322 testes)
- **Especificação técnica:** `docs/marina/ESPECIFICACAO-TECNICA.md` · avaliação: `docs/marina/AVALIACAO-TECNICA.md`
- **Autorização para mudanças estruturais** (IDs estáveis na Parte 02, ordenação na 05b): **dada pelo Adalberto em 08/12/2026** ("gostei de tudo… comece o desenvolvimento").
- **Decisões pendentes:** conta do Azure para a voz da Francisca (Parte 08); §15 modelo de IA + OmniRoute (Parte 11);
  candidatos da biblioteca (`biblioteca/CANDIDATOS.md`, itens 1–15)

| Parte | Situação | Data | Commit | Observação |
|---|---|---|---|---|
| 00 Preparação | **pronta** | 08/12/2026 | ver `git log` (Marina P00) | build ok, 191 testes do app, protótipo 322/35/5/8 |
| 01 Banco V013 | aguardando aprovação | | | |
| 02 Repositório | pendente | | | |
| 03 Ponte WebView2 | pendente | | | |
| 04 Laudo: sugestões | pendente | | | |
| 05 Laudo: botões e pesquisa | pendente | | | |
| 05b Ordenação | pendente (autorizada) | | | protótipo e biblioteca prontos |
| 06 Revisão, confirmar, imprimir | pendente | | | |
| 07 Marina no canto + voz | pendente | | | |
| 08 Voz Francisca (Azure) | aguardando conta Azure | | | |
| 09 Tempo real | pendente | | | |
| 10 Celular | pendente | | | |
| 11 IA externa (§15) | aguardando decisão | | | |
| 12 Entrega | pendente | | | |

## Notas para a próxima parte
**Parte 00 (08/12/2026, madrugada)**
- Branch `marina/desenvolvimento` criada da `fase-1-fundacao` (6bbb5aa) + merge do protótipo (68271f8); está no GitHub.
  `marina/prototipo-aprovacao` também foi enviada.
- Ambiente do PC: .NET 10.0.404, Node 24.18, PostgreSQL respondendo na 5433, `C:\ProgramData\Econcenter\config.ini` existe.
  `psql` não está no PATH (não é necessário; o Implantador usa Npgsql).
- `dotnet build Econcenter.sln`: 0 avisos, 0 erros. `dotnet test`: **191 de 191**.
- Protótipo: especificação 322/322, cenários 35/35, aprendizado 5/5, eco 8/8. Os testes agora aceitam quebra de linha do
  Windows (o git converte para CRLF no checkout).
- Biblioteca 1.1.0 (`Ordenacao` em JS e C#): JS 11/11. O C# da biblioteca tinha um erro antigo de documentação
  (`BancoPostgres.MontarStringConexao`, CS1573 com aviso-como-erro): corrigido; conferir com `dotnet test dotnet\Biblioteca.slnx`.
- Última migração aplicada: não conferida (sem `psql`); esperado V012. Conferir no início da Parte 01.
- **Próxima: Parte 01 (banco V013)** — precisa da aprovação da cliente anotada acima. Se ainda não houver, siga para a
  Parte 02 (IDs estáveis, já autorizada) e deixe a V013 para depois.
