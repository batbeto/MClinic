"""Gera V005__modelos_da_medica.sql a partir dos arquivos da médica
(Palavras-chave, CONCLUSÃO e LAUDOS NORMAIS) já convertidos para .txt.
Uso: python gerar_v005.py <pasta_txt> <saida.sql>"""
import sys, os, re, json, glob, unicodedata
sys.path.insert(0, os.path.dirname(__file__))
import parse as P

BASE = sys.argv[1]; SAIDA = sys.argv[2]
P.KW = os.path.join(BASE, 'Palavras-Chave'); P.NORM = os.path.join(BASE, 'LAUDOS_NORMAIS')
q = lambda v: 'NULL' if v is None else "'" + str(v).replace("'", "''") + "'"
js = lambda v: q(json.dumps(v, ensure_ascii=False)) + '::jsonb'
def sa(s): return ''.join(c for c in unicodedata.normalize('NFD', s.lower()) if unicodedata.category(c) != 'Mn').strip()

NOME_ESTRUTURA = {  # arquivo de palavras-chave → nome da estrutura
 'ABDOME':'Abdome','BAÇO':'Baço','BEXIGA':'Bexiga','BOLSA ESCROTAL':'Bolsa escrotal','CERVICAL':'Região cervical',
 'FÍGADO':'Fígado','GLANDULAS SALIVARES':'Glândulas salivares','JOELHO':'Joelho','MAMAS':'Mamas','OBSTÉTRICA':'Obstétrica',
 'OVÁRIOS':'Ovários','PANCREAS':'Pâncreas','PAREDE ABDOMINAL':'Parede abdominal','PRÓSTATA':'Próstata',
 'RETROPERINEO':'Retroperitônio','RINS':'Rins','TIREÓIDE':'Tireoide','TÓRAX':'Tórax','VESÍCULA BILIAR':'Vesícula biliar',
 'VIAS BILIARES':'Vias biliares','ÚTERO':'Útero'}
# laudo normal → (exame existente ou novo, nome do modelo, é o padrão?)
MAPA = {
 'ABDOME TOTAL':('Abdome total','Padrão',True), 'ABDOME SUPERIOR':('Abdome superior','Padrão',True),
 'ABDOME INFERIOR':('Abdome inferior','Padrão',True), 'APARELHO URINÁRIO':('Aparelho urinário','Padrão',True),
 'APARELHO URINÁRIO E PROSTATA':('Aparelho urinário','Com próstata',False), 'PRÓSTATA':('Próstata','Padrão',True),
 'TRANSVAGINAL':('Transvaginal','Padrão',True), 'TRANSVAGINAL CONTROLE DE OVULAÇÃO':('Transvaginal','Controle de ovulação',False),
 'PÉLVICA':('Pélvica','Padrão',True), 'PAREDE ABDOMINAL':('Parede abdominal','Padrão',True),
 'REGIAÕ INGUINAL':('Regiões inguinais','Padrão',True), 'TIREÓIDE':('Tireoide','Padrão',True),
 'REGIÃO CERVICAL':('Região cervical','Padrão',True), 'GLANDULAS SALIVARES':('Glândulas salivares','Padrão',True),
 'OBSTÉTRICA 2º TRIMESTRE':('Obstétrica','2º trimestre',True), 'OBSTÉTRICA 1º TRIMESTRE':('Obstétrica','1º trimestre',False),
 'OBSTÉTRICA 3º TRIMESTRE':('Obstétrica','3º trimestre',False), 'OBSTÉTRICA MUITO INICIAL':('Obstétrica','Muito inicial',False),
 'OBSTÉTRICA GEMELAR 1º TRIMESTRE':('Obstétrica','Gemelar 1º trimestre',False), 'OBSTÉTRICA GEMELAR 3º TRIMESTRE':('Obstétrica','Gemelar 3º trimestre',False),
 'OBSTÉTRICA MORFOLÓGICA 1º TRI (TN)':('Obstétrica morfológica 1º trimestre','Padrão',True),
 'OBSTÉTRICA MORFOLÓGICA 2º TRI (PADRÃO)':('Obstétrica morfológica 2º trimestre','Padrão',True),
 'MORFOLOGICA':('Obstétrica morfológica 3º trimestre','Padrão',True),
 'MAMAS I':('Mamas e regiões axilares','Padrão',True), 'MAMAS II':('Mamas e regiões axilares','Modelo II',False),
 'MAMAS III':('Mamas e regiões axilares','Modelo III',False), 'MAMAS IV':('Mamas e regiões axilares','Modelo IV',False),
 'MAMAS V':('Mamas e regiões axilares','Modelo V',False), 'MAMAS ADOLESCENTE':('Mamas e regiões axilares','Adolescente',False),
 'MAMAS AMAMENTAÇÃO':('Mamas e regiões axilares','Amamentação',False), 'MAMAS GESTAÇÃO':('Mamas e regiões axilares','Gestação',False),
 'MAMAS MASCULINA':('Mamas e regiões axilares','Masculina',False), 'MAMAS (PROTESE MAMÁRIA)':('Mamas e regiões axilares','Prótese mamária',False),
 # exames que ainda não estavam cadastrados (entram com preço 0 para a clínica definir)
 'BOLSA ESCROTAL':('Bolsa escrotal','Padrão',True), 'HIPOCONDRIO DIREITO':('Hipocôndrio direito','Padrão',True),
 'JOELHO':('Joelho','Padrão',True), 'OMBRO':('Ombro','Padrão',True), 'TORNOZELO':('Tornozelo','Padrão',True),
 'REGIÃO AXILAR':('Regiões axilares','Padrão',True), 'REGIÃO DORSAL':('Região dorsal','Padrão',True),
 'REGIÃO PROXIMAL A COXA':('Região proximal da coxa','Padrão',True), 'REGIÃO SACROCOCCÍGEA':('Região sacrococcígea','Padrão',True),
 'TÓRAX':('Região torácica','Padrão',True)}
