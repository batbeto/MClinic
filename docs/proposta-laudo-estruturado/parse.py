import re, json, os, glob, unicodedata
KW='/tmp/laudos_txt/Palavras-Chave'
DASH=r'[–—-]'
UNITS=r'(cm³|cmᶟ|cm3|cm|mm|ml|mL|g|semanas|dias|%|bpm|mmHg)'
def clean(s): return s.replace('﻿','').replace('\t',' ').strip()
def is_heading(s):
    t=re.sub(r'[^A-Za-zÀ-ú ]','',s)
    return len(s)<60 and t.strip() and t.upper()==t and not s.endswith('.')
def campos_de(texto):
    """troca $ e # por {c1},{c2}... e detecta tipo/unidade"""
    campos=[]; out=''; i=0; n=0
    parts=re.split(r'([$#])',texto)
    res=''
    for k,p in enumerate(parts):
        if p in ('$','#'):
            n+=1; nxt=parts[k+1] if k+1<len(parts) else ''
            m=re.match(r'\s*'+UNITS+r'\b',nxt) or re.match(r'\s*'+UNITS,nxt)
            # número se seguido de unidade ou de "por"
            tipo='numero' if (m or re.match(r'\s*(por|x)\b',nxt)) else 'texto'
            campos.append({'chave':f'c{n}','tipo':tipo,'unidade':(m.group(1) if m else None)})
            res+='{c%d}'%n
        else: res+=p
    return res,campos
def parse_kw(path):
    nome=os.path.splitext(os.path.basename(path))[0]
    lines=[clean(l) for l in open(path,encoding='utf-8',errors='replace')]
    lines=[l for l in lines if l]
    if lines and lines[0].upper().startswith(nome[:4].upper()): lines=lines[1:]
    frases=[]; grupo=None; normal=True; seen=set()
    for l in lines:
        raw=re.sub(r'^F\d+\s*','',l)
        dash=re.match(r'^'+DASH+r'\s*(.*)$',raw)
        body=dash.group(1).strip() if dash else raw
        if not dash and is_heading(raw):
            grupo=raw.title(); normal=False; continue
        rot=None
        m=re.match(r'^([A-ZÀ-Ú0-9][A-ZÀ-Ú0-9 ,/().-]{2,}?)\s*'+DASH+r'\s*(.*)$',body)
        if m and m.group(1).upper()==m.group(1) and re.search('[A-ZÀ-Ú]{3}',m.group(1)):
            rot=m.group(1).strip().title(); body=m.group(2).strip(); normal=False
        if not body: continue
        conc=None
        mc=re.search(r'\(\s*CONCLUS[ÃA]O\s*:\s*(.+?)\)\s*\.?$',body,re.I)
        if mc: conc=mc.group(1).strip(); body=body[:mc.start()].strip()
        key=body.lower()
        if key in seen: continue
        seen.add(key)
        texto,campos=campos_de(body)
        frases.append({'grupo':grupo,'rotulo':rot,'texto':texto,'campos':campos,'padrao':normal,'conclusao':conc})
    return nome,frases
if __name__=='__main__':
    tot=0
    for f in sorted(glob.glob(KW+'/*.txt')):
        n,fr=parse_kw(f)
        if n.upper().startswith('CONCLUS'): continue
        tot+=len(fr)
        print(f'{n}: {len(fr)} frases, {sum(x["padrao"] for x in fr)} padrão, {sum(len(x["campos"]) for x in fr)} campos')
    print('total',tot)
    n,fr=parse_kw(KW+'/FÍGADO.txt')
    for x in fr[:14]: print(json.dumps(x,ensure_ascii=False))

NORM='/tmp/laudos_txt/LAUDOS_NORMAIS'
HEADER=re.compile(r'^(Nome|Solicitante|Conv[êe]nio|Registro|Data|Paciente|Idade|M[ée]dico)\b',re.I)
def opcoes_barra(texto, campos):
    """palavras isoladas a/b/c viram campo de escolha"""
    n=len(campos)
    def rep(m):
        nonlocal n
        ops=[o.strip() for o in m.group(0).split('/')]
        if any(o.lower() in ('e','ou') for o in ops) or len(ops)<2: return m.group(0)
        n+=1; campos.append({'chave':f'c{n}','tipo':'escolha','opcoes':ops,'padrao':ops[0]})
        return '{c%d}'%n
    w=r'[A-Za-zÀ-ú]{3,}'
    return re.sub(w+r'(?:\s?/\s?'+w+r')+',rep,texto), campos
def parse_normal(path):
    nome=os.path.splitext(os.path.basename(path))[0]
    L=[clean(l) for l in open(path,encoding='utf-8',errors='replace')]
    titulo=tecnica=None; secoes=[]; atual=None; conclusao=[]; rodape=[]; em_conc=False
    for l in L:
        if not l or HEADER.match(l) or l.lower().startswith('continua'): continue
        if l.upper().startswith('ULTRASSONOGRAFIA') or l.upper().startswith('ULTRASONOGRAFIA') or l.upper().startswith('ECOGRAFIA') or l.upper().startswith('DOPPLER'):
            if not titulo: titulo=l; continue
        if l.lower().startswith('exame realizado'): tecnica=l; continue
        if l.startswith('*Obrigado') or l.lower().startswith('obs') : rodape.append(l); continue
        if is_heading(l) and len(l)<45:
            if l.upper().startswith('CONCLUS'): em_conc=True; continue
            atual={'nome':l.title(),'linhas':[]}; secoes.append(atual); em_conc=False; continue
        if em_conc: conclusao.append(l); continue
        if l.startswith('*'):  # observação geral do exame
            rodape.insert(0,l); continue
        if atual is None: atual={'nome':'Achados','linhas':[]}; secoes.append(atual)
        t,c=campos_de(l)
        atual['linhas'].append({'texto':t,'campos':c})
    return {'nome':nome,'titulo':titulo,'tecnica':tecnica,'secoes':secoes,'conclusao':' '.join(conclusao) or None,'rodape':rodape}
