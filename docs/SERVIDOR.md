# Preparar o computador SERVIDOR da clínica

## Com o assistente (recomendado)
1. Rode `Econcenter-ImplantadorBanco-<versão>.exe` no SERVIDOR (pede permissão de administrador).
2. O assistente de 6 passos faz:
   - **PostgreSQL**: usa o que já estiver instalado; se não houver, instala o PostgreSQL que vem junto
     (dados em `C:\Econcenter\BancoDeDados`, fora da pasta do Google Drive).
   - **Banco e rede**: cria o banco `econcenter` e, se marcado:
     - aceita conexões só da rede da clínica: `pg_hba.conf` com `host econcenter econcenter_app samenet scram-sha-256`
       e `listen_addresses = '*'` (cópia dos arquivos antes da mudança: `*.antes-econcenter`);
     - libera a porta no firewall do Windows **só nas redes privada e de domínio**;
     - compartilha `C:\Econcenter\Arquivos` como `\\SERVIDOR\Econcenter` (laudos em PDF e cópias);
     - deixa as cópias de segurança programadas neste computador (crie a senha das cópias em Integrações).
   - **Administrador**: o primeiro usuário e a senha técnica.
   - **Instalação**: estrutura, usuário do aplicativo (sem poder de apagar) e `config.ini`.
3. O `config.ini` para os outros computadores fica em `C:\Econcenter\Instaladores\config.ini`
   (só administradores leem). Leve por pendrive ou coloque em `installer\config.ini` antes de gerar o Instalador do Cliente.

**Atualizar** (versão nova do sistema): rode o mesmo assistente e escolha "Atualizar estrutura". Ele faz uma cópia
(`C:\ProgramData\Econcenter\AntesDaAtualizacao`) antes de aplicar as migrações; os dados e a senha do app são mantidos.

## Linha de comando (desenvolvimento e automação)
```powershell
Econcenter.Implantador.exe --host localhost --porta 5432 --banco econcenter
```
Faz o banco, a estrutura, os papéis, o administrador e o `config.ini` (pergunta o que faltar). Rede, firewall e pasta
compartilhada só pelo assistente.

## SSL (opcional, recomendado)
1. Gere um certificado para o nome do computador (ex.: `SERVIDOR`) e copie `server.crt` e `server.key` para a pasta de dados.
2. Em `postgresql.conf`: `ssl = on`. Troque `host` por `hostssl` na linha marcada `# econcenter` do `pg_hba.conf`.
3. Reinicie o serviço `postgresql-x64-16`.
4. Nos computadores: Configurações → Conexão com o banco → SSL "Sim, exigir".

## Lembretes
- Deixe o SERVIDOR ligado durante o expediente: todos os outros dependem dele.
- O programa precisa estar aberto no computador das cópias para elas acontecerem no horário.
- Nunca coloque a pasta `BancoDeDados` dentro do Google Drive: só as cópias (cifradas) vão para lá.