EXAMES_EXISTENTES = {'Abdome total','Abdome superior','Abdome inferior','Parede abdominal','Regiões inguinais','Aparelho urinário',
 'Próstata','Transvaginal','Pélvica','Obstétrica','Obstétrica morfológica 1º trimestre','Obstétrica morfológica 2º trimestre',
 'Obstétrica morfológica 3º trimestre','Mamas e regiões axilares','Tireoide','Região cervical','Glândulas salivares'}
SECAO_ACHADOS = {  # quando o laudo não tem subtítulos, a estrutura recebe o nome do exame
 'Mamas e regiões axilares':'Mamas','Obstétrica':'Obstétrica','Obstétrica morfológica 1º trimestre':'Obstétrica',
 'Obstétrica morfológica 2º trimestre':'Obstétrica','Obstétrica morfológica 3º trimestre':'Obstétrica'}

def campos(texto):
    t, c = P.campos_de(texto)
    # "# por # por # cm": os números sem unidade herdam a unidade do último
    unid = None
    for x in reversed(c):
        if x['tipo'] == 'numero':
            if x.get('unidade'): unid = x['unidade']
            elif unid: x['unidade'] = unid
    for x in c:
        if x.get('unidade') is None: x.pop('unidade', None)
    return t, c
TEM_BARRA = re.compile(r'[A-Za-zÀ-ú]{3,}\s?/\s?[A-Za-zÀ-ú]{3,}')

out = ["-- =====================================================================",
 "-- Econcenter — V005 — Modelos de laudo da médica (gerado por tools/importar_laudos/gerar_v005.py)",
 "-- Fonte: pastas Palavras-chave, CONCLUSÃO e LAUDOS NORMAIS enviadas pela clínica.",
 "-- Não edite à mão: mude os arquivos de origem e gere de novo ANTES de aplicar,",
 "-- ou crie uma migração nova depois de aplicada.",
 "-- Cabeçalhos com dados de pacientes (Nome, Registro, Solicitante...) são ignorados.",
 "-- =====================================================================",
 "SET search_path = econ, public;", ""]

# 1. catálogo + biblioteca de frases
out.append("-- 1. Estruturas e biblioteca de frases (Palavras-chave)")
n_frases = 0
for f in sorted(glob.glob(P.KW + '/*.txt')):
    arq, frases = P.parse_kw(f)
    if arq.upper().startswith('CONCLUS'): continue
    nome = NOME_ESTRUTURA.get(arq, arq.title())
    out.append(f"INSERT INTO estruturas (nome) SELECT {q(nome)} WHERE NOT EXISTS (SELECT 1 FROM estruturas WHERE econ.sem_acento(nome) = econ.sem_acento({q(nome)}) AND ativo);")
    for i, fr in enumerate(frases):
        t, c = campos(fr['texto'].replace('{', '').replace('}', '') if False else fr['texto'])
        t2, c2 = campos(re.sub(r'\{c\d+\}', '$', fr['texto']))  # recalcula com unidade herdada
        out.append("INSERT INTO estrutura_frases (estrutura_id, grupo, rotulo, texto, campos, conclusao_sugerida, ordem) "
                   f"SELECT id, {q(fr['grupo'])}, {q(fr['rotulo'])}, {q(t2)}, {js(c2)}, {q(fr['conclusao'])}, {i+1} "
                   f"FROM estruturas WHERE econ.sem_acento(nome) = econ.sem_acento({q(nome)}) AND ativo;")
        n_frases += 1
out.append("")

# 2. conclusões
out.append("-- 2. Biblioteca de conclusões")
txt = open(P.KW + '/CONCLUSÃO.txt', encoding='utf-8').read().replace('﻿', '')
itens = re.findall(r'(?ms)^\s*(\d{1,3})\s*[–-]\s*(.+?)(?=^\s*\d{1,3}\s*[–-]|\Z)', txt)
for num, texto in itens:
    texto = ' '.join(texto.split())
    if not texto: continue
    t, c = campos(texto)
    out.append(f"INSERT INTO conclusoes_modelo (texto, campos, ordem) VALUES ({q(t)}, {js(c)}, {int(num)});")
