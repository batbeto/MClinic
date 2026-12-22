# V022 — o que muda na instalação (servidor, computadores, Windows, Android)

A V022 junta as versões 20, 21 e 22 da estrutura. Ela fecha os achados da auditoria hostil V020+V021. Este arquivo lista só o que muda **fora** do banco.

## 1. Servidor (Implantador)

- **Passo novo**, em "Nova instalação" e em "Atualizar": **Ligar a conexão cifrada (TLS) com o certificado da clínica**.
  - Na primeira vez, cria uma autoridade só da clínica e emite o certificado do servidor com os nomes deste computador (nome do Windows, `localhost` e o nome completo na rede, se houver). **Não entra IP.**
  - O próprio PostgreSQL grava `server.crt` e `server.key` na pasta de dados e o Implantador liga `ssl = on` (TLS 1.2 ou mais).
  - No `pg_hba.conf`, no topo, entram regras `hostnossl … reject` para `econcenter_app` e `econcenter_copia`. O arquivo anterior fica salvo como `pg_hba.conf.antes-tls`. Se a nova versão der erro, volta sozinho para a anterior.
  - Antes de dar o passo por concluído, abre uma conexão de verdade com VerifyFull.
  - Leitura e gravação são feitas pelo PostgreSQL: **não precisa abrir o Implantador como administrador do Windows**.
  - Rodar de novo não troca o certificado (a menos que `servidor-ca.crt` ou `server.key` tenham sumido). Trocar o certificado obriga a levar o arquivo novo a todos os computadores.
  - A chave da autoridade não é guardada.
- **Arquivo novo:** `servidor-ca.crt`, gravado ao lado de cada config.ini gerado (`C:\ProgramData\Econcenter` e `C:\Econcenter\Instaladores`).
- **Papel novo no banco:** `econcenter_copia`, só de leitura, para as cópias de segurança.
  - Sem DDL, sem papel herdado e sem BYPASSRLS; o RLS libera leitura a ele.
  - A senha é gerada no banco (`econ.segredo_copia`, que só o dono lê) e reaplicada pelo `papeis_e_permissoes.sql` a cada implantação.
- **Servidor em Linux (não é o caso da clínica):** depois do primeiro passo de TLS, `chmod 600 server.key`. O PostgreSQL no Windows não confere a permissão do arquivo.

## 2. Cada computador (Instalador do Cliente)

- `installer/InstaladorCliente.iss` passou a levar `servidor-ca.crt` para `C:\ProgramData\Econcenter`. **O instalador não compila sem esse arquivo**: copie-o do servidor (`C:\Econcenter\Instaladores`) para `installer\` junto do config.ini.
- O app conecta **sempre** com `SslMode.VerifyFull` e com o certificado indicado em `[Servidor] Certificado=` do config.ini. O padrão é `servidor-ca.crt`, ao lado do config.ini.
  - O valor antigo `SSL=` é ignorado; a tela "Conexão com o banco" não oferece mais desligar.
  - Sem o arquivo, ou com o servidor errado, o app não conecta e mostra a mensagem de falha de conexão.
- **Ordem para atualizar uma clínica que já usa o sistema:**
  1. Rodar o Implantador ("Atualizar") no servidor.
  2. Copiar `servidor-ca.crt` para `C:\ProgramData\Econcenter` de cada computador, ou reinstalar o cliente.
  3. Atualizar o app em cada computador.

  Até o passo 2, o app antigo continua conectando só se o config.ini dele já usar TLS. Na prática: faça os três passos no mesmo dia, fora do horário de atendimento.

## 3. Comportamento que mudou no app

- **Login:** se o computador foi revogado, o app registra um computador novo sozinho (com a senha certa).
- **Troca da própria senha:** logo depois de entrar com senha provisória, não pede a atual. Nos outros casos, o banco exige a prova da senha atual (o app usa a do login que acabou de acontecer).
- **Bloqueio por senha errada:** conta por pessoa **e** por origem.
  - Erros vindos de um computador onde a pessoa nunca entrou não trancam a pessoa no computador dela.
  - Os limites ficam entre 3 e 10 erros e no mínimo 5 minutos, valha o que valer a tela.
- **Configurações `seguranca.*`:** só quem tem `cfg_users` muda.
- **Celulares:**
  - Autorizar só com `cfg_sens`, pelo computador.
  - Desativar pelo dono ou por quem tem `cfg_sens`.
  - Desativado não volta: autorize de novo (token novo).
  - Os celulares já pareados continuam funcionando; **o app Android não muda**.
- **Cópia de segurança:**
  - O `pg_dump` roda com o papel `econcenter_copia` (senha entregue pelo banco à sessão provada), com `--enable-row-security -n econ` e TLS verify-full.
  - Sem ninguém logado no computador das cópias, a cópia não roda.
  - Achado nesta revisão: desde a V019 a cópia feita pelo app falhava, porque o app não lia mais `senha_hash`. A V022 corrige.
- **Revogar um computador:** derruba as conexões dele. Se a revogação for desfeita, o app reabre a conexão sozinho (descarta o pool uma vez).

## 4. Banco de desenvolvimento (tools\implantar-dev.ps1)

O script roda o Implantador. Na primeira vez, ele também liga o TLS no PostgreSQL local e grava `C:\ProgramData\Econcenter\servidor-ca.crt`. Os testes do PC passam a conectar com VerifyFull, pelo nome do config.ini (`localhost` ou o nome do PC).
