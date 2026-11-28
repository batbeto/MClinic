# Gera V002__dados_iniciais.sql a partir das listas abaixo (mesmos dados do protótipo aprovado)
PERMS = [
 ('Agenda', [('ag_ver','Ver a agenda'),('ag_marcar','Marcar e editar horários'),('ag_remover','Remover agendamentos (lixeira)'),('ag_urg','Encaixar urgência')]),
 ('Pacientes', [('pac_ver','Ver pacientes e histórico'),('pac_cad','Cadastrar e editar pacientes'),('pac_desat','Desativar e ativar pacientes')]),
 ('Laudos', [('ld_preencher','Preencher laudos'),('ld_assinar','Assinar laudos'),('ld_enviar','Imprimir e enviar resultados'),('ld_retificar','Reabrir laudo assinado (retificar)')]),
 ('Cadastros', [('ex_cad','Cadastro de exames e textos normais'),('med_cad','Médicos que encaminham')]),
 ('Financeiro', [('fin_caixa','Receber pagamento e caixa do dia'),('fin_ver','Ver financeiro completo e lucro'),('fin_desp','Lançar despesas'),('fin_nf','Emitir notas fiscais')]),
 ('Convênios', [('cv_guias','Guias e autorizações'),('cv_fat','Faturamento, lotes e glosas'),('cv_cad','Cadastro de convênios e tabelas')]),
 ('Configurações', [('cfg_clinica','Clínica, profissional e aparência'),('cfg_horario','Horário de trabalho e exceções'),('cfg_sens','Integrações: WhatsApp, Google Drive e banco'),('cfg_ass','Assinatura digital e nota fiscal'),('cfg_users','Usuários e perfis')]),
]
ALL=[k for g in PERMS for k,_ in g[1]]
PROFS=[
 ('Administrador','Tudo, inclusive usuários e integrações',True,ALL),
 ('Médica','Laudos, assinatura e consulta',False,['ag_ver','pac_ver','pac_cad','ld_preencher','ld_assinar','ld_enviar','ld_retificar','ex_cad','fin_ver']),
 ('Recepção','Agenda, pacientes, caixa e guias',False,['ag_ver','ag_marcar','ag_remover','ag_urg','pac_ver','pac_cad','ld_enviar','med_cad','fin_caixa','fin_nf','cv_guias']),
 ('Auxiliar de laudo','Preenche laudos para a médica assinar',False,['ag_ver','pac_ver','ld_preencher','ld_enviar']),
]
BC='Bexiga cheia: beber 1 litro de água 1 hora antes e não urinar.'
EX=[('Abdome total','40901122',20,'180.00','4.00','Jejum de 8 horas.'),('Abdome superior',None,20,'150.00','4.00','Jejum de 8 horas.'),
('Abdome inferior',None,20,'150.00','4.00',BC),('Parede abdominal',None,20,'150.00','4.00','Sem preparo.'),
('Regiões inguinais',None,20,'150.00','4.00','Sem preparo.'),('Aparelho urinário',None,20,'160.00','4.00',BC),
('Próstata',None,20,'150.00','4.00',BC),('Transvaginal','40901300',20,'170.00','7.00','Bexiga vazia.'),
('Pélvica',None,20,'160.00','4.00',BC),('Obstétrica',None,20,'180.00','4.00','Sem preparo.'),
('Obstétrica morfológica 1º trimestre',None,40,'250.00','6.00','Sem preparo.'),('Obstétrica morfológica 2º trimestre',None,40,'280.00','6.00','Sem preparo.'),
('Obstétrica morfológica 3º trimestre',None,40,'250.00','6.00','Sem preparo.'),
('Mamas e regiões axilares','40901114',20,'160.00','4.00','Sem preparo. Trazer mamografias e ultrassons anteriores.'),
('Tireoide',None,20,'200.00','4.00','Sem preparo.'),('Região cervical',None,20,'160.00','4.00','Sem preparo.'),
('Glândulas salivares',None,20,'160.00','4.00','Sem preparo.')]
N={'Abdome total':[('Fígado','dimensões normais, contornos regulares e ecotextura homogênea.'),('Vesícula biliar','normodistendida, paredes finas, sem cálculos.'),('Vias biliares','sem dilatação.'),('Pâncreas','forma, dimensões e ecotextura normais.'),('Baço','dimensões e ecotextura normais.'),('Rins','tópicos, dimensões normais, sem dilatação ou cálculos.'),('Bexiga','repleta, paredes regulares, conteúdo anecoico.')],
'Abdome superior':[('Fígado','dimensões normais, contornos regulares e ecotextura homogênea.'),('Vesícula biliar','normodistendida, paredes finas, sem cálculos.'),('Pâncreas','forma, dimensões e ecotextura normais.'),('Baço','dimensões e ecotextura normais.')],
'Tireoide':[('Lobo direito','dimensões normais, ecotextura homogênea, sem nódulos.'),('Lobo esquerdo','dimensões normais, ecotextura homogênea, sem nódulos.'),('Istmo','espessura normal.')],
'Transvaginal':[('Útero','em anteversão, contornos regulares, miométrio homogêneo.'),('Endométrio','espessura compatível com a fase do ciclo.'),('Ovário direito','dimensões e aspecto normais.'),('Ovário esquerdo','dimensões e aspecto normais.')],
'Próstata':[('Próstata','dimensões normais, contornos regulares, ecotextura homogênea.'),('Bexiga','repleta, paredes regulares, sem resíduo pós-miccional significativo.')]}
q=lambda v:'NULL' if v is None else "'"+str(v).replace("'","''")+"'"
o=["-- Econcenter — V002 — Dados iniciais (gerado por tools/gerar_v002.py; edite lá)","SET search_path = econ, public;","",
"-- Perfis (Administrador = id 0, fixo)"]
for i,(n,d,f,_) in enumerate(PROFS): o.append(f"INSERT INTO perfis (nome, descricao, fixo) VALUES ({q(n)}, {q(d)}, {str(f).lower()});")
o+=["","-- Permissões"]
i=0
for g,items in PERMS:
  for k,d in items:
    i+=1; o.append(f"INSERT INTO permissoes (chave, grupo, descricao, ordem) VALUES ({q(k)}, {q(g)}, {q(d)}, {i});")