out.append("")

# 3. exames novos
out.append("-- 3. Exames que só existiam nos modelos da médica (preço 0: a clínica define em Exames)")
for exame in sorted({v[0] for v in MAPA.values()} - EXAMES_EXISTENTES):
    out.append(f"INSERT INTO exames (nome, preco_particular, duracao_estimada_min, preparo) SELECT {q(exame)}, 0, 20, 'Sem preparo.' "
               f"WHERE NOT EXISTS (SELECT 1 FROM exames WHERE econ.sem_acento(nome) = econ.sem_acento({q(exame)}) AND ativo);")
out.append("")

# 4. modelos de laudo
out.append("-- 4. Modelos de laudo (LAUDOS NORMAIS). O modelo padrão antigo do exame é substituído:")
out.append("--    as estruturas antigas são desativadas (não apagadas) e o modelo recebe as da médica.")
ex_sel = lambda ex: f"(SELECT id FROM exames WHERE econ.sem_acento(nome) = econ.sem_acento({q(ex)}) AND ativo ORDER BY id LIMIT 1)"
n_mod = n_lin = 0
for f in sorted(glob.glob(P.NORM + '/*.txt')):
    arq = os.path.splitext(os.path.basename(f))[0]
    if arq not in MAPA: continue
    exame, modelo, padrao = MAPA[arq]
    d = P.parse_normal(f)
    # junta "subtítulos" que na verdade são linhas (razões, "Normal:", título repetido)
    secoes = []
    for s in d['secoes']:
        if secoes and (re.search(r'\d|:$', s['nome']) or s['nome'].upper().startswith('ULTRAS')):
            if not s['nome'].upper().startswith('ULTRAS'):
                secoes[-1]['linhas'].append({'texto': s['nome'].rstrip(':') + ':', 'campos': []})
            secoes[-1]['linhas'] += s['linhas']; continue
        secoes.append(s)
    mid = f"(SELECT id FROM exame_modelos WHERE exame_id = {ex_sel(exame)} AND nome = {q(modelo)} AND ativo ORDER BY id DESC LIMIT 1)"
    if padrao:
        out.append(f"UPDATE exame_estruturas SET ativo = false WHERE modelo_id IN (SELECT id FROM exame_modelos WHERE exame_id = {ex_sel(exame)} AND padrao AND ativo);")
        out.append(f"UPDATE exame_modelos SET padrao = false, ativo = false WHERE exame_id = {ex_sel(exame)} AND padrao AND ativo;")
    titulo = d['titulo'].replace('ULTRASONOGRAFIA', 'ULTRASSONOGRAFIA') if d['titulo'] else None
    rodape = ' '.join(d['rodape']) or None
    out.append(f"INSERT INTO exame_modelos (exame_id, nome, padrao, titulo_laudo, linha_tecnica, conclusao_normal, rodape, ordem) "
               f"VALUES ({ex_sel(exame)}, {q(modelo)}, {str(padrao).lower()}, {q(titulo)}, {q(d['tecnica'])}, {q(d['conclusao'])}, {q(rodape)}, {0 if padrao else n_mod + 1});")
    n_mod += 1
    for k, s in enumerate(secoes):
        nome_sec = s['nome']
        if nome_sec == 'Achados': nome_sec = SECAO_ACHADOS.get(exame, exame)
        nome_sec = nome_sec[0].upper() + nome_sec[1:].lower()
        out.append(f"INSERT INTO estruturas (nome) SELECT {q(nome_sec)} WHERE NOT EXISTS (SELECT 1 FROM estruturas WHERE econ.sem_acento(nome) = econ.sem_acento({q(nome_sec)}) AND ativo);")
        out.append(f"INSERT INTO exame_estruturas (exame_id, modelo_id, estrutura_id, nome, texto_normal, ordem) "
                   f"VALUES ({ex_sel(exame)}, {mid}, (SELECT id FROM estruturas WHERE econ.sem_acento(nome) = econ.sem_acento({q(nome_sec)}) AND ativo), {q(nome_sec)}, '', {k+1});")
        es = f"(SELECT id FROM exame_estruturas WHERE modelo_id = {mid} AND nome = {q(nome_sec)} AND ativo ORDER BY id DESC LIMIT 1)"
        for j, ln in enumerate(s['linhas']):
            t, c = campos(re.sub(r'\{c\d+\}', '$', ln['texto']))
            out.append(f"INSERT INTO modelo_linhas (exame_estrutura_id, texto, campos, revisar, ordem) VALUES ({es}, {q(t)}, {js(c)}, {str(bool(TEM_BARRA.search(t))).lower()}, {j+1});")
            n_lin += 1
out.append("")
out.append("INSERT INTO versao_banco (versao, descricao) VALUES (5, 'Modelos de laudo e palavras-chave da médica');")
open(SAIDA, 'w', encoding='utf-8').write('\n'.join(out) + '\n')
print(f'{n_frases} frases, {len(itens)} conclusões, {n_mod} modelos, {n_lin} linhas')
