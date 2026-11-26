# Preparar o computador SERVIDOR da clínica

Roteiro da Fase 1 para deixar o PostgreSQL pronto e seguro na rede da clínica.
O assistente visual do Implantador (Fase 7) fará estes passos sozinho; até lá, siga esta lista.

## 1. Instalar o PostgreSQL 16 (ou mais novo)
- Instalador oficial para Windows (EDB). Porta padrão **5432** — se já houver outro PostgreSQL na máquina, use outra (ex.: 5433) e informe `--porta` ao Implantador.
- Anote a senha do usuário `postgres`: só o Implantador usa. O sistema da clínica usa o usuário `econcenter_app`, sem permissão de apagar nem de mudar a estrutura.

## 2. Rodar o Implantador do Banco
```powershell
Econcenter.Implantador.exe --host localhost --porta 5432
```
Ele cria o banco `econcenter`, aplica as migrações (V001, V002, V003…), cria os papéis, o administrador e o `config.ini`.
Rodar de novo só **atualiza** a estrutura: os dados e a senha do app são mantidos.

## 3. Liberar o banco só para a rede da clínica (`pg_hba.conf`)
Arquivo em `C:\Program Files\PostgreSQL\16\data\pg_hba.conf`. Deixe apenas:
```
# local (o próprio servidor)
host    all          all             127.0.0.1/32      scram-sha-256
host    all          all             ::1/128           scram-sha-256
# computadores da clínica (troque pela faixa da rede local)
hostssl econcenter   econcenter_app  192.168.0.0/24    scram-sha-256
```
E em `postgresql.conf`:
```
listen_addresses = '*'
password_encryption = scram-sha-256
```

## 4. Ligar o SSL
1. Gere um certificado para o nome do computador (ex.: `SERVIDOR`) e copie `server.crt` e `server.key` para a pasta `data`.
2. Em `postgresql.conf`: `ssl = on`.
3. Reinicie o serviço `postgresql-x64-16`.
4. No `config.ini` dos computadores, `SSL=Exigir` (Configurações → Conexão com o banco → "Sim, exigir").

## 5. Firewall e pasta de arquivos
O Instalador (`installer/ImplantadorBanco.iss`) já cria a regra do firewall só para a rede **privada** e compartilha `C:\Econcenter` como `\\SERVIDOR\Econcenter`.

## 6. Conferir
Em qualquer computador da clínica, na tela de login: "▸ Mais informações" mostra os 5 passos do teste de conexão.
O administrador também vê em Configurações → Conexão com o banco.