o+=["","-- Permissões de cada perfil (todas as combinações; permitido true/false)"]
for pi,(n,_,_,ks) in enumerate(PROFS):
  for k in ALL: o.append(f"INSERT INTO perfil_permissoes (perfil_id, permissao_chave, permitido) VALUES ({pi}, {q(k)}, {str(k in ks).lower()});")
o+=["","-- Clínica (linha única; dados reais preenchidos em Configurações)","INSERT INTO clinica (id) VALUES (0);","",
"-- Horário padrão: segunda a sexta, 13h às 17h, slots de 20 min"]
for d in range(1,6): o.append(f"INSERT INTO horarios_trabalho (dia_semana, inicio, fim, intervalo_min) VALUES ({d}, '13:00', '17:00', 20);")
o+=["","-- Configurações gerais",
"INSERT INTO configuracoes (chave, valor, descricao) VALUES ('seguranca.tentativas_bloqueio', '5', 'Tentativas de senha antes de bloquear');",
"INSERT INTO configuracoes (chave, valor, descricao) VALUES ('seguranca.bloqueio_minutos', '15', 'Minutos de bloqueio após errar a senha');",
"INSERT INTO configuracoes (chave, valor, descricao) VALUES ('seguranca.logout_inatividade', 'false', 'Nunca sair por inatividade (decisão da cliente)');",
"INSERT INTO configuracoes (chave, valor, descricao) VALUES ('imagens.videos_habilitados', 'false', 'A clínica não usa vídeos');",
"INSERT INTO configuracoes (chave, valor, descricao) VALUES ('imagens.qtd_padrao_laudo', '4', 'Imagens na página 2 do laudo (1 a 8)');",
"INSERT INTO configuracoes (chave, valor, descricao) VALUES ('laudo.trava_minutos', '30', 'Libera a trava em edição após este tempo sem atividade');",
"INSERT INTO configuracoes (chave, valor, descricao) VALUES ('nfse.municipio_ibge', '2402006', 'Caicó/RN — NFS-e padrão nacional');",
"INSERT INTO configuracoes (chave, valor, descricao) VALUES ('nfse.codigo_servico', '40205', 'LC 116 item 4.02');",
"","-- Categorias de despesa"]
for c in ['Aluguel','Energia','Internet e telefone','Salários','Material de consumo','Manutenção de equipamento','Impostos','Contador','Outros']:
  o.append(f"INSERT INTO categorias_despesa (nome) VALUES ({q(c)});")
o+=["","-- Exames (IDs a partir de 0 → EX-000000). TUSS vazio = confirmar com o convênio."]
for n,t,d,p,c,pr in EX:
  o.append(f"INSERT INTO exames (nome, codigo_tuss, duracao_estimada_min, preco_particular, custo_estimado, preparo) VALUES ({q(n)}, {q(t)}, {d}, {p}, {c}, {q(pr)});")
o+=["","-- Estruturas com texto Normal padrão"]
for n,lst in N.items():
  for j,(e,tx) in enumerate(lst):
    o.append(f"INSERT INTO exame_estruturas (exame_id, nome, texto_normal, ordem) SELECT id, {q(e)}, {q(tx)}, {j+1} FROM exames WHERE nome = {q(n)};")
o+=["","INSERT INTO versao_banco (versao, descricao) VALUES (2, 'Dados iniciais');",""]
import sys; open(sys.argv[1],'w',encoding='utf-8').write("\n".join(o))
