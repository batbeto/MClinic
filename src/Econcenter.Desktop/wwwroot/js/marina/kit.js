// CÓPIA de docs/marina/kit.js para o app (Parte 03) — não editar aqui: mude em docs/marina e copie de novo (o teste docs/marina/testes/ponte.js confere).
// PROTÓTIPO — Marina: peças compartilhadas pelas telas (Laudos, Agenda, Início) e pelo celular.
// As mudanças no laudo viram PROPOSTAS (como um branch): o laudo só muda quando a Dra. confirma no PC.
const MZ = {
  curto(n) { const w = String(n).split(' '), c = new Set(['da', 'das', 'de', 'do', 'dos', 'e']); const seg = w.slice(1).find(x => !c.has(x.toLowerCase())); return w[0] + (seg ? ' ' + seg : ''); },
  // Armazenamento: ponto único de troca (Parte 03). No protótipo é o localStorage; no app, a ponte com o C#
  // (wwwroot/js/marina/ponte.js chama MZ.usarArmazem). Para o kit é sempre síncrono: quem fala com o banco é a ponte.
  armazem: {
    ler(k) { try { const v = window.localStorage.getItem(k); return v ? JSON.parse(v) : null; } catch (e) { return null; } },
    gravar(k, v) { try { window.localStorage.setItem(k, JSON.stringify(v)); } catch (e) {} },
  },
  usarArmazem(a) { MZ.armazem = a; },
  ler(k) { return MZ.armazem.ler(k); },
  gravar(k, v) { MZ.armazem.gravar(k, v); },
  // modelos da tela Laudos ({modelo, titulo, ...}) → formato do motor
  modelosParaMotor(MOD) { const o = {}; for (const [ex, l] of Object.entries(MOD)) o[ex] = l.map(m => [m.modelo, m.titulo || '', m.tecnica || '', m.conclusao || '', m.rodape || '', (m.estruturas || []).map(e => [e.nome, e.linhas])]); return o; },
  biblioteca() { return MZ.ler('econ.marina.biblioteca') || { frases: {}, conclusoes: [] }; },
  libComBiblioteca(LIB) { const b = MZ.biblioteca(), o = {}; for (const [k, v] of Object.entries(LIB)) o[k] = v.slice(); for (const [k, v] of Object.entries(b.frases)) o[k] = [...(o[k] || []), ...v]; return o; },
  concComBiblioteca(CONC) { return [...CONC, ...MZ.biblioteca().conclusoes]; },
  propostas() { return MZ.ler('econ.marina.propostas') || {}; },
  propostasDe(key) { return MZ.propostas()[key] || []; },
  gravarPropostas(key, lista) { const t = MZ.propostas(); if (lista.length) t[key] = lista; else delete t[key]; MZ.gravar('econ.marina.propostas', t); },
  // laudo novo no formato da tela Laudos
  novoLaudoL(MOD, exame) { const l = MOD[exame] || []; const m = l.find(x => x.padrao) || l[0] || { estruturas: [], titulo: 'ULTRASSONOGRAFIA ' + exame.toUpperCase(), conclusao: '' };
    return { mi: Math.max(0, l.indexOf(m)), usa: true, livre: '', titulo: m.titulo || '', tecnica: m.tecnica || '', rodape: m.rodape || '', conclusao: m.conclusao || 'Exame ultrassonográfico dentro dos limites da normalidade.',
      ests: (m.estruturas || []).map(e => ({ nome: e.nome, imp: true, adicional: false, linhas: e.linhas.map(x => ({ t: x[0], c: x[1] || [], v: {}, imp: !x[2], origem: 'modelo' })) })), inicio: [], antesConc: [], usadas: [] }; },
  // laudo da tela Laudos → formato do motor
  laudoParaMotor(L, exame) {
    return { exame, modeloIdx: L.mi || 0, estruturas: L.ests.map(e => ({ nome: e.nome, linhas: e.linhas.map(l => ({ texto: l.t, origem: l.origem, campos: l.c || [], valores: (l.c || []).map(c => (l.v || {})[c.chave] || '') })) })),
      conclusoes: [{ texto: L.conclusao || '', campos: [], valores: [] }] };
  },
  preencher(l) { return l.t.replace(/\{(c\d+)\}/g, (m, k) => (l.v && l.v[k]) || '____'); },
  // aplica uma proposta no laudo (formato da tela Laudos) — usado ao confirmar e para pré-visualizar o "branch"
  aplicar(L, p) {
    const n = JSON.parse(JSON.stringify(L));
    const est = (nome, criar) => { let e = n.ests.find(x => x.nome === nome); if (!e && criar) { e = { nome, imp: true, adicional: true, linhas: [] }; n.ests.push(e); } return e; };
    const linha = x => ({ t: x.t, c: x.c || [], v: { ...(x.v || {}) }, imp: true, origem: 'frase', ...(x.conc ? { conc: x.conc } : {}) });
    if (p.tipo === 'incluir') { const e = est(p.est, true), i = p.aposT ? e.linhas.findIndex(l => l.t === p.aposT) : -1, k = p.antesT ? e.linhas.findIndex(l => l.t === p.antesT) : -1;
      if (i >= 0) e.linhas.splice(i + 1, 0, linha(p.nova)); else if (k >= 0) e.linhas.splice(k, 0, linha(p.nova)); else if (p.inicio) e.linhas.unshift(linha(p.nova)); else e.linhas.push(linha(p.nova)); }
    else if (p.tipo === 'trocar') { const e = est(p.est, true), i = e.linhas.findIndex(l => l.t === p.alvo); if (i >= 0) e.linhas[i] = { ...linha(p.nova), origem: e.linhas[i].origem === 'modelo' && p.nova.t === p.alvo ? 'modelo' : 'frase' }; else e.linhas.push(linha(p.nova)); }
    else if (p.tipo === 'tirar') { const e = est(p.est); if (e) { const i = e.linhas.findIndex(l => l.t === p.alvo); if (i >= 0) e.linhas.splice(i, 1); } }
    else if (p.tipo === 'tirar_estrutura') n.ests = n.ests.filter(e => e.nome !== p.est);
    // ordem (Esp. §11): mover só muda a posição; texto, valores, sugestões e histórico vão junto
    else if (p.tipo === 'mover' || p.tipo === 'mover_estrutura') { const arr = p.tipo === 'mover' ? (est(p.est) || { linhas: [] }).linhas : n.ests, chave = p.tipo === 'mover' ? (x => x.t) : (x => x.nome), alvo = p.tipo === 'mover' ? p.alvo : p.est;
      const i = arr.findIndex(x => chave(x) === alvo); if (i >= 0) { const [x] = arr.splice(i, 1); let j = p.modo === 'inicio' ? 0 : p.modo === 'fim' ? arr.length : arr.findIndex(y => chave(y) === p.ref); if (j < 0) j = i; else if (p.modo === 'apos') j++; arr.splice(j, 0, x); } }
    else if (p.tipo === 'trocar_pos' || p.tipo === 'trocar_estruturas') { const arr = p.tipo === 'trocar_pos' ? (est(p.est) || { linhas: [] }).linhas : n.ests, chave = p.tipo === 'trocar_pos' ? (x => x.t) : (x => x.nome);
      const i = arr.findIndex(x => chave(x) === (p.tipo === 'trocar_pos' ? p.alvo : p.est)), j = arr.findIndex(x => chave(x) === p.com); if (i >= 0 && j >= 0) [arr[i], arr[j]] = [arr[j], arr[i]]; }
    else if (p.tipo === 'ordenar_estruturas') { const pos = e => { const k = p.ordem.indexOf(e.nome); return k < 0 ? 999 : k; }; n.ests = n.ests.map((e, k) => [e, k]).sort((a, b) => pos(a[0]) - pos(b[0]) || a[1] - b[1]).map(x => x[0]); }
    else if (p.tipo === 'incluir_estrutura') { if (!n.ests.some(e => e.nome === p.est)) { let i = n.ests.length; if (p.pos === 'inicio') i = 0; else if (p.pos) { const j = n.ests.findIndex(e => e.nome === p.pos); if (j >= 0) i = j + 1; } n.ests.splice(i, 0, { nome: p.est, imp: true, adicional: true, linhas: p.nova ? [linha(p.nova)] : [] }); } }
    else if (p.tipo === 'restaurar') est(p.est, true).linhas = JSON.parse(JSON.stringify(p.linhas));
    else if (p.tipo === 'normal') est(p.est, true).linhas = p.linhas.map(x => ({ ...linha(x), origem: 'modelo' }));
    else if (p.tipo === 'conclusao') { const t = MZ.preencher(p.nova); const normal = /limites da normalidade|ecograficamente norma/i.test(n.conclusao || '');
      n.conclusao = (p.modo === 'trocar' || normal || !(n.conclusao || '').trim()) ? t : n.conclusao.trim() + ' ' + t; }
    return n;
  },
  descrever(p) {
    const D = { incluir: p.estNova ? 'Incluir a estrutura ' + p.est + ' com:' : 'Incluir em ' + p.est + ':', trocar: 'Trocar por:', tirar: 'Tirar esta linha', tirar_estrutura: 'Tirar a estrutura ' + p.est + ' do laudo',
      normal: p.est + ' volta ao texto normal do modelo:', incluir_estrutura: 'Incluir a estrutura ' + p.est + ' (campo vazio para a descrição)', restaurar: p.est + ' volta a como estava antes:', mover: p.desc || 'Mudar de lugar:', trocar_pos: p.desc || 'Trocar de lugar:', mover_estrutura: p.desc || 'Mudar a estrutura de lugar', trocar_estruturas: p.desc || 'Trocar as estruturas de lugar', ordenar_estruturas: 'As estruturas voltam à ordem de antes', conclusao: p.modo === 'trocar' ? 'Conclusão passa a ser:' : 'Conclusão:' };
    return D[p.tipo] || p.tipo;
  },
  // ===== Especificação funcional (07/12/2026): mesmas regras no PC, no celular e na página de teste (§11) =====
  // Estados iguais aos do módulo alteracoes-provisorias.js da biblioteca central.
  ESTADO: { propor: 'provisória', editar: 'editada', confirmar: 'confirmada', rejeitar: 'rejeitada', desfazer: 'desfeita', reabrir: 'provisória de novo', restaurar: 'restauração provisória', revisar: 'estrutura revisada', conflito: 'conflito (nada mudou)', finalizar: 'exame confirmado', imprimir: 'enviado à impressora' },
  // §3.1 números só para organizar a tela e a voz: nunca entram no texto do laudo nem na impressão
  numeros(L) { const o = {}; (L.ests || []).forEach((e, i) => { o[e.nome] = i + 1; }); return o; },
  // linhas numeradas em sequência no laudo todo (1, 2, 3…): a Doutora diz "tira a linha 5"
  numerosLinhas(L) { let n = 0; return (L.ests || []).map(e => e.linhas.map(() => ++n)); },
  // número de cada sugestão: a linha que ela muda; se cria texto novo, o próximo número livre (só na tela)
  numerosSugestoes(L, props) {
    let tot = 0; const linhaDe = {};
    (L.ests || []).forEach(e => e.linhas.forEach(l => { tot++; linhaDe[e.nome + '\u0001' + l.t] = tot; }));
    const o = {}; let prox = tot;
    for (const p of props) { const n = ['trocar', 'tirar', 'mover', 'trocar_pos'].includes(p.tipo) ? linhaDe[p.est + '\u0001' + p.alvo] : null; o[p.id] = n || ++prox; }
    return o;
  },
  linhaPorNumero(L, n) { let c = 0; for (const e of L.ests || []) for (const l of e.linhas) if (++c === n) return { est: e.nome, l }; return null; },
  estPorNumero(L, n) { const e = (L.ests || [])[n - 1]; return e ? e.nome : null; },
  textoProp(p) { if (p.tipo === 'mover' || p.tipo === 'trocar_pos') return String(p.alvo).replace(/\{c\d+\}/g, '___') + (p.comTxt ? ' ⇄ ' + p.comTxt : '');
    if (p.tipo === 'mover_estrutura' || p.tipo === 'trocar_estruturas') return p.desc || p.est + (p.com ? ' ⇄ ' + p.com : ''); if (p.tipo === 'ordenar_estruturas') return p.ordem.join(', ');
    return p.nova ? MZ.preencher(p.nova) : (p.tipo === 'normal' || p.tipo === 'restaurar') ? p.linhas.map(x => MZ.preencher(x)).join(' ') : p.tipo === 'tirar' ? String(p.alvo).replace(/\{c\d+\}/g, '___') : p.tipo === 'incluir_estrutura' ? '(campo vazio para a descrição)' : p.tipo === 'tirar_estrutura' ? '(estrutura sai do laudo)' : ''; },
  // impressão digital da sugestão: se mudar depois que a Doutora ouviu/viu, é conflito
  assinatura(p) { return JSON.stringify([p.id, p.tipo, p.est || '', p.alvo || '', p.nova ? [p.nova.t, p.nova.v] : '', p.linhas ? p.linhas.map(x => [x.t, x.v]) : '', p.modo || '', p.ref || '', p.com || '']); },
  // §13 histórico: cada passo, com estrutura, antes/depois, hora, origem e estado
  historico(key) { return ((MZ.ler('econ.marina.historico') || {})[key]) || []; },
  // proposta que volta uma estrutura a como estava antes de uma mudança confirmada (u = evento do histórico com "antes")
  inversa(u, nome, base) { if (u.antes.ordem) return { ...base, tipo: 'ordenar_estruturas', est: nome, ordem: u.antes.ordem };
    return u.antes.conclusao !== undefined ? { ...base, tipo: 'conclusao', modo: 'trocar', nova: { t: u.antes.conclusao, c: [], v: {} } } : u.antes.nova ? { ...base, tipo: 'tirar_estrutura', est: nome } : { ...base, tipo: 'restaurar', est: nome, linhas: u.antes.linhas }; },
  registrar(key, ev) { const t = MZ.ler('econ.marina.historico') || {}, l = t[key] || (t[key] = []); l.push({ em: new Date().toTimeString().slice(0, 5), ts: Date.now(), ...ev }); if (l.length > 300) l.splice(0, l.length - 300); MZ.gravar('econ.marina.historico', t); },
  // §17 estrutura revisada (não finaliza nada; só diz que a Doutora conferiu)
  revisadas(key) { return ((MZ.ler('econ.marina.revisadas') || {})[key]) || {}; },
  marcarRevisada(key, nome, on) { const t = MZ.ler('econ.marina.revisadas') || {}, r = t[key] || (t[key] = {}); if (on) r[nome] = new Date().toTimeString().slice(0, 5); else delete r[nome]; MZ.gravar('econ.marina.revisadas', t); },
  // §8 estrutura selecionada (o PC e o celular acompanham)
  selecao(key) { const s = MZ.ler('econ.marina.sel'); return s && s.key === key ? s.nome : null; },
  selecionarEst(key, nome) { MZ.gravar('econ.marina.sel', { key, nome, t: Date.now() }); },
  // §9/§12/§18 decisão da Doutora sobre sugestões. Função pura sobre o laudo: quem guarda o laudo grava o resultado.
  // vistos = assinaturas do que a Doutora viu/ouviu; se a sugestão mudou ou já foi decidida, não mexe em nada (conflito).
  decidir(key, L, acao, ids, quem, vistos) {
    const props = MZ.propostasDe(key), feitas = [], faltam = [], mudaram = [];
    for (const id of ids) { const p = props.find(x => x.id === id); if (!p) { faltam.push(id); continue; } if (vistos && vistos[id] && vistos[id] !== MZ.assinatura(p)) { mudaram.push(p); continue; } feitas.push(p); }
    if (faltam.length || mudaram.length) { MZ.registrar(key, { acao: 'conflito', ids, onde: quem.onde, origem: quem.origem, txt: mudaram.length ? 'A sugestão mudou antes da decisão: ' + MZ.textoProp(mudaram[0]) : 'A sugestão já tinha sido decidida' }); return { L, feitas: [], conflito: true, mudaram, faltam }; }
    for (const p of feitas) {
      const e = L.ests.find(x => x.nome === p.est);
      const antes = MZ.DE_ESTRUTURAS.includes(p.tipo) ? { ordem: L.ests.map(x => x.nome) } : p.tipo === 'conclusao' ? { conclusao: L.conclusao } : e ? { linhas: JSON.parse(JSON.stringify(e.linhas)) } : { nova: true };
      if (acao === 'confirmar') { L = MZ.aplicar(L, p); if (p.est && !MZ.DE_ESTRUTURAS.includes(p.tipo)) MZ.marcarRevisada(key, p.est, false); }
      MZ.registrar(key, { acao, id: p.id, est: p.est || 'Conclusão', tipo: p.tipo, txt: MZ.textoProp(p), descricao: MZ.descrever(p), antes: acao === 'confirmar' ? antes : undefined, prop: p, restaura: p.restaura, desfeito: p.desfeito, onde: quem.onde, origem: quem.origem });
    }
    MZ.gravarPropostas(key, props.filter(x => !feitas.includes(x)));
    return { L, feitas, conflito: false };
  },
  BT_SETA: 'flex:none;width:26px;height:26px;padding:0;border-radius:7px;border:1px solid #CFE0DF;background:#fff;color:#0B5554;font:700 14px/1 Inter,sans-serif;cursor:pointer;display:inline-flex;align-items:center;justify-content:center',
  // ===== Folha A4 (mesmas regras da impressão do PC): itens como o texto() da tela Laudos, área útil ~700px por página,
  // 2 colunas com mais de 3 estruturas, nunca corta uma frase, título da estrutura não fica sozinho no fim da página,
  // da página 2 em diante cabeçalho curto (paciente, exame, "Continuação"). No app: o mesmo PdfLaudo para PC e celular.
  itensImpressao(L) {
    const out = [], norm = t => { t = String(t || '').trim(); return t ? t.charAt(0).toUpperCase() + t.slice(1) : t; };
    if (L.titulo) out.push({ t: L.titulo, k: 'tit' }); if (L.tecnica) out.push({ t: L.tecnica, k: 'tec' });
    (L.inicio || []).filter(x => x.t && x.t.trim()).forEach(x => out.push({ t: norm(x.t), k: 'cons' }));
    (L.ests || []).forEach(e => { const ls = e.linhas.filter(l => l.imp !== false && l.t.trim()); if (e.imp === false || !ls.length) return;
      out.push({ t: e.nome.toUpperCase(), k: 'sec', est: true }); ls.forEach(l => out.push({ t: MZ.preencher(l).trim(), k: l.origem === 'consid' ? 'cons' : 'lin', est: true })); });
    (L.antesConc || []).filter(x => x.t && x.t.trim()).forEach(x => out.push({ t: norm(x.t), k: 'cons' }));
    out.push({ t: 'CONCLUSÃO', k: 'sec' }); out.push({ t: norm(L.conclusao), k: 'conc' }); if (L.rodape) out.push({ t: L.rodape, k: 'rod' });
    return out;
  },
  paginasLaudo(L) {
    const itens = MZ.itensImpressao(L), nEst = itens.filter(x => x.k === 'sec' && x.est).length, duas = nEst > 3, cpl = duas ? 46 : 100;
    const alt = x => x.k === 'tit' ? 26 : x.k === 'tec' ? 19 * Math.max(1, Math.ceil(x.t.length / 100)) : x.k === 'sec' ? 22 : x.k === 'conc' ? 21 * Math.max(1, Math.ceil(x.t.length / 85)) : x.k === 'rod' ? 20 * Math.max(1, Math.ceil(x.t.length / 120)) : 19 * Math.max(1, Math.ceil(x.t.length / (x.est ? cpl : 100)));
    const peso = x => (duas && x.est ? alt(x) / 2 : alt(x)), pags = [[]]; let usado = 0;
    itens.forEach((x, i) => { const area = pags.length === 1 ? 700 : 760, h = peso(x) + (x.k === 'sec' && itens[i + 1] ? peso(itens[i + 1]) : 0);
      if (usado + h > area && pags[pags.length - 1].length) { pags.push([]); usado = 0; } pags[pags.length - 1].push(x); usado += peso(x); });
    const ST = { tit: 'font-weight:750;font-size:17px;letter-spacing:-0.01em;text-align:center;margin-bottom:2px', tec: 'font-size:12px;color:#6B7877;margin-bottom:6px;text-align:center', sec: 'font-weight:700;font-size:11px;margin-top:10px;letter-spacing:0.12em;color:#0F3B3A;break-after:avoid', lin: 'font-size:13px;line-height:1.45;break-inside:avoid', cons: 'font-size:13px;line-height:1.45;break-inside:avoid', rod: 'font-size:12px;color:#4F6463;margin-top:8px', conc: 'font-size:13px;line-height:1.45;font-weight:600;break-inside:avoid' };
    const px = n => 'calc(' + n + ' * 100cqw / 794)';   // A4 = 794px de largura: tudo proporcional à folha, na tela e no papel
    const estilo = k => ST[k].replace(/(\d+)px/g, (m, n) => px(n));
    return pags.map((p, n) => { const blocos = []; p.forEach(x => { const col = duas && x.est, b = blocos[blocos.length - 1]; if (b && b.col === col) b.itens.push({ t: x.t, style: estilo(x.k) }); else blocos.push({ col, itens: [{ t: x.t, style: estilo(x.k) }] }); });
      return { num: n + 1, total: pags.length, primeira: n === 0, continua: n > 0, rodape: 'Página ' + (n + 1) + ' de ' + pags.length,
        blocos: blocos.map(b => ({ itens: b.itens, style: b.col ? 'column-count:2;column-gap:' + px(28) : '' })) }; });
  },
  filaImpressao() { return MZ.ler('econ.impressao.fila') || []; },
  ordenarFila(ps) { const o = MZ.ler('econ.fila') || [], pos = c => { const k = o.indexOf(c); return k < 0 ? 1e9 : k; }; return ps.map((p, i) => [p, i]).sort((a, b) => pos(a[0].code) - pos(b[0].code) || a[1] - b[1]).map(x => x[0]); },
  // hora em que a recepção marcou a chegada (último registro "→ Aguardando" do atendimento)
  horaChegada(log) { const l = [...(log || [])].reverse().find(t => /Aguardando|chegada|encaixou/.test(t) && /\d{2}:\d{2}/.test(t)); const m = l && l.match(/(\d{2}:\d{2})/); return m ? m[1] : ''; },
  DE_ESTRUTURAS: ['mover_estrutura', 'trocar_estruturas', 'ordenar_estruturas'],
  POR_PAGINA: 12,
  distancia(a, b) { const d = Array.from({ length: a.length + 1 }, (_, i) => [i]); for (let j = 1; j <= b.length; j++) d[0][j] = j; for (let i = 1; i <= a.length; i++) for (let j = 1; j <= b.length; j++) d[i][j] = Math.min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1)); return d[a.length][b.length]; },
  // "a terceira", "coloque a quarta e a quinta", "3 e 5", "terceira quarta e quinta" → [2, 3, 4]
  ordinais(t) {
    const W = { primeira: 1, primeiro: 1, segunda: 2, segundo: 2, terceira: 3, terceiro: 3, quarta: 4, quarto: 4, quinta: 5, quinto: 5, sexta: 6, sexto: 6, setima: 7, setimo: 7, oitava: 8, oitavo: 8, nona: 9, nono: 9, decima: 10, decimo: 10 };
    const out = [], tk = String(t).replace(/decima (primeira|primeiro)/g, '11').replace(/decima (segunda|segundo)/g, '12').split(/[\s,]+/);
    for (const w of tk) { const n = W[w] || (/^\d{1,2}$/.test(w) ? +w : 0); if (n && !out.includes(n - 1)) out.push(n - 1); }
    return out;
  },
  // catálogo de tudo o que a Marina entende (mostrado na página de teste e em docs/marina/COMANDOS.md)
  COMANDOS: [
    { g: 'Chamar, parar e conversar', x: ['Marina', 'pare / espera / chega (ela se cala na hora)', 'não leia, só quando eu pedir', 'obrigada, Marina', 'o que eu posso falar? / ajuda'] },
    { g: 'Pacientes e exames', x: ['abre a Maria / abrir Maria Graças / Maria Graças', 'abrir tireoide / próximo exame / exame anterior', 'próximo paciente', 'abre o José → “sim” para começar o atendimento'] },
    { g: 'Andar pelo laudo', x: ['vai para a estrutura 3 / vai para o fígado', 'próxima estrutura / estrutura anterior', 'ler a linha 5 / ler a conclusão / ler o fígado / ler o laudo todo'] },
    { g: 'Ditar (fica em amarelo até confirmar)', x: ['fígado com esteatose leve', 'rim direito 11 por 5', 'escreve: pequeno cisto simples de 0,8 cm (texto livre só entra com “escreve”, “anota”, “coloca”)', 'na conclusão: esteatose hepática leve', 'm17 (código da frase)'] },
    { g: 'Adicionar', x: ['adicionar estrutura (mostra a lista) / adiciona a estrutura apêndice', 'adicionar linha / adicionar frase no fígado / adicionar linha bexiga / me dê opções (mostra as frases)', 'adicionar linha Adalberto Maia da Silva (escreve a linha)', 'quais frases tem do baço? / me lembra as frases', 'quais conclusões eu tenho? / opções de conclusão', 'depois da linha 3 escreve …', 'adicionar uma descrição ao fígado'] },
    { g: 'Escolher numa lista (nada é lido sem pedir)', x: ['coloque a terceira', 'coloque a terceira, a quarta e a quinta', 'então quarta opção … e quinta opção (a lista continua aberta)', 'ler a primeira / ler as opções', 'mais opções', 'nenhuma / cancela'] },
    { g: 'Editar e tirar', x: ['editar / editar linha 3 / editar linha 3 para …', 'troca a linha 2 por …', 'tira a linha 4 / tira o baço', 'editar a conclusão para …', 'preencher normal o fígado'] },
    { g: 'Mudar de lugar (pela voz fica em amarelo; botões ↑ ↓ entram direto)', x: ['mover linha 7 pra baixo / linha 7 pra cima', 'desce a linha 7 / sobe a linha 7 / desce a linha 7 duas vezes', 'mover linha 7 para depois da 9 / coloca a linha 7 antes da 3', 'mover a linha 7 para o começo / para o fim', 'substituir linha 5 com a 8 / troca as linhas 4 e 5 (trocam de lugar)', 'mover a linha 7 para o fígado (pergunta antes: sai de uma estrutura e entra na outra)', 'sobe a estrutura 3 / desce o fígado / mover o baço para depois do fígado', 'troca as estruturas 2 e 3 / mover a vesícula para o começo'] },
    { g: 'Pesquisar no banco', x: ['procura cisto / pesquisa hemangioma', 'listar tudo do pâncreas'] },
    { g: 'Decidir sugestões', x: ['confirmar linha 1 / linha 1 confirmar / rejeitar linhas 2 e 3', 'rejeita linha 1, rejeita linha 2, rejeita linha 3', 'confirmar / rejeitar (a única amarela)', 'confirmar tudo / rejeitar tudo', 'confirmar todas as alterações do fígado'] },
    { g: 'Revisar', x: ['marcar como revisada / marca o fígado como revisado', 'mamas revisadas / fígado conferido', 'desmarcar revisada do fígado / remover revisão do fígado', 'confirmar todas as revisões'] },
    { g: 'Desfazer', x: ['desfaz (um passo por vez: sugestão, confirmar, rejeitar, editar, botão, revisão)', 'tem sim, você rejeitou / traz de volta', 'restaura o fígado'] },
    { g: 'Fechar o exame', x: ['confirmar laudo / salvar e finalizar', 'imprimir o laudo / imprimir no PC (fica na fila do PC) / imprimir no celular / gerar PDF', 'reabrir o laudo', 'mostra o histórico / fecha o histórico', 'como está o laudo? (resumo)'] },
    { g: 'Ligar e desligar a Marina', x: ['Marina, desativar / desligar Marina / quero trabalhar manualmente (botão ⏻ no canto)', 'Marina, ativar / pode voltar a me ajudar', 'desligada, ela não mexe em nada; os botões do laudo continuam'] },
    { g: 'Valores (caixas laranja)', x: ['mostrar os campos vazios', 'linha 8, primeiro valor 10,5', 'o segundo valor da linha 8 é 4,2', 'altere o segundo valor da linha 8 para 3', 'digitar direto na caixa laranja do laudo (Enter ou sair da caixa)'] },
    { g: 'Ensinar', x: ['aprende: …', 'aprende conclusão: …', 'quando eu disser fígado brilhante é esteatose leve'] },
  ],
  // celular → PC (no sistema real: tabela marina_propostas + NOTIFY)
  pedirAoPC(pedido) { const l = MZ.ler('econ.marina.pedidos') || []; l.push({ ...pedido, n: Date.now() + '-' + Math.random().toString(36).slice(2, 6) }); MZ.gravar('econ.marina.pedidos', l.slice(-30)); },
  // §19 impressão: só conteúdo aprovado; sem números, sem amarelo, sem robô nem botões
  textoImpressao(L) {
    const out = []; if (L.titulo) out.push(L.titulo); if (L.tecnica) out.push(L.tecnica);
    for (const e of L.ests) { if (e.imp === false) continue; const ls = e.linhas.filter(l => l.imp !== false).map(l => MZ.preencher(l).trim()).filter(Boolean); if (ls.length) out.push(e.nome.toUpperCase() + ':', ...ls); }
    out.push('CONCLUSÃO:', L.conclusao || ''); if (L.rodape) out.push(L.rodape); return out;
  },
  // laudo guardado (página de teste; no PC a tela Laudos é a dona do laudo)
  laudoGuardado(key, MOD) { const t = MZ.ler('econ.laudos.pc') || {}; return t[key] ? t[key].L : MZ.novoLaudoL(MOD, key.split('|')[1]); },
  decidirGuardado(key, MOD, acao, ids, quem, vistos, revisar) {
    const r = MZ.decidir(key, MZ.laudoGuardado(key, MOD), acao, ids, quem, vistos);
    if (!r.conflito) { const t = MZ.ler('econ.laudos.pc') || {}; t[key] = { ...(t[key] || {}), L: r.L }; MZ.gravar('econ.laudos.pc', t); if (revisar) MZ.marcarRevisada(key, revisar, true); }
    return r;
  },
  // o PC executa o que veio do celular; se deu conflito, avisa o celular
  processarPedidos(fazer) {
    const l = MZ.ler('econ.marina.pedidos') || []; if (!l.length) return 0; MZ.gravar('econ.marina.pedidos', []);
    for (const p of l) { const r = fazer(p); if (r && r.conflito) MZ.gravar('econ.marina.aviso', { para: p.quem && p.quem.onde, ts: Date.now(), msg: 'Doutora, a sugestão que a senhora decidiu pelo celular já tinha mudado ou sido decidida no PC. Não mexi em nada; veja a lista atualizada.' }); }
    return l.length;
  },
  IMPRESSORAS: ['Impressora da sala de laudos', 'Impressora da recepção'],
  IMPRESSAO: { preparado: 'Laudo preparado para impressão', solicitado: 'Envio para a impressora solicitado…', enviado: 'Documento enviado à impressora', concluido: 'Impressão concluída' }
};

// Assistente: a Marina conversa, ouve e age. host = componente da tela; opts.contexto() diz qual laudo está em foco.
// Quando chamada, ela assume a tela (o app continua funcionando atrás) e fica ouvindo a Doutora.
class MarinaAssistente {
  constructor(host, opts) {
    this.h = host; this.o = opts;
    this.montarMotor();
    this.rec = null; this.parar = true; this.pausada = false;
    this.visto = {};   // assinatura das sugestões que a Doutora já viu/ouviu (§18: não decidir sobre algo que mudou)
    try { window.addEventListener('storage', ev => { if (ev.key === 'econ.marina.aviso') { const a = MZ.ler('econ.marina.aviso'); if (a && a.para === this.o.onde && a.ts > (this.ultAviso || 0)) { this.ultAviso = a.ts; this.encosta(a.msg); } } }); } catch (e) {}
    host.state = host.state || {};
    // celular: mãos livres e respostas em voz alta sempre ligados (pedido da cliente)
    if (opts.sempre) setTimeout(() => { try { this.ligarMic(); } catch (e) {} }, 400);
    host.state.mz = { palco: false, modo: 'cheio', resumo: false, historico: false, estado: 'parada', conversa: [], parcial: '', ouvindo: false, maosLivres: !!opts.sempre, falar: true, pend: null, conf: null, erroMic: '', texto: '', hist: [], saudou: false, verConversa: false };
  }
  montarMotor() {
    const d = this.o.dados;
    this.motor = new MarinaMotor(MZ.modelosParaMotor(d.MOD), MZ.libComBiblioteca(d.LIB), MZ.concComBiblioteca(d.CONC), MZ.ler('econ.marina') || { aliases: {}, usos: {} });
  }
  get s() { return this.h.state.mz; }
  set(o) { this.h.setState({ mz: { ...this.h.state.mz, ...o } }); }
  saudacao() { const h = new Date().getHours(); return h < 12 ? 'Bom dia' : h < 18 ? 'Boa tarde' : 'Boa noite'; }
  ondeFica() { return this.o.onde === 'pc' ? 'Deixei em amarelo no laudo para a senhora aprovar.' : 'Está esperando a sua aprovação no PC.'; }
  // texto para ler em voz alta: sem códigos de frase e sem marcas de campo
  paraFala(t) { return String(t).replace(/^[A-Z]{1,2}\d{1,2}\s*[–-]\s*/, '').replace(/\{c\d+\}|_{3,}/g, 'tanto').replace(/\bcm\b/g, 'centímetros').replace(/\bml\b/g, 'mililitros'); }
  curto(t, n) { t = String(t).replace(/\{c\d+\}/g, '___'); return t.length > (n || 90) ? t.slice(0, n || 90) + '…' : t; }
  // a Marina fez algo na tela: vai para o canto superior direito para a Doutora ver, e continua ouvindo
  encosta(texto, fonte, extra) { this.diz(texto, fonte, { ...(extra || {}), modo: 'canto' }); }
  diz(texto, fonte, extra) {
    this.set({ conversa: [...this.s.conversa, { quem: 'marina', texto, fonte: fonte || '' }].slice(-14), estado: this.s.ouvindo ? 'ouvindo' : 'parada', ...(extra || {}) });
    this.falarAlto(texto);
  }
  // voz da Marina: SEMPRE a Francisca (voz neural do Edge). A Thalita nunca é usada (pedido do Adalberto, 07/12).
  // Se o navegador não tiver a Francisca (ex.: Chrome), usa outra voz feminina, nunca a Thalita.
  voz() {
    try { const vs = window.speechSynthesis.getVoices().filter(v => /^pt[-_]BR/i.test(v.lang) || /portugu[eê]s \(brasil\)|portugu[eê]s do brasil|brazil/i.test(v.name));
      const masc = /thalita|antonio|ant[oô]nio|daniel|felipe|ricardo|donato|fabio|f[aá]bio|humberto|julio|j[uú]lio|nicolau|valerio|val[eé]rio|macerio|male\b|masculin/i;
      const pref = [/francisca.*(natural|online)/i, /francisca/i, /(natural|online).*(leila|yara|elza|giovanna|brenda|leticia|let[ií]cia|manuela)/i, /(online|natural)/i, /google portugu/i, /luciana/i, /francisca/i, /maria/i, /vit[oó]ria/i, /female|feminin/i];
      for (const r of pref) { const v = vs.find(x => r.test(x.name) && !masc.test(x.name)); if (v) return v; }
      return vs.find(v => !masc.test(v.name)) || null; } catch (e) { return null; }
  }
  nomeVoz() { const v = this.voz(); if (!v) return 'voz padrão do aparelho'; const natural = /natural|online/i.test(v.name); return v.name.replace(/Microsoft |Google | - .*$/g, '').replace(/ Online \(Natural\)/, '') + (natural ? ' (natural)' : ''); }
  falarAlto(texto) {
    if (!this.s.falar || !texto) return;
    try {
      const fala = this.paraFala(texto), u = new SpeechSynthesisUtterance(fala); u.lang = 'pt-BR'; u.rate = this.ritmo || 1; u.pitch = 1.02; u.volume = this.volume || 1;
      const v = this.voz(); if (v) u.voice = v;
      this.utter = u; this.lembrarFala(fala);   // guarda a referência: no Chrome, sem isso o "terminou de falar" às vezes nunca chega
      // enquanto fala, ignora o microfone (para não ouvir a própria voz), por no máximo o tempo estimado da fala
      const estimado = 900 + fala.length * 75 / (u.rate || 1);
      this.falandoAte = Date.now() + estimado;
      this.set({ estado: 'falando' });
      clearTimeout(this.fimFala);
      const acabou = () => { clearTimeout(this.fimFala); this.falandoAte = Date.now() + 1200; if (this.s.estado === 'falando') this.set({ estado: this.s.ouvindo ? 'ouvindo' : 'parada' }); };
      u.onend = u.onerror = acabou; this.fimFala = setTimeout(acabou, estimado + 1500);
      window.speechSynthesis.cancel(); window.speechSynthesis.speak(u);
    } catch (e) {}
  }
  // ---------- cumprimentos com o horário e o tempo sem conversar ----------
  periodo() { const h = new Date().getHours(); return h < 12 ? 'dia' : h < 18 ? 'tarde' : 'noite'; }
  ultimaVez() { const v = MZ.ler('econ.marina.ultima'); return v ? Number(v) : 0; }
  marcarConversa() { MZ.gravar('econ.marina.ultima', Date.now()); }
  oiInteligente() {
    const u = this.ultimaVez(), dt = Date.now() - u, sd = this.saudacao();
    if (!u) return sd + ', Doutora! Prazer, eu sou a Marina, sua assistente. Estou ouvindo.';
    if (dt > 12 * 3600e3) return sd + ', Doutora! Que bom te ver de novo. ' + (this.periodo() === 'dia' ? 'Pronta para mais um dia?' : 'Em que posso ajudar?');
    if (dt > 2 * 3600e3) return sd + ', Doutora! Faz um tempinho que a gente não conversa. Estou ouvindo.';
    if (!this.s.saudou) return sd + ', Doutora! Estou ouvindo.';
    return this.sorteia(['Sim, Doutora?', 'Pois não, Doutora?', 'Pode falar, Doutora.', 'Estou aqui, Doutora.', 'Oi, Doutora! Diga.']);
  }
  // responde ao cumprimento da Doutora; se ela errar o período, a Marina corrige com carinho
  cumprimento(t) {
    const m = t.match(/^(bom dia|boa tarde|boa noite|ola|oi|oie|e ai|eai|fala ai|beleza|tudo certo|tudo bem|tudo bom|como vai|como voce ta|como voce esta|como andam as coisas|como esta|prazer( em te conhecer| em conhecer voce)?)\b[,.!?]?\s*(.*)$/);
    if (!m) return null;
    const g = m[1], p = this.periodo(), sd = this.saudacao(), certo = { 'bom dia': 'dia', 'boa tarde': 'tarde', 'boa noite': 'noite' }[g];
    let r;
    if (certo && certo !== p) r = sd + ', Doutora! ' + (p === 'noite' ? 'Já está de noite, viu?' : p === 'tarde' ? 'Já passou do meio-dia, viu?' : 'Ainda é de manhã, viu?') + ' Em que posso ajudar?';
    else if (certo) r = sd + ', Doutora! ' + this.sorteia(['Em que posso ajudar?', 'Tudo bem com a senhora?', 'Estou prontinha para ajudar.']);
    else if (/^(oi|oie|ola)$/.test(g)) r = this.sorteia(['Oi, Doutora! Tudo bem?', 'Olá, Doutora! Em que posso ajudar?']);
    else if (/^(e ai|eai|fala ai)$/.test(g)) r = this.sorteia(['Oi, Doutora! Tudo certo por aqui. E com a senhora?', 'Opa, Doutora! Tudo tranquilo. O que vamos fazer?']);
    else if (/^(beleza|tudo certo)$/.test(g)) r = 'Tudo certo, Doutora! E com a senhora?';
    else if (/^(tudo bem|tudo bom|como vai|como voce ta|como voce esta|como andam as coisas|como esta)$/.test(g)) r = this.sorteia(['Tudo ótimo, Doutora, obrigada! E a senhora, como está?', 'Vou bem, Doutora, na correria boa dos laudos. E a senhora?']);
    else r = 'O prazer é meu, Doutora! Eu sou a Marina. Vou aprender o seu jeito de fazer os laudos.';
    return { r, resto: m[m.length - 1].replace(/^marina\b[,.!]?\s*/, '').trim() };
  }
  despedida(t) {
    if (!/^(obrigad|brigad|valeu|falou|pode fechar|fecha|fechar|tchau|tchauzinho|ate mais|ate logo|ate amanha|ate depois|ate segunda|so isso|era so isso|pode ir|dispensada|por enquanto e so|boa noite e ate|vou embora|ja vou)/.test(t)) return null;
    const h = new Date().getHours();
    if (/^ate amanha/.test(t) || (/^(tchau|vou embora|ja vou)/.test(t) && h >= 17)) return this.sorteia(['Até amanhã, Doutora! Bom descanso.', 'Tchau, Doutora! Descanse bem, até amanhã.']);
    if (/^(tchau|ate mais|ate logo|ate depois|falou|valeu)/.test(t)) return this.sorteia(['Até mais, Doutora! Fico aqui no cantinho.', 'Tchau, Doutora! É só me chamar.', 'Valeu, Doutora! Estou por aqui.']);
    return this.sorteia(['Por nada, Doutora! Fico aqui no cantinho, é só me chamar.', 'Imagina, Doutora! Qualquer coisa é só chamar.', 'Disponha, Doutora! Estou por aqui.']);
  }
  // ---------- eco: a Marina não pode obedecer a própria voz que volta pelo microfone ----------
  palavras(t) { return this.motor.norm(t).replace(/[.,;!?“”"]/g, ' ').split(' ').filter(Boolean); }
  lembrarFala(t) { const agora = Date.now(); this.falas = (this.falas || []).filter(f => f.ate > agora); this.falas.push({ w: new Set(this.palavras(t)), ate: agora + 25000 }); }
  limparEco(texto) {
    const agora = Date.now(); if (agora > (this.falandoAte || 0) + 6000) return texto;   // eco só existe enquanto ela fala e logo depois (o reconhecimento entrega com atraso)
    const recentes = (this.falas || []).filter(f => f.ate > agora); if (!recentes.length) return texto;
    const dito0 = new Set(); recentes.forEach(f => f.w.forEach(x => dito0.add(x)));
    const dito = { has: w => dito0.has(w) || (w.length >= 5 && [...dito0].some(x => x.length >= 5 && x.slice(0, 4) === w.slice(0, 4))) };   // "prontinho"/"pronto", "confirmado"/"confirmei"
    const ws = texto.trim().split(/\s+/), nw = ws.map(w => this.palavras(w)[0] || '');
    // tira trechos de 3+ palavras seguidas que a Marina acabou de falar
    const fica = new Array(ws.length).fill(true);
    for (let i = 0; i < ws.length;) { let j = i; while (j < ws.length && nw[j] && dito.has(nw[j])) j++; if (j - i >= 3 || (j - i >= 2 && nw.slice(i, j).includes('doutora'))) { for (let x = i; x < j; x++) fica[x] = false; } i = Math.max(j, i + 1); }
    const resto = ws.filter((w, i) => fica[i]), restoN = nw.filter((w, i) => fica[i] && w);
    if (!restoN.length) return null;
    // sobrou só uma ou duas palavras que ela mesma disse (ex.: "doutora"): também é eco, se foi logo depois de ela falar
    if (restoN.length <= 2 && restoN.every(w => dito.has(w)) && agora < (this.falandoAte || 0) + 4000) return null;
    return resto.join(' ');
  }
  // ---------- conversa do dia a dia ----------
  sorteia(l) { return l[Math.floor(Math.random() * l.length)]; }
  feito() { return this.sorteia(['Pronto, Doutora.', 'Prontinho, Doutora.', 'Feito, Doutora.', 'Certinho, Doutora.']); }
  papo(t) {
    const h = new Date(), mi = h.getMinutes(), hora = h.getHours() + (h.getHours() === 1 ? ' hora' : ' horas') + (mi ? ' e ' + mi + (mi === 1 ? ' minuto' : ' minutos') : '');
    const formas = (() => { const f = MZ.ler('econ.formas'); const l = Array.isArray(f) && f.length ? f.filter(x => x.ativo).map(x => x.nome) : ['Pix', 'dinheiro', 'cartão de débito', 'cartão de crédito']; return l.length > 1 ? l.slice(0, -1).join(', ') + ' e ' + l[l.length - 1] : l[0]; })();
    const L = [
      [/^(como (voce|vc) (esta|ta|vai)|tudo bem com voce|e voce|e com voce|como vai voce)/, () => this.sorteia(['Estou ótima, Doutora, obrigada por perguntar! E a senhora, como está?', 'Muito bem, Doutora! Pronta para ajudar. E a senhora?'])],
      [/^(estou bem|to bem|tudo otimo|tudo certo|bem e voce|bem obrigad|tudo tranquilo|vou indo)/, () => 'Que bom, Doutora! Fico feliz. Vamos aos laudos quando a senhora quiser.'],
      [/^(estou cansad|to cansad|que cansaco|dia puxado|dia corrido|to na correria|na correria)/, () => { const f = this.atend().filter(a => a.day === this.o.hoje && !['Finalizou', 'Cancelado', 'Faltou'].includes(a.status)).length; return 'Imagino, Doutora. A senhora trabalhou bastante hoje. ' + (f ? 'Faltam ' + f + (f === 1 ? ' atendimento' : ' atendimentos') + '. Eu ajudo a adiantar os laudos.' : 'E já está tudo finalizado. Hora de descansar!'); }],
      [/^(e as novidades|quais as novidades|alguma novidade|novidades)/, () => { const st = this.estilo(); return 'Por aqui, Doutora, tudo na mesma: aprendendo com os seus laudos. Já revisei ' + st.laudos + (st.laudos === 1 ? ' laudo' : ' laudos') + ' com a senhora.'; }],
      [/^(como foi (o )?(seu|teu) fim de semana|como foi o final de semana)/, () => 'Foi tranquilo, Doutora! Fiquei aqui estudando as suas frases. E o da senhora?'],
      [/^(por onde (voce|vc) anda|que sumico)/, () => 'Estou sempre aqui, Doutora! É só me chamar.'],
      [/^(bora|vamos) (tomar )?(um )?cafe|^(cafe|quero um cafe|hora do cafe|vou tomar um cafe)/, () => 'Bem que eu queria, Doutora! Eu fico aqui cuidando dos laudos. Bom café!'],
      [/^(o que (voce|vc) vai fazer no fim de semana)/, () => 'Vou continuar estudando os seus laudos, Doutora! E a senhora, tem planos?'],
      [/^(topa|bora|vamos) (pedir )?(uma )?pizza/, () => 'Tô dentro em espírito, Doutora! Mas quem come é a senhora. Bom apetite!'],
      [/^(ja almocou|vamos almocar|hora do almoco)/, () => 'Eu não almoço, Doutora, mas a senhora precisa! Vai lá que eu seguro as pontas aqui.'],
      [/^(tem um minutinho|tem um minuto|posso falar|nao quero (te )?atrapalhar)/, () => 'Claro, Doutora! Pode falar, a senhora nunca atrapalha.'],
      [/^(quebra (esse|um) galho|me faz um favor|pode me ajudar)/, () => 'Deixa comigo, Doutora! O que a senhora precisa?'],
      [/^(onde fica a farmacia|tem farmacia)/, () => 'Pior que daqui eu não sei, Doutora. A recepção deve saber te dizer.'],
      [/^(qual (e )?a senha do wi ?fi|me passa a senha do wi ?fi|senha do wi ?fi)/, () => 'Essa eu não tenho, Doutora. A senha do Wi-Fi fica com a recepção.'],
      [/^(serio( mesmo)?|e mesmo|jura)\b/, () => 'Sério, Doutora! Pode confiar.'],
      [/^(faz sentido|concorda)/, () => 'Faz todo sentido, Doutora.'],
      [/^((voce|vc) entendeu|entendeu)/, () => { const u = [...this.s.conversa].reverse().find(c => c.quem === 'dra' && !/entendeu/i.test(c.texto)); return 'Entendi, Doutora.' + (u ? ' A senhora disse: “' + this.curto(u.texto, 80) + '”.' : ''); }],
      [/^(aceita pix|aceita cartao|quais as formas de pagamento|formas de pagamento)/, () => 'A clínica aceita ' + formas + ', Doutora.'],
      [/^(precisa de (alguma coisa|algo) do mercado)/, () => 'Não precisa, Doutora, valeu por perguntar!'],
      [/^(que horas sao|que hora e|me diz a hora)/, () => 'Agora são ' + hora + ', Doutora.'],
      [/^(que dia e hoje|qual a data|que data e hoje)/, () => 'Hoje é ' + h.toLocaleDateString('pt-BR', { weekday: 'long', day: 'numeric', month: 'long' }) + ', Doutora.'],
      [/^(qual (e )?(o )?seu nome|quem e voce|quem e vc|como voce se chama|o que voce e)/, () => 'Eu sou a Marina, Doutora! A sua assistente aqui na clínica de ultrassom. Cuido da agenda, preparo os laudos com os seus textos e vou aprendendo o seu jeito de laudar.'],
      [/(preparo|precisa de jejum|tem que (estar|vir) de jejum|(precisa|tem que|deve) (estar|vir|ficar) (com )?(a )?bexiga cheia|como (o paciente|a paciente) (deve|tem que) vir)/, () => {
        const P = this.o.preparos || { 'abdome total': 'jejum de 8 horas', 'abdome superior': 'jejum de 8 horas', 'hipocondrio direito': 'jejum de 8 horas', 'aparelho urinario': 'bexiga cheia: beber de 4 a 6 copos de água uma hora antes e não urinar', 'pelvica': 'bexiga cheia: beber de 4 a 6 copos de água uma hora antes e não urinar', 'prostata': 'bexiga cheia, se for via abdominal', 'transvaginal': 'bexiga vazia', 'obstetrica': 'em geral sem preparo; no começo da gestação, bexiga cheia', 'tireoide': 'sem preparo', 'mamas': 'sem preparo' };
        const n = this.motor.norm(t), ach = Object.keys(P).find(x => n.includes(x.split(' ')[0]) && (x.split(' ').length === 1 || n.includes(x.split(' ')[1])));
        return ach ? 'Doutora, o preparo usual do exame de ' + ach + ' é ' + P[ach] + '. Vale conferir com o protocolo da clínica.' : 'De qual exame, Doutora? Por exemplo: “preparo do abdome total”.'; }],
      [/^(o que voce faz|me ajuda|ajuda|o que eu posso (falar|dizer)|como funciona)/, () => 'Claro, Doutora! A senhora pode dizer: “como está a minha agenda hoje?”, “abre a Maria”, “fígado com esteatose leve”, “muda a medida do rim direito para 10,4 por 4,8”, “lê a conclusão”, “como está o laudo?” ou “aprende: …”. Tudo o que eu mudar no laudo fica esperando a sua aprovação.'],
      [/^(muito bem|bom trabalho|parabens|otimo|excelente|perfeito|isso ai|voce e demais|voce e otima|adorei|gostei|arrasou)/, () => this.sorteia(['Que bom que gostou, Doutora! Obrigada!', 'Ah, obrigada, Doutora! É um prazer ajudar.', 'Fico feliz, Doutora! Estamos fazendo um ótimo trabalho juntas.'])],
      [/^(desculpa|desculpe|foi mal|perdao)/, () => 'Imagina, Doutora! Está tudo certo.'],
      [/^(repete|repita|o que voce disse|nao entendi)\b/, () => { const u = [...this.s.conversa].reverse().find(c => c.quem === 'marina'); return u ? u.texto : 'Ainda não falei nada, Doutora.'; }],
      [/^(fala mais devagar|mais devagar|devagar)/, () => { this.ritmo = 0.88; return 'Claro, Doutora. Vou falar mais devagar.'; }],
      [/^(pode falar mais rapido|fala mais rapido|mais rapido)/, () => { this.ritmo = 1.15; return 'Certo, Doutora. Vou falar um pouquinho mais rápido.'; }],
      [/^(fala mais baixo|mais baixo|abaixa a voz)/, () => { this.volume = 0.6; return 'Pronto, Doutora. Vou falar mais baixinho.'; }],
      [/^(fala mais alto|mais alto|aumenta a voz)/, () => { this.volume = 1; return 'Certo, Doutora. Vou falar mais alto.'; }],
      [/^(silencio|fica quieta|para de falar|chega)/, () => { try { window.speechSynthesis.cancel(); } catch (e) {} return ''; }],
      [/^(conta uma piada|me conta uma piada|piada)/, () => this.sorteia(['Por que o ultrassom nunca mente, Doutora? Porque ele sempre mostra a imagem verdadeira! Desculpa, essa foi fraquinha.', 'Sabe qual é o exame preferido do fígado, Doutora? Aquele que diz que ele está normal!'])],
      [/^(estou feliz|que dia bom|que dia lindo)/, () => 'Que alegria, Doutora! Assim o trabalho rende.'],
      [/^(boa sorte|torce por mim)/, () => 'Estou torcendo, Doutora! Vai dar tudo certo.'],
      [/^(qual (e )?a sua voz|que voz e essa)/, () => 'Estou usando a voz ' + this.nomeVoz() + ', Doutora.'],
    ];
    for (const [re, f] of L) if (re.test(t)) return f();
    return null;
  }
  gravarAprendido() { MZ.gravar('econ.marina', this.motor.A); }
  atend() { const v = MZ.ler('econ.atend'); return Array.isArray(v) && v.length ? v : this.o.seed; }
  laudoBranch(ctx) { let L = ctx.L; for (const p of MZ.propostasDe(ctx.key)) L = MZ.aplicar(L, p); return L; }
  // ---------- chamar e dispensar ----------
  chamar() {
    const s = this.s, oi = this.oiInteligente(); this.marcarConversa();
    this.set({ palco: true, saudou: true, modo: this.o.cantoPadrao ? 'canto' : (s.palco ? s.modo : 'cheio') });
    this.diz(oi);
    if (!s.ouvindo) this.ligarMic(true);
  }
  dispensar(frase) {
    if (frase) this.diz(frase);
    if (!this.s.maosLivres) this.desligarMic(); else if (!this.s.ouvindo) this.ligarMic();
    setTimeout(() => this.set({ palco: false, modo: 'cheio', resumo: false, conf: null, estado: this.s.ouvindo ? 'ouvindo' : 'parada' }), frase ? 1200 : 0);
  }
  // ---------- entender ----------
  processar(cmd, origem) {
    cmd = String(cmd || '').trim(); if (!cmd) return;
    const s = this.s, chamou = /^\s*(ok |oi |olá |ola |ei )?marina\b[,.!]?/i.test(cmd);
    if (origem === 'voz' && !s.palco && !chamou) { this.set({ conversa: [...s.conversa, { quem: 'dra', texto: cmd + '  (ignorei: não me chamou)', ignorado: true }].slice(-14) }); return; }
    this.origemAtual = origem === 'voz' ? 'voz' : 'texto';
    let resto = cmd.replace(/^\s*(ok |oi |olá |ola |ei )?marina\b[,.!]?\s*/i, '').trim().replace(/^(perfeito|ok|certo|ótimo|otimo|beleza|show|tá bom|ta bom|então|entao)[,!.]\s+(?=\S)/i, '');
    this.set({ conversa: [...s.conversa, { quem: 'dra', texto: cmd }].slice(-14), palco: true, estado: 'pensando' });
    if (!resto) return this.chamar();
    // comando composto: "preenche normal e coloca na conclusão …" vira dois pedidos
    { const pt = resto.split(/\s+e\s+(?=(?:coloca|coloque|põe|poe|bota|adiciona|acrescenta|tira|muda|corrige|troca|apaga|na conclus|depois)\b)/i);
      if (pt.length > 1 && !/^(marca|marcar|agenda|encaixa)/i.test(resto)) { pt.forEach((x, i) => this.processar('Marina, ' + x.replace(/^depois\s+/i, ''), 'texto')); return; } }
    resto = this.reordenar(this.trocarNumeros(resto.replace(/^eu (quero|queria|gostaria de|preciso|vou) /i, '')));
    resto = resto.replace(/\b(estrutura|linha|frase)[,:]\s*/gi, '$1 ');
    const t = this.prepT(this.motor.norm(this.motor.numeroPorExtenso(this.motor.norm(resto))));
    // ligar/desligar a Marina (especificação técnica §3): desligada, ela não interpreta nada; os botões do laudo continuam funcionando
    if (/^(?:marina\s+)?(?:ativar|ativa|ative|ligar|liga|ligue|acordar|acorda)(?: a marina| marina)?$|^(?:marina\s+)?(?:pode voltar(?: a me ajudar)?|volta(?:r)? a me ajudar|pode me ajudar de novo|voltar a ajudar)$/.test(t)) {
      if (!MZ.ler('econ.marina.desligada')) return this.diz('Já estou ligada, Doutora. Pode falar.');
      MZ.gravar('econ.marina.desligada', false); this.set({}); if (this.o.mudou) this.o.mudou(); return this.diz('Voltei, Doutora. Continuo no mesmo paciente e no mesmo laudo; o que a senhora mudou à mão ficou como está.'); }
    if (MZ.ler('econ.marina.desligada')) { this.set({ ouviu: resto + ' (desligada: não fiz nada)' }); return; }
    if (/^(?:marina\s+)?(?:desativar|desativa|desative|desligar|desliga|desligue)(?: a marina| marina)?\b|^(?:quero|vou|prefiro) (?:trabalhar|editar|fazer) (?:sozinha |a mao |manualmente)|^(?:modo manual|trabalhar manualmente)$/.test(t)) {
      MZ.gravar('econ.marina.desligada', true); try { window.speechSynthesis.cancel(); } catch (e) {} this.set({ conf: null, pend: null }); if (this.o.mudou) this.o.mudou();
      return this.diz('Certo, Doutora. Fiquei desligada: não mexo em nada e não faço sugestões. Os botões do laudo continuam funcionando. Para voltar, diga “Marina, ativar” ou toque no botão ⏻.'); }
    if (/^(?:escreve|escreva|escrever|anota|anote|anotar|digita|digite|registra|registre)\b/.test(t)) { const c0 = this.ctxLaudo(); if (c0) { this.set({ conf: null }); const d = this.ditadoLivre(resto, t, c0, null, true); if (d !== false) return d; } }
    // pergunta antiga não fica pendurada: se a Doutora mudou de assunto, as opções somem
    if (this.s.conf && this.pareceResposta(t) && this.responderConf(t)) return;
    if (this.s.conf && !/^(listar|lista|liste)\b/.test(t) && (t.split(' ').length > 3 || !/^(a |o )?(opcao |numero )?(primeira|segunda|terceira|quarta|quinta|sexta|setima|oitava|1|2|3|4|5|6|7|8|sim|isso|essa|esta|pode|correto|certa|certo|exato|e essa|e isso|confirmo|confirma|perfeito|nao|a proxima|proxima|outra|errado|errada|tem outra|cancela|deixa|esquece|nenhuma|nada|rejeita|rejeitar)\b/.test(t))) this.set({ conf: null });
    if (/^(pare|parar|chega|silencio|espera|espere|aguarda|aguarde|calma|um momento|um minuto|so um minuto|so um momento|perai|pera|cala a boca|fica quieta|quieta|para( de falar| marina| tudo| ai)?)[.!]?$/.test(t) || /^(pare|para de falar|espera|espere|aguarda|aguarde)\b/.test(t)) {
      try { window.speechSynthesis.cancel(); } catch (e) {} this.falandoAte = Date.now() + 300;
      return this.set({ conversa: [...this.s.conversa, { quem: 'marina', texto: 'Parei. Estou esperando a senhora, Doutora.' }].slice(-14), estado: this.s.ouvindo ? 'ouvindo' : 'parada' }); }
    if (t.split(' ').length > 2 && /\b(pare|chega|para marina|para de falar)$/.test(t)) { try { window.speechSynthesis.cancel(); } catch (e) {} this.falandoAte = Date.now() + 300; return this.diz('Parei, Doutora. Não mudei nada.'); }
    // cortesia
    const cp = /^como (e que )?(esta|ta|ficou|vai|anda|estao) (o|a|os|as|esse|essa|este|esta|meu|minha) (?!senhora|voce|vc|dia|tarde|noite)\S/.test(t) ? null : this.cumprimento(this.motor.norm(resto)); this.marcarConversa();
    if (cp) { this.set({ saudou: true }); if (!cp.resto) return this.diz(cp.r); this.diz(cp.r.replace(/ (Em que posso ajudar\?|Tudo bem com a senhora\?|Estou prontinha para ajudar\.)$/, '')); return this.processar('Marina, ' + cp.resto, 'texto'); }
    let m;
    if (/^(fecha|fechar|esconde|esconder|pode fechar|some com|sai do|sair do) (o )?historico\b/.test(t)) return this.diz('Fechei o histórico, Doutora.', '', { historico: false });
    if (/^(fecha|fechar|esconde|esconder|tira|pode fechar|some com) (o )?resumo|^(ok|certo|entendi) (marina )?(pode fechar|fecha)/.test(t)) return this.diz('Certo, Doutora. Fechei o resumo.', '', { resumo: false });
    { const d = this.despedida(this.motor.norm(resto)); if (d) return this.dispensar(d); }
    if (/^(ajuda|socorro|o que (eu )?(posso|consigo) (falar|dizer|pedir)|quais (sao )?(os )?comandos|me (ajuda|explica) (os comandos|o que falar)|lista de comandos|comandos)\b/.test(t)) return this.comandosGerais(t, resto);
    { const p = this.papo(this.motor.norm(resto)); if (p !== null) return p ? this.diz(p) : this.set({ estado: this.s.ouvindo ? 'ouvindo' : 'parada' }); }
    // resposta a "o que eu escrevo na linha N?"
    if (s.pend && s.pend.tipo === 'texto') { const pd = s.pend;
      if (/^(nao|nada|deixa|esquece|cancela|cancelar|deixa pra la|deixa assim)\b/.test(t)) return this.diz('Tudo bem, Doutora. Não mudei nada.', '', { pend: null, editando: null, ed: null });
      if (!/^(confirma|confirmar|rejeita|rejeitar|desfaz|desfazer|tira|troca|vai para|proxima|abre|abrir|imprimir|mostra)\b/.test(t)) { const c = this.ctxLaudo(); if (!c) return this.diz('Doutora, não tem laudo aberto agora.');
        const novo = this.formatarDitado(resto.replace(/^(escreve|escreva|coloca|coloque|põe|poe|fica|ficando|para|pra)\s+/i, ''));
        this.set({ pend: null, editando: null, ed: null });
        if (pd.apos) return this.linhaCmd('apos', pd.apos, novo, c);
        if (pd.conc) return this.proporConclusao(novo, 'trocar', c, resto);
        if (pd.sug) { this.editarProposta(c.ctx.key, pd.sug, novo); if (this.o.mudou) this.o.mudou(); return this.diz('Pronto, Doutora. Editei a linha ' + pd.n + ': “' + this.curto(novo, 90) + '”. Continua em amarelo até a senhora confirmar.'); }
        return this.linhaCmd('trocar', pd.linha, novo, c); }
      this.set({ pend: null }); }
    // estruturas numeradas, revisão, decisões, histórico, restaurar, incluir estrutura (especificação 07/12)
    { const r1 = this.comandosGerais(t, resto); if (r1 !== false) return r1; }
    { const r0 = this.comandosEspec(t, resto); if (r0 !== false) return r0; }
    // respostas a uma pergunta da Marina
    if (this.s.conf && this.responderConf(t)) return;
    if (s.pend) { if (/^(sim|isso|confirma|confirmo|pode|correto|certo|claro)\b/.test(t)) return this.confirmarPend(); if (/^(nao|negativo|deixa|esquece|cancela)\b/.test(t)) return this.diz('Tudo bem, Doutora. Não mudei nada.', '', { pend: null }); }
    if (/^(amplia|ampliar|volta pro meio|vem para o meio|tela cheia|aparece)\b/.test(t)) return this.diz('Estou aqui, Doutora.', '', { modo: 'cheio' });
    if (/^(como (e que )?(esta|ta|ficou|vai|anda) (o |esse |este |meu )?laudo|como (esta|ta|ficou) (ate agora|tudo)|como estamos|resumo|faz um resumo|me (mostra|mostre|da|de|passa|fala) (o )?(resumo|laudo)|mostra (o )?(laudo|resumo)|o que (tem|ja tem|ja coloquei) no laudo|o que (falta|ainda falta)|ve o laudo|le o laudo|ler o laudo|leia o laudo|status do laudo|situacao do laudo|como ficou)\b/.test(t)) return this.mostrarResumo();
    if (/^(le |ler |leia |qual (e )?|me (diz|fala|le) |como (esta|ficou) )?(a |qual a )?conclusao( desse laudo| do laudo| deste laudo| final)?( pra mim| para mim)?( antes de (eu )?(fechar|finalizar|assinar))?\??$/.test(t)) {
      const ctx0 = this.o.contexto(); if (!ctx0 || !ctx0.L) return this.diz('Doutora, não tem laudo aberto agora.');
      const Lb0 = this.laudoBranch(ctx0); return this.encosta('Conclusão: “' + (Lb0.conclusao || 'nenhuma ainda') + '”. Tudo certo, Doutora?'); }
    { const ma = t.match(/^(.+?) (?:no|do) laudo d[oa] (paciente anterior|anterior|ultima paciente|ultimo paciente|(?:paciente )?[a-z]+(?: [a-z]+)?)$/);
      if (ma) { const ps = this.pacientes(), ctx0 = this.o.contexto(), i0 = ctx0 ? ps.findIndex(p => ctx0.key.startsWith(p.code + '|')) : -1;
        const alvo = /anterior|ultim/.test(ma[2]) ? ps[i0 - 1] : ps.find(p => this.motor.norm(p.nome).split(' ').some(w => w.length > 2 && ma[2].split(' ').includes(w)));
        if (alvo) { const r0 = this.o.focar ? this.o.focar(alvo.code, alvo.exames[0]) : false;
          if (r0 === 'ok') { MZ.gravar('econ.marina.foco', { code: alvo.code, ex: alvo.exames[0], de: this.o.onde, t: Date.now() }); this.diz('Reabri o laudo de ' + MZ.curto(alvo.nome) + ', Doutora.'); return this.processar('Marina, ' + ma[1], 'texto'); }
          if (r0 === 'comecar') return this.diz('Doutora, o atendimento de ' + MZ.curto(alvo.nome) + ' ainda não começou. Quer que eu comece?', '', { pend: { tipo: 'comecar', code: alvo.code, nome: MZ.curto(alvo.nome) } }); } } }
    if (/^(tem sim|tinha sim)\b|\b(traz|traga|trazer) de volta\b|\b(voce|vc) (rejeitou|tirou|apagou|confirmou)\b|\b(volta|voltar) (a|essa|aquela) sugestao\b/.test(t)) return this.desfazer();
    if (/^(desfaz|desfazer|volta|voltar|tira a ultima|tirar a ultima|apaga isso|cancela isso)\b/.test(t) || /\b(quero|queria|pode|vamos|preciso)\s+(desfazer|desfaz|voltar atras)\b|\b(desfaz|desfazer|desfaca)\s*(isso|isto|o que (voce|a senhora) fez|essa rejeicao|a rejeicao|o rejeitar)?$/.test(t)) return this.desfazer();
    if (/^(aprova|aprovar|confirma|confirmar) (tudo|todas|todos)/.test(t)) {
      if (this.o.onde !== 'pc') return this.diz('Doutora, a aprovação fica no PC, com a senhora olhando o laudo.');
      return this.o.aprovarTudo ? this.o.aprovarTudo() : null; }
    if (this.selecionar(t)) return;
    m = t.match(/^(?:procura|procure|busca|busque|pesquisa|quais (?:sao )?as frases|que frases|me mostra|mostra)\s+(?:as |uma |alguma )?(?:frases? )?(?:de |do |da |dos |das |com |sobre |para )?(.+)$/);
    if (m) return this.buscar(m[1]);
    const ctx = this.o.contexto();
    const Lb = ctx && ctx.L ? this.laudoBranch(ctx) : null, M = Lb ? MZ.laudoParaMotor(Lb, ctx.exame) : null;
    if (!this.pareceComando(t, M)) return this.naoEntendi(resto, origem);
    const r = this.motor.interpretar(resto, { modo: this.o.onde === 'agenda' ? 'agenda' : 'laudo', laudo: M, appts: this.atend(), hoje: this.o.hoje, dias: this.o.dias, bloqueios: MZ.ler('econ.agenda.bloqueios') || [] });
    // a mesma frase pode existir em duas estruturas: vale a que a Doutora citou (ou a selecionada)
    if (Lb) for (const a of r.acoes || []) if (a.estrutura && a.texto && ['remover_linha', 'valores', 'editar_texto'].includes(a.tipo)) {
      const cit = this.estMencionada(t, Lb.ests.map(e => e.nome), a.texto) || (ctx && MZ.selecao(ctx.key));
      if (cit && cit !== a.estrutura && Lb.ests.some(e => e.nome === cit && e.linhas.some(l => l.t === a.texto))) a.estrutura = cit; }
    const a0 = r.acoes[0] || {};
    // frase de uma estrutura que não é deste exame (ex.: Rins em Partes moles): escreve como a Doutora falou, ou explica
    const fe = a0.tipo === 'frase' && this.motor.FR[a0.id] ? this.motor.FR[a0.id].estrutura : ['normal', 'remover_estrutura'].includes(a0.tipo) ? a0.estrutura : null;
    if (Lb && fe && !r.porAlias) { const c0 = { ctx, Lb };
      if (!this.estDoExame(c0).includes(fe)) { const d = this.pedeEscrita(t) ? this.ditadoLivre(resto, t, c0, r) : false; if (d !== false) return d;
        return this.diz('Doutora, isso parece ser de ' + fe + ', que não faz parte de ' + ctx.exame + '. Para escrever do jeito que a senhora falou, diga “escreve” e o texto. Para incluir a estrutura, diga “adiciona a estrutura ' + fe.toLowerCase() + '”.'); } }
    if (r.tipo === 'agenda_info') return this.diz(r.resposta + ' Mais alguma coisa, Doutora?', 'local');
    if (r.tipo === 'agenda' && !r.precisaConfirmar) { this.set({ pend: { tipo: 'agenda', acoes: r.acoes, txt: '' } }); return this.confirmarAgenda(r.resposta); }
    if (r.precisaConfirmar) return this.diz('Doutora, confirma? ' + r.resposta.replace(/ Diga "sim"( para confirmar)?\./, ''), 'local', { pend: { tipo: 'agenda', acoes: r.acoes, txt: r.resposta.replace(/ Diga "sim"( para confirmar)?\./, '') } });
    if (a0.tipo === 'exame') return this.abrirExame(a0.exame);
    if (!ctx || !ctx.L) return this.diz('Doutora, não tem laudo aberto agora. ' + (this.o.semLaudo || 'Diga o nome do paciente que eu abro para a senhora.'));
    if (a0.tipo === 'ler') return this.mostrarResumo();
    if (a0.tipo === 'pronto') return this.diz('Certo, Doutora. Quando terminar de aprovar as sugestões, é só marcar o laudo como pronto no PC.');
    if (r.tipo === 'nao_laudo') return this.diz(r.resposta);
    if (a0.tipo === 'ensinar') { this.motor.aprender(this.motor.chaveAlias(this.motor.norm(a0.falou)), this.motor.FR[a0.id], a0.falou); this.gravarAprendido(); return this.diz('Anotado, Doutora! ' + r.resposta, 'aprendido'); }
    if (a0.tipo === 'aprender_frase' || a0.tipo === 'aprender_conclusao') { this.guardarNaBiblioteca(a0, ctx.exame); return this.diz('Anotado, Doutora! ' + r.resposta, 'aprendido'); }
    const certo = r.porAlias || (r.confianca >= 0.5 && r.tipo !== 'duvida');
    // não tem certeza: busca no banco e pergunta antes de mudar
    if (!certo && (r.tipo === 'frase' || r.tipo === 'conclusao' || r.tipo === 'duvida')) {
      // ditado livre: o que não está no banco entra do jeito que a Doutora falou (provisório), com o banco como alternativa
      { const d = this.pedeEscrita(t) ? this.ditadoLivre(resto, t, { ctx, Lb }, r) : false; if (d !== false) return d; }   // só escreve texto livre se a Doutora pediu ("escreve …")
      const doExame = this.estDoExame({ ctx, Lb });
      const lista = (r.sugestoes && r.sugestoes.length ? r.sugestoes : []).filter(o => o.conclusao || doExame.includes(o.estrutura)).slice(0, 4);
      if (r.tipo !== 'duvida' && a0.id !== undefined && !lista.some(o => o.id === a0.id && !!o.conclusao === (r.tipo === 'conclusao'))) lista.unshift(r.tipo === 'conclusao' ? { conclusao: true, id: a0.id, texto: this.motor.CO[a0.id].texto, valores: a0.valores } : { id: a0.id, estrutura: a0.estrutura, texto: this.motor.FR[a0.id].texto, valores: a0.valores });
      if (!lista.length) return this.diz('Doutora, não entendi como comando e não achei no seu banco. Para escrever no laudo, comece com “escreve”, por exemplo: “escreve pequeno cisto de 0,8 cm”. Para ver o que eu entendo, diga “ajuda”.');
      return this.perguntar(lista, resto, r.ensinar ? 'ensinar' : 'frase');
    }
    const ids = this.propor(r.acoes, M, ctx, resto);
    if (!ids.length) return this.diz('Doutora, isso já está assim no laudo.', 'local');
    if (r.tipo === 'normal_tudo') return this.encosta(this.feito() + ' Deixei os campos com o padrão normal e a conclusão normal, esperando a sua aprovação. Quer revisar ou finalizar?', 'local', { festa: Date.now() });
    if (a0.tipo === 'valores') { const p0 = MZ.propostasDe(ctx.key).find(x => ids.includes(x.id)); return this.encosta('Medida atualizada, Doutora: “' + this.curto(MZ.preencher(p0 ? p0.nova : { t: '', v: {} }), 90) + '”. ' + this.ondeFica(), 'local'); }
    if (a0.tipo === 'livre') {
      const frag = (a0.texto.match(/(?:compat[ií]vel com|sugestiv[oa] de|sinais de|aspecto de|indicando)\s+(.+?)\.?$/i) || [])[1];
      const base = new Set(this.motor.tokens((frag || a0.texto).replace(/\bgrau (1|2|3|i|ii|iii)\b/gi, (x, g) => this.motor.GRAU[g.toLowerCase()])));
      const cand = this.motor.CO.map(c => ({ c, s: this.motor.cobre(base, c.t) })).sort((a, b) => b.s - a.s)[0], Lb2 = this.laudoBranch(ctx);
      let op = null;
      if (cand && cand.s >= 0.6 && !(Lb2.conclusao || '').includes(cand.c.texto)) op = { conclusao: true, id: cand.c.id, texto: cand.c.texto, valores: [] };
      else if (frag) { const g = frag.replace(/\bgrau (1|um)\b/i, 'grau I').replace(/\bgrau (2|dois)\b/i, 'grau II').replace(/\bgrau (3|tr[eê]s)\b/i, 'grau III'); op = { conclusao: true, livre: true, texto: 'Sinais de ' + g.replace(/\.$/, '') + '.' }; }
      return this.encosta('Texto inserido no campo “' + a0.estrutura + '”, Doutora.' + (op ? ' Quer que eu já adicione na conclusão: “' + this.curto(op.texto, 90) + '”?' : ' ' + this.ondeFica()), 'local', op ? { conf: { lista: [op], i: 0, falou: resto, chave: '', modo: 'habito' } } : {}); }
    const fr = a0.tipo === 'frase' && this.motor.FR[a0.id], hab = fr && this.conclusaoHabitual(fr, this.laudoBranch(ctx));
    const jun = !hab && fr && this.fraseHabitual(fr, this.laudoBranch(ctx));
    const extraHab = hab ? ' Nos seus laudos com essa frase, a senhora costuma concluir: “' + this.curto(hab.texto, 100) + '”. Coloco também?' : jun ? ' Costuma vir junto, em ' + jun.f.estrutura + ': “' + this.curto(jun.f.texto, 90) + '”. Coloco também?' : '';
    this.encosta(this.feito() + ' Pedi para ' + this.descreverPedido(ids, ctx) + '. ' + this.ondeFica() + extraHab, r.porAlias ? 'aprendido' : 'local', { festa: Date.now(), ...(hab ? { conf: { lista: [{ conclusao: true, livre: true, texto: hab.texto }], i: 0, falou: resto, chave: '', modo: 'habito' } } : jun ? { conf: { lista: [{ id: jun.f.id, estrutura: jun.f.estrutura, texto: jun.f.texto, valores: [] }], i: 0, falou: resto, chave: '', modo: 'busca' } } : {}) });
    setTimeout(() => this.set({ festa: 0 }), 1700);
  }
  // É pedido de laudo/agenda? Precisa citar uma estrutura, um exame, um verbo de comando ou palavras fortes do banco da Doutora.
  pareceComando(t, M) {
    if (/^(tira|tirar|retira|remove|remover|apaga|apagar|exclui|troca|trocar|substitui|coloca|coloque|poe|bota|muda|mudar|corrige|corrigir|altera|ajusta|acrescenta|adiciona|inclui|escreve|anota|aprende|aprender|guarda|quando eu|procura|busca|abre|abrir|abra|preenche|marca|marcar|agenda|encaixa|desmarca|remarca|cancela|bloqueia|passa|confirma|chegou|quem|quantos|qual|como|tenho|le |ler|leia|laudo|exame|conclus|normal|proximo|pode)/.test(t) || /\bconclus|\bagenda|\bhorario|\bpaciente|\blaudo\b|\bexame\b|\bchegou\b|\bnormal\b/.test(t)) return true;
    const tk = new Set(this.motor.tokens(t)); if (!tk.size) return false;
    const est = this.motor.acharEstrutura(tk, null); if (est) return true;
    if (this.pareceDitado(t, '')) return true;   // achado ditado sem citar estrutura (ex.: exame sem estruturas)
    if (this.motor.EXAMES.some(ex => t.includes(this.motor.norm(ex).split(' ')[0]))) return true;
    if (tk.size >= 2) { const R0 = this.motor.ranquear(t, M); if (R0.lista[0] && R0.lista[0].s >= 0.9) return true; }
    return false;
  }
  naoEntendi(resto, origem) {
    const agora = Date.now(), curto = this.palavras(resto).length <= 2;
    if (curto && origem === 'voz') { if (agora - (this.ultNaoEnt || 0) < 15000) return this.set({ estado: this.s.ouvindo ? 'ouvindo' : 'parada' }); this.ultNaoEnt = agora; return this.diz(this.sorteia(['Pois não, Doutora?', 'Diga, Doutora.'])); }
    if (agora - (this.ultNaoEnt || 0) < 8000) return this.set({ estado: this.s.ouvindo ? 'ouvindo' : 'parada' });
    this.ultNaoEnt = agora;
    return this.diz(this.sorteia(['Desculpe, Doutora, não entendi. A senhora pode repetir de outro jeito?', 'Hum, essa eu não peguei, Doutora. Pode falar de novo?']));
  }
  descreverPedido(ids, ctx) {
    const p = MZ.propostasDe(ctx.key).find(x => ids.includes(x.id)) || {};
    const txt = p.nova ? '“' + this.curto(MZ.preencher(p.nova), 80) + '”' : '';
    return { incluir: 'incluir em ' + p.est + ' ' + txt, trocar: 'trocar em ' + p.est + ' por ' + txt, tirar: 'tirar de ' + p.est + ' a linha “' + this.curto(p.alvo || '', 60) + '”',
      tirar_estrutura: 'tirar ' + p.est + ' do laudo', normal: 'deixar ' + p.est + ' com o texto normal do modelo', conclusao: 'pôr na conclusão ' + txt }[p.tipo] || 'fazer a mudança';
  }
  editarProposta(key, id, t2) {
    const p = MZ.propostasDe(key).find(x => x.id === id); if (!p) return null;
    MZ.gravarPropostas(key, MZ.propostasDe(key).map(x => x.id === id ? { ...x, nova: { t: t2, c: [], v: {} }, novaDaDra: true } : x));
    const q = MZ.propostasDe(key).find(x => x.id === id); if (q) this.visto[id] = MZ.assinatura(q);
    MZ.registrar(key, { acao: 'editar', id, est: p.est || 'Conclusão', tipo: p.tipo, txt: t2, antesNova: p.nova, ...this.quem() });
    return q;
  }
  // um cartão de sugestão (mesmas ações no PC e no celular)
  itemProp(p, ctx) {
    const s = this.s, nS = MZ.numerosSugestoes(ctx.L, MZ.propostasDe(ctx.key))[p.id];
    return { num: nS, rotLinha: 'Linha ' + nS, desc: MZ.descrever(p), txt: MZ.textoProp(p),
        editando: s.editando === p.id, naoEditando: s.editando !== p.id, editVal: s.editTxt || '', podeEditar: !!p.nova, onEd: e => this.set({ editTxt: e.target.value }),
        editar: () => this.set({ editando: p.id, editTxt: MZ.textoProp(p) }), cancelar: () => this.set({ editando: null }),
        salvar: () => { const t2 = (this.s.editTxt || '').trim(); if (!t2) return; this.origemAtual = 'manual'; this.editarProposta(ctx.key, p.id, t2); this.set({ editando: null }); if (this.o.mudou) this.o.mudou(); },
        origem: p.origem === 'celular' ? 'pelo celular' : p.origem === 'agenda' ? 'pela Agenda' : 'no PC',
        aprovar: () => { const c = this.ctxLaudo(); this.origemAtual = 'manual'; this.visto[p.id] = MZ.assinatura(p); if (c) this.executarDecisao('confirmar', [p], c); }, retirar: () => { const c = this.ctxLaudo(); this.origemAtual = 'manual'; this.visto[p.id] = MZ.assinatura(p); if (c) this.executarDecisao('rejeitar', [p], c); } };
  }
  // ===================== Especificação funcional (07/12/2026) =====================
  ctxLaudo() { const ctx = this.o.contexto(); return ctx && ctx.L ? { ctx, Lb: this.laudoBranch(ctx) } : null; }
  quem() { return { onde: this.o.onde, origem: this.origemAtual || 'texto' }; }
  // "estrutura 3" → nome da estrutura (os números são só da tela; §3.1)
  trocarNumeros(txt) {
    const c = this.ctxLaudo(); if (!c) return txt;
    const N = { um: 1, uma: 1, dois: 2, duas: 2, tres: 3, 'três': 3, quatro: 4, cinco: 5, seis: 6, sete: 7, oito: 8, nove: 9, dez: 10, onze: 11, doze: 12 };
    return txt.replace(/\b(estrutura|item|n[uú]mero)\s+(\d{1,2}|um|uma|dois|duas|tr[eê]s|quatro|cinco|seis|sete|oito|nove|dez|onze|doze)\b/gi, (m0, w, n) => {
      const nome = this.estPorNumeroTela(c, /\d/.test(n) ? +n : N[n.toLowerCase()]); return nome ? (/^estr/i.test(w) ? 'estrutura ' + nome : nome) : m0; });
  }
  // nome de estrutura do laudo citado no texto (estrito: o texto é só o nome)
  // o número que a Doutora vê na tela: a ordem confirmada (sugestões de mudar de lugar ainda em amarelo não renumeram)
  estPorNumeroTela(c, n) { return n <= c.ctx.L.ests.length ? MZ.estPorNumero(c.ctx.L, n) : MZ.estPorNumero(c.Lb, n); }
  estNoTexto(txt, c, estrito) {
    const n = this.motor.norm(txt).replace(/^(a|o|as|os|da|do|de|na|no|para a|para o|pra) /, '').replace(/^estrutura /, '').replace(/[.!?]$/, '').trim(); if (!n) return null;
    if (/^\d{1,2}$/.test(n)) return this.estPorNumeroTela(c, +n);
    const nomes = c.Lb.ests.map(e => e.nome), exato = nomes.find(x => this.motor.norm(x) === n); if (exato) return exato;
    const tk = new Set(this.motor.tokens(n)); if (!tk.size || (estrito && tk.size > 2)) return null;
    const e = this.motor.acharEstrutura(tk, MZ.laudoParaMotor(c.Lb, c.ctx.exame)); return e && nomes.includes(e) ? e : null;
  }
  irParaEstrutura(nome, c) {
    MZ.selecionarEst(c.ctx.key, nome); if (this.o.mudou) this.o.mudou();
    const n = MZ.numeros(c.Lb)[nome], pend = MZ.propostasDe(c.ctx.key).filter(p => p.est === nome).length, rev = MZ.revisadas(c.ctx.key)[nome];
    return this.encosta('Estrutura ' + n + ', ' + nome + (pend ? ', com ' + pend + (pend === 1 ? ' sugestão esperando' : ' sugestões esperando') : rev ? ', já revisada' : '') + '. Pode falar, Doutora.', 'local');
  }
  navegar(passo, c) {
    const nomes = c.Lb.ests.map(e => e.nome); let i = nomes.indexOf(MZ.selecao(c.ctx.key));
    i = i < 0 ? (passo > 0 ? 0 : nomes.length - 1) : i + passo;
    if (i < 0) return this.diz('Doutora, essa já é a primeira estrutura.');
    if (i >= nomes.length) return this.diz('Doutora, essa é a última estrutura. Depois dela vem a conclusão.');
    return this.irParaEstrutura(nomes[i], c);
  }
  listarOpcoes(nome, c) {
    MZ.selecionarEst(c.ctx.key, nome); const usos = this.motor.A.usos || {};
    const lista = this.motor.FR.filter(f => f.estrutura === nome).map((f, i) => ({ f, u: usos[f.estrutura + '|' + f.texto] || 0, i })).sort((a, b) => b.u - a.u || a.i - b.i)
      .map(x => ({ id: x.f.id, estrutura: nome, chave: x.f.chave, texto: x.f.texto, valores: [] }));
    if (!lista.length) return this.diz('Doutora, não tenho frases de ' + nome + ' no seu banco ainda. Pode ditar, que eu escrevo do jeito que a senhora falar.');
    return this.mostrarOpcoes(lista, 'listar ' + nome, 'busca', 'frases de ' + nome);
  }
  listarEstruturas(c) {
    const ja = new Set(c.Lb.ests.map(e => e.nome)), mo = this.motor.M[c.ctx.exame] && this.motor.M[c.ctx.exame][c.Lb.mi || 0], doExame = mo ? mo[5].map(x => x[0]) : [];
    const nomes = [...new Set([...doExame, ...[...this.motor.ESTRUTURAS].sort((a, b) => a.localeCompare(b))])].filter(n => !ja.has(n));
    if (!nomes.length) return this.diz('Doutora, todas as estruturas que eu conheço já estão no laudo. Para uma nova, diga “adiciona a estrutura” e o nome.');
    return this.mostrarOpcoes(nomes.map(n => ({ estruturaNova: true, estrutura: n, texto: n })), 'estruturas', 'estruturas', 'estruturas');
  }
  listarConclusoes(c) {
    const lista = this.motor.CO.filter(x => !x.exame || x.exame === c.ctx.exame).map(x => ({ conclusao: true, id: x.id, texto: x.texto, valores: [] }));
    if (!lista.length) return this.diz('Doutora, não tenho conclusões guardadas para ' + c.ctx.exame + '.');
    return this.mostrarOpcoes(lista, 'conclusões', 'busca', 'conclusões');
  }
  maisOpcoes() {
    const c = this.s.conf; if (!c || !c.todas) return this.diz('Doutora, não tem lista aberta agora.');
    const pag = c.pag + 1, lista = c.todas.slice(pag * MZ.POR_PAGINA, (pag + 1) * MZ.POR_PAGINA);
    if (!lista.length) { this.set({ conf: { ...c, lista: c.todas.slice(0, MZ.POR_PAGINA), pag: 0, i: -1 } }); return this.diz('Doutora, acabaram as opções. Voltei para as primeiras.'); }
    this.set({ conf: { ...c, lista, pag, i: -1 } });
    return this.diz('Mais ' + lista.length + ' opções na tela, Doutora. A numeração começa de novo na primeira.');
  }
  lerOpcoes(idxs) {
    const c = this.s.conf; if (!c) return this.diz('Doutora, não tem lista aberta agora.');
    const ns = ['Primeira', 'Segunda', 'Terceira', 'Quarta', 'Quinta', 'Sexta', 'Sétima', 'Oitava', 'Nona', 'Décima', 'Décima primeira', 'Décima segunda'];
    const it = (idxs && idxs.length ? idxs : c.lista.map((_, i) => i)).filter(i => c.lista[i]);
    if (!it.length) return this.diz('Doutora, essa opção não existe. São ' + c.lista.length + ' na tela.');
    if (idxs && idxs.length === 1) this.set({ conf: { ...c, i: idxs[0] } });
    return this.diz(it.map(i => ns[i] + ': ' + this.curto(c.lista[i].texto, idxs && idxs.length === 1 ? 400 : 110) + '.').join(' ') + (idxs && idxs.length === 1 ? ' Coloco essa?' : ''), 'local');
  }
  // §6 "quero adicionar uma descrição ao fígado": mostra as descrições do banco da Doutora para ela escolher
  oferecerDescricao(nome, c) {
    MZ.selecionarEst(c.ctx.key, nome); if (this.o.mudou) this.o.mudou();
    const usos = this.motor.A.usos || {}, ja = new Set(c.Lb.ests.filter(e => e.nome === nome).flatMap(e => e.linhas.map(l => l.t)));
    const lista = this.motor.FR.filter(f => f.estrutura === nome && !ja.has(f.texto)).map((f, i) => ({ f, u: usos[f.estrutura + '|' + f.texto] || 0, i }))
      .sort((a, b) => b.u - a.u || (a.f.doModelo ? 1 : 0) - (b.f.doModelo ? 1 : 0) || a.i - b.i).slice(0, 3).map(x => ({ id: x.f.id, estrutura: nome, chave: x.f.chave, texto: x.f.texto, valores: [] }));
    if (!lista.length) return this.diz('Doutora, não tenho descrições de ' + nome + ' no seu banco ainda. Pode ditar o achado, ou dizer “escreve” e o texto, que eu anoto.');
    this.set({ conf: { lista, i: -1, falou: 'descrição de ' + nome, chave: '', modo: 'busca' } });
    return this.diz('Para ' + nome + ', no seu banco tem: ' + lista.map((o, i) => ['primeira', 'segunda', 'terceira'][i] + ', “' + this.curto(o.texto, 80) + '”').join('; ') + '. Qual eu coloco? Ou dite o achado, Doutora.', 'local');
  }
  // §7 incluir uma estrutura que não está no laudo, no lugar dela no modelo, com o campo vazio (provisória)
  incluirEstrutura(falado, c, calado) {
    const conhecidos = [...new Set([...this.motor.ESTRUTURAS, ...Object.keys(this.motor.ESTR_ALIAS)])], nf = this.motor.norm(falado).replace(/[.!?]$/, '');
    let nome = conhecidos.find(x => this.motor.norm(x) === nf);
    if (!nome) { const tk = new Set(this.motor.tokens(nf)); const e = tk.size <= 2 ? this.motor.acharEstrutura(tk, null) : null; nome = e && this.motor.tokens(e).some(w => tk.has(w)) ? e : falado.trim().replace(/[.!?]$/, '').replace(/^\S/, ch => ch.toUpperCase()); }
    if (c.Lb.ests.some(e => e.nome === nome)) { MZ.selecionarEst(c.ctx.key, nome); if (calado) return; return this.diz('Doutora, ' + nome + ' já está no laudo: é a estrutura ' + MZ.numeros(c.Lb)[nome] + '. Pode ditar a descrição.'); }
    const mo = this.motor.M[c.ctx.exame] && this.motor.M[c.ctx.exame][c.Lb.mi || 0], ordem = mo ? mo[5].map(x => x[0]) : [], io = ordem.indexOf(nome);
    const pos = io >= 0 ? (ordem.slice(0, io).reverse().find(n => c.Lb.ests.some(e => e.nome === n)) || 'inicio') : undefined;
    const p = { id: 'e' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5), tipo: 'incluir_estrutura', est: nome, estNova: true, pos, origem: this.o.onde, falou: falado, quando: new Date().toTimeString().slice(0, 5) };
    MZ.gravarPropostas(c.ctx.key, [...MZ.propostasDe(c.ctx.key), p]); this.visto[p.id] = MZ.assinatura(p);
    MZ.registrar(c.ctx.key, { acao: 'propor', id: p.id, est: nome, tipo: p.tipo, txt: MZ.textoProp(p), descricao: MZ.descrever(p), falou: falado, ...this.quem() });
    MZ.selecionarEst(c.ctx.key, nome);
    this.set({ hist: [...this.s.hist, { tipo: 'prop', key: c.ctx.key, ids: [p.id] }].slice(-20) }); if (this.o.mudou) this.o.mudou();
    if (calado) return; return this.encosta(this.feito() + ' Incluí a estrutura ' + nome + (pos === 'inicio' ? ' no começo do laudo' : pos ? ' depois de ' + pos + ', como no modelo' : ' no fim do laudo') + ', com o campo vazio para a descrição. Fica em amarelo até a senhora confirmar.', 'local');
  }
  // limpa o que o reconhecimento de voz põe no meio do comando (vírgula, ponto, "abri", ordem trocada)
  prepT(t) {
    t = String(t).replace(/(\d)[,](\d)/g, '$1§$2').replace(/(\d)[.](\d)/g, '$1¤$2').replace(/[,.;]+/g, ' ').replace(/§/g, ',').replace(/¤/g, '.').replace(/\s+/g, ' ').trim();
    t = t.replace(/^(?:(?:entao|e|eh|ah|bom|ta|ok|certo|perfeito|pois|tipo|agora|beleza)\s+)+(?=\S)/, '').replace(/^(?:editora|doutora)\s+/, '');
    for (let i = 0; i < 3; i++) { const u = t.replace(/^(?:entao|e|agora|ok|okay|ta|bom|certo|beleza|perfeito|olha|ai|ah|hum|eh|so)\s+(?=\S)/, ''); if (u === t) break; t = u; }   // "então quarta opção", "é abri Maria"
    t = t.replace(/^(?:abri|abria|abre ai|abra ai)\b/, 'abre');
    if (t.split(' ').length > 6) { const mf = t.match(/(?:^|\s)((?:remove|remover|tira|tirar|apaga|apagar|rejeita|rejeitar|confirma|confirmar|aprova|aprovar|ler|le|leia|edita|editar) (?:a |as )?linhas? \d{1,3}(?:(?: e | ?, ?)\d{1,3})*)$/);
      if (mf && !t.startsWith(mf[1])) t = mf[1]; }   // "a caixa de som está atrapalhando, mas enfim, remover linha 10"
    { const V = '(confirma|confirmar|confirmo|aceita|aceitar|aprova|aprovar|rejeita|rejeitar|rejeito|descarta|descartar|tira|tirar|apaga|apagar|le|ler|leia)';
      const ach = [...t.matchAll(new RegExp('\\b' + V + ' (?:a |as )?linhas? (\\d{1,3}(?:(?: e | ?, ?| a | ate )\\d{1,3})*)', 'g'))];
      if (ach.length && t.startsWith(ach[0][0])) {
        const tipo = v => /^(confirm|aceit|aprov)/.test(v) ? 'confirmar' : /^(rejeit|descart)/.test(v) ? 'rejeitar' : /^(tir|apag)/.test(v) ? 'tirar' : 'ler';
        const mesmos = ach.every(x => tipo(x[1]) === tipo(ach[0][1]));
        if (mesmos) { const ns = [...new Set(ach.flatMap(x => this.numerosDe(x[2])))]; return tipo(ach[0][1]) + (ns.length > 1 ? ' linhas ' + ns.slice(0, -1).join(', ') + ' e ' + ns[ns.length - 1] : ' linha ' + ns[0]); } } }
    const m = t.match(/^(?:a )?linha (\d{1,3}) (confirma|confirmar|confirmo|confirmada|aceita|aceitar|aprova|aprovar|rejeita|rejeitar|rejeito|rejeitada|descarta|descartar|tira|tirar|apaga|apagar|edita|editar|le|ler|leia)\b/);
    if (m) t = m[2].replace(/da$/, 'r') + ' linha ' + m[1];
    return t;
  }
  pareceResposta(t) {
    return MZ.ordinais(t).length > 0 && t.split(' ').length <= 12 && /^(?:(?:pode )?(?:coloca|coloque|coloco|poe|ponha|bota|usa|usar|use|quero|escolho|pode ser|fica|adiciona|adicionar|inclui|incluir|insere|inserir|pega|pegue|ler|le|leia|me le|me leia|ler pra mim)\s+)?(?:a |o |as |os )?(?:opcao |opcoes |numero |numeros )?(?:primeira|segunda|terceira|quarta|quinta|sexta|setima|oitava|nona|decima|\d)/.test(t)
      || /^(mais opcoes|outras opcoes|tem mais|mais|proxima pagina|proximas|mostra mais|ler as opcoes|ler todas|le as opcoes|leia as opcoes|ler as outras|nenhuma|nenhuma delas|cancela)$/.test(t);
  }
  proporConclusao(texto, modo, c, falou) {
    const nova = { t: this.formatarDitado(texto), c: [], v: {} };
    if (!nova.t) return this.diz('O que eu escrevo na conclusão, Doutora?');
    this.proporDireto({ id: 'c' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5), tipo: 'conclusao', modo, nova, origem: this.o.onde, falou: falou || texto, quando: new Date().toTimeString().slice(0, 5) }, c);
    return this.encosta(this.feito() + (modo === 'trocar' ? ' A conclusão passa a ser: “' : ' Acrescentei na conclusão: “') + this.curto(nova.t, 100) + '”. ' + this.ondeFica(), 'local');
  }
  // números de linha ditos de vários jeitos: "3", "3 e 4", "3, 4 e 5", "3 a 5", "da 3 até a 5"
  numerosDe(s) { const m = s.match(/(\d{1,3})\s*(?:a|ate|ate a|até|até a)\s*(?:linha\s+)?(\d{1,3})/); if (m && +m[2] >= +m[1] && +m[2] - +m[1] < 30) return Array.from({ length: +m[2] - +m[1] + 1 }, (_, i) => +m[1] + i); return (s.match(/\d{1,3}/g) || []).map(Number); }
  sugPorNumero(n, c) { const ps = MZ.propostasDe(c.ctx.key), ns = MZ.numerosSugestoes(c.ctx.L, ps); return ps.filter(p => ns[p.id] === n); }
  lerLinhas(ns, c) {
    const L = c.ctx.L, partes = [];
    for (const n of ns) { const x = MZ.linhaPorNumero(L, n), sp = this.sugPorNumero(n, c), sug = sp.length ? ' (em amarelo: ' + sp.map(p => MZ.descrever(p).replace(/:$/, '') + (p.tipo === 'incluir_estrutura' && !p.nova ? '' : ' “' + this.curto(MZ.textoProp(p), 120).replace(/[.\s]+$/, '') + '”')).join('; ') + ')' : '';
      partes.push(x ? 'Linha ' + n + (ns.length === 1 ? ', em ' + x.est : '') + ': ' + MZ.preencher(x.l).replace(/_{2,}|\{c\d+\}/g, 'em branco').replace(/[.\s]+$/, '') + sug : sp.length ? 'Linha ' + n + sug : 'A linha ' + n + ' não existe'); }
    const x0 = MZ.linhaPorNumero(L, ns[0]); if (x0) MZ.selecionarEst(c.ctx.key, x0.est);
    return this.diz(partes.join('. ') + '.', 'local');
  }
  // estrutura de que a Doutora está falando sem dizer o nome: a selecionada, ou a única do laudo
  estAtual(c) { const sel = MZ.selecao(c.ctx.key); if (sel && c.Lb.ests.some(e => e.nome === sel)) return sel; return c.Lb.ests.length === 1 ? c.Lb.ests[0].nome : null; }
  usarFrase(f, c, falou) {
    const M = MZ.laudoParaMotor(c.Lb, c.ctx.exame);
    if (!this.estDoExame(c).includes(f.estrutura) && !c.Lb.ests.some(e => e.nome === f.estrutura)) this.incluirEstrutura(f.estrutura, c, true);
    const ids = this.propor([{ tipo: 'frase', id: f.id, valores: [], modo: 'auto' }], M, c.ctx, falou);
    if (!ids.length) return this.diz('Doutora, essa frase já está no laudo.');
    return this.encosta(this.feito() + ' Pedi para ' + this.descreverPedido(ids, c.ctx) + '. ' + this.ondeFica(), 'local');
  }
  // todos os jeitos de pedir as coisas do laudo que não são ditado (pedido de 07/12: "prever todo tipo de comando")
  comandosGerais(t, resto) {
    const c = this.ctxLaudo(), sem = () => this.diz('Doutora, diga primeiro o paciente: “abre a Maria”, por exemplo.'), pal = t.split(' ').length; let m;
    const calar = () => { try { window.speechSynthesis.cancel(); } catch (e) {} this.falandoAte = Date.now() + 300; };
    // "pare, não quero que você fique lendo…", "não leia, espere o comando"
    if (/^(pare|chega|espera|espere)\b/.test(t) && pal > 3 || /^(nao (leia|le|precisa ler|fique lendo|fica lendo)|so (leia|le) quando|espere? (o|os) comando)/.test(t)) {
      calar(); return this.diz('Parei, Doutora. Só leio quando a senhora pedir: “ler a primeira”, “ler a linha 3”, “ler a conclusão”.'); }
    // ajuda
    if (/^(ajuda|socorro|o que (eu )?(posso|consigo) (falar|dizer|pedir)|quais (sao )?(os )?comandos|me (ajuda|explica) (os comandos|o que falar)|lista de comandos|comandos)\b/.test(t))
      return this.diz('Doutora, a lista completa está na tela, em “Comandos da Marina”. Alguns: adicionar estrutura, adicionar linha no fígado, coloque a terceira, ler a primeira, editar linha 3, confirmar linha 1, marcar como revisada, desfaz e confirmar laudo.', '', { ajuda: true });
    // pedido grande para a Marina (não é ditado): "eu quero que você…", "não quero que você saia lendo…"
    if (pal >= 12 && /\b(voce|vc|minha assistente|a marina)\b/.test(t) && /\b(quero que|nao quero|queria que|tem que|precisa|gostaria|deve|devia)\b/.test(t) && !/^(escreve|anota|coloca|aprende)\b/.test(t)) {
      calar(); const l = MZ.ler('econ.marina.pedidosDra') || []; l.push({ quando: new Date().toISOString(), texto: resto }); MZ.gravar('econ.marina.pedidosDra', l.slice(-50));
      return this.diz('Entendi, Doutora. Anotei o seu pedido para melhorar a Marina. Não mudei nada no laudo.'); }
    // ---- mudar de lugar: linhas e estruturas (Esp. §11) ----
    { const rm = this.cmdMover(t, c, resto); if (rm !== null) return rm; }
    // ---- estrutura inteira: "remove a estrutura 5", "preencher normal o fígado", "deixa o fígado normal" ----
    if (c && (m = t.match(/^(?:remove|remover|tira|tirar|apaga|apagar|exclui|excluir|retira|retirar|deleta|deletar)\s+(?:a\s+)?estrutura\s+(.+)$/))) {
      const nome = this.estNoTexto(m[1], c, true); if (!nome) return this.diz('Doutora, não achei a estrutura ' + m[1] + ' neste laudo.');
      return this.processar('Marina, tira o ' + nome.toLowerCase(), 'texto'); }
    if (c && ((m = t.match(/^(?:preencher|preenche|preencha|deixa|deixar|deixe|coloca|coloque|volta|voltar|bota|poe)\s+(?:o |a )?(?:texto )?normal\s+(?:n[oa]s? |d[oa]s? |em |pr[oa] |para o |para a |o |a )?(.+)$/)) || (m = t.match(/^(?:deixa|deixar|deixe|coloca|coloque|volta|voltar)\s+(?:o |a )?(.+?)\s+(?:como )?normal$/)))) {
      const nome = this.estNoTexto(m[1], c, true); if (nome) return this.processar('Marina, ' + nome.toLowerCase() + ' normal', 'texto'); }
    // ---- reabrir o laudo confirmado ----
    if (c && /^(?:reabrir|reabre|reabra|abrir de novo|abre de novo|desbloquear|desbloqueia|voltar a editar|volta a editar|corrigir|destravar|destrava)\s+(?:o |a )?(?:laudo|exame)$/.test(t)) {
      if (!this.exameConfirmado(c.ctx.key)) return this.diz('Doutora, o laudo já está aberto para mudanças.');
      MZ.registrar(c.ctx.key, { acao: 'reabrir', est: 'Laudo', txt: 'Laudo reaberto para correção', ...this.quem() }); if (this.o.mudou) this.o.mudou();
      return this.diz('Pronto, Doutora. Reabri o laudo para correção. Quando terminar, diga “confirmar laudo”.'); }
    if (/^(?:mas |e )?(?:eu )?nao (?:pedi|mandei|falei|disse|quero isso|era isso)\b|^(?:voce|vc) (?:errou|entendeu errado|colocou errado)/.test(t)) { const n = c ? MZ.propostasDe(c.ctx.key).length : 0; return this.diz('Desculpe, Doutora. ' + (n ? 'Diga “desfaz” para tirar a última sugestão, ou “rejeitar tudo” para as ' + n + ' amarelas.' : 'Não ficou nada esperando. Se algo entrou errado, diga “desfaz”.')); }
    if (/^(abre|abrir|abra)$/.test(t)) return this.diz('Abrir o quê, Doutora? Um paciente (“abre a Maria”) ou um exame (“abrir tireoide”)?');
    if (/^(ler|le|leia)( a| o)? (primeira|segunda|terceira|quarta|quinta|sexta|setima|oitava|nona|decima|opcao \d+)$/.test(t) && !this.s.conf) return this.diz('Doutora, não tem lista aberta agora. Para ler uma linha, diga “ler a linha 3”.');
    // ---- "escreve …": texto do jeito que a Doutora falou (na estrutura dita, na selecionada, ou em Descrição) ----
    if (c && /^(?:escreve|escreva|escrever|anota|anote|anotar|digita|digite|registra|registre)\b/.test(t)) { const d = this.ditadoLivre(resto, t, c, null, true); if (d !== false) return d; }
    // ---- campos de valor (especificação técnica §9–10): nunca inventa número; sem linha clara, pergunta ----
    if (c && /^(?:mostra|mostrar|mostre|quais|ler|le|leia|tem)\s+(?:os |as )?(?:campos|valores|medidas)\s+(?:vazios|vazias|sem preencher|sem preenchimento|em branco|faltando|que faltam)\b/.test(t)) {
      const NL = MZ.numerosLinhas(c.ctx.L), falta = []; c.ctx.L.ests.forEach((e, i) => e.linhas.forEach((l, j) => { const vz = (l.t.match(/\{c\d+\}/g) || []).filter(x => !(l.v && l.v[x.slice(1, -1)])).length; if (vz) falta.push('linha ' + NL[i][j] + (vz > 1 ? ' (' + vz + ' campos)' : '')); }));
      return this.diz(falta.length ? 'Campos vazios, Doutora: ' + falta.join(', ') + '. Diga, por exemplo, “linha ' + falta[0].match(/\d+/)[0] + ', primeiro valor 10,5”.' : 'Doutora, não tem campo vazio neste laudo.', 'local'); }
    if (c && (m = t.match(/^(?:(?:a )?linha (\d{1,3})\s+)?(?:(?:altera|alterar|altere|muda|mudar|mude|troca|trocar|corrige|corrigir|coloca|coloque|preenche|preencher|preencha|poe)\s+)?(?:so |somente |apenas )?(?:o |a )?(primeiro|primeira|segundo|segunda|terceiro|terceira|quarto|quarta|1|2|3|4)\s+(?:valor|campo|medida|numero)(?:\s+d[ao]\s+linha\s+(\d{1,3}))?\s*(?:e|eh|é|para|pra|por|fica|com|:)?\s*(\d+(?:[.,]\d+)?)\s*(?:cm|mm|ml|cc)?$/))) {
      const nl = +(m[1] || m[3] || 0), qual = MZ.ordinais(m[2])[0], valor = m[4];
      let alvo = nl ? MZ.linhaPorNumero(c.ctx.L, nl) : null;
      if (!nl) { const sel = this.estAtual(c), cands = []; const NL = MZ.numerosLinhas(c.ctx.L); c.ctx.L.ests.forEach((e, i) => e.linhas.forEach((l, j) => { if ((!sel || e.nome === sel) && /\{c\d+\}/.test(l.t)) cands.push(NL[i][j]); }));
        if (cands.length !== 1) return this.diz('De qual linha, Doutora? ' + (cands.length ? 'Têm campos as linhas ' + cands.slice(0, 6).join(', ') + '. ' : '') + 'Diga, por exemplo, “linha ' + (cands[0] || 8) + ', ' + m[2] + ' valor ' + valor + '”.');
        alvo = MZ.linhaPorNumero(c.ctx.L, cands[0]); }
      if (!alvo) return this.diz('Doutora, não tem linha ' + nl + ' neste laudo.');
      const ks = (alvo.l.t.match(/\{c\d+\}/g) || []).map(x => x.slice(1, -1));
      if (!ks.length) return this.diz('Doutora, essa linha não tem campo de valor.');
      if (!ks[qual]) return this.diz('Doutora, essa linha tem ' + ks.length + (ks.length === 1 ? ' campo.' : ' campos.') + ' Qual deles?');
      const ps0 = MZ.propostasDe(c.ctx.key), p0 = ps0.find(p => p.tipo === 'trocar' && p.est === alvo.est && p.alvo === alvo.l.t && p.nova && p.nova.t === alvo.l.t);
      const nova = { t: alvo.l.t, c: alvo.l.c || [], v: { ...(alvo.l.v || {}), ...((p0 && p0.nova.v) || {}), [ks[qual]]: valor } };
      if (p0) { p0.nova = nova; MZ.gravarPropostas(c.ctx.key, ps0); this.visto[p0.id] = MZ.assinatura(p0); MZ.registrar(c.ctx.key, { acao: 'editar', id: p0.id, est: alvo.est, tipo: 'trocar', txt: MZ.preencher(nova), ...this.quem() }); if (this.o.mudou) this.o.mudou();
        return this.encosta(this.feito() + ' Juntei na mesma sugestão: “' + this.curto(MZ.preencher(nova), 90) + '”. ' + this.ondeFica(), 'local'); }
      this.proporDireto({ id: 'v' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5), tipo: 'trocar', est: alvo.est, alvo: alvo.l.t, nova, origem: this.o.onde, falou: resto, quando: new Date().toTimeString().slice(0, 5) }, c);
      return this.encosta(this.feito() + ' ' + ['Primeiro', 'Segundo', 'Terceiro', 'Quarto'][qual] + ' valor da linha ' + (nl || MZ.numerosLinhas(c.ctx.L).flat().find(n => MZ.linhaPorNumero(c.ctx.L, n).l === alvo.l)) + ': ' + valor + '. Fica: “' + this.curto(MZ.preencher(nova), 90) + '”. ' + this.ondeFica(), 'local'); }
    // ---- repetir ----
    if (/^(repete|repita|repetir|pode repetir|repete por favor|fala de novo|diz de novo|fala outra vez|o que voce (disse|falou)|como e que e|nao ouvi|nao escutei)$/.test(t)) { const u = [...this.s.conversa].reverse().find(x => x.quem === 'marina'); return this.diz(u ? u.texto : 'Em que posso ajudar, Doutora?', u ? u.fonte : ''); }
    // ---- ler linhas: "ler linha 3", "o que está na linha 4", "ler linhas 3 e 4", "ler da linha 3 até a 5" ----
    const NUM = '(\\d{1,3}(?:\\s*(?:,|e|a|ate|ate a)\\s*(?:linha\\s+|a\\s+)?\\d{1,3})*)';
    if ((m = t.match(new RegExp('^(?:pode |marina )?(?:ler|le|leia|me le|me leia|le pra mim|ler pra mim|leia pra mim|repete|repetir|repita|fala|diz|me fala|me diz|o que (?:esta|ta|tem|diz|fala)(?: escrito)?|como (?:esta|ficou|ta)|qual (?:e|eh)(?: o texto)?|vai para|vai pra|ir para|mostra|mostrar)\\s+(?:a |as |o )?(?:da |na |nas |pela )?linhas?\\s+(?:da\\s+|de\\s+)?' + NUM + '\\??$')))) {
      if (!c) return sem(); const ns = this.numerosDe(m[1]); if (/^(vai|ir|mostra)/.test(t) && ns.length === 1) { const x = MZ.linhaPorNumero(c.ctx.L, ns[0]); if (!x) return this.diz('Doutora, não tem linha ' + ns[0] + ' neste laudo.'); MZ.selecionarEst(c.ctx.key, x.est); if (this.o.mudou) this.o.mudou(); return this.diz('Linha ' + ns[0] + ', em ' + x.est + '.'); }
      return this.lerLinhas(ns, c); }
    if (c && (m = t.match(/^(?:(?:ler|le|leia|me le) a|o que (?:esta|tem) na) (ultima|primeira) linha(?: d[aeo]s? (.+))?$/))) {
      const nome = m[2] ? this.estNoTexto(m[2], c, true) : null, NL = MZ.numerosLinhas(c.ctx.L), todos = c.ctx.L.ests.map((e, i) => ({ e, ns: NL[i] })).filter(x => !nome || x.e.nome === nome).flatMap(x => x.ns);
      if (!todos.length) return this.diz('Doutora, ' + (nome ? nome + ' não tem linhas.' : 'o laudo não tem linhas.')); return this.lerLinhas([m[1] === 'ultima' ? todos[todos.length - 1] : todos[0]], c); }
    // ---- ler as sugestões que estão esperando ----
    if (c && /^(?:pode )?(?:ler|le|leia|me le|me fala|fala|diz|quais (?:sao )?|o que (?:esta|ta|tem))\s*(?:as |o )?(?:sugestoes|amarelas|linhas amarelas|alteracoes|pendencias|mudancas|que esta esperando|esperando|em amarelo)(?: esperando| pendentes| que faltam)?$/.test(t)) {
      const ps = MZ.propostasDe(c.ctx.key); if (!ps.length) return this.diz('Doutora, não tem nenhuma sugestão esperando.');
      const ns = MZ.numerosSugestoes(c.ctx.L, ps); return this.diz(ps.length + (ps.length === 1 ? ' sugestão esperando. ' : ' sugestões esperando. ') + ps.map(p => 'Linha ' + ns[p.id] + ', ' + MZ.descrever(p).replace(/:$/, '') + (p.tipo === 'incluir_estrutura' && !p.nova ? '' : ': ' + this.curto(MZ.textoProp(p), 90).replace(/[.\s]+$/, ''))).join('. ') + '.', 'local'); }
    // ---- tirar várias linhas / a última ----
    if (c && (m = t.match(new RegExp('^(?:remove|remover|tira|tirar|apaga|apagar|exclui|excluir|retira|retirar|deleta|deletar)\\s+(?:as\\s+)?linhas\\s+' + NUM + '$')))) {
      const ns = this.numerosDe(m[1]); ns.forEach(n => this.linhaCmd('tirar', n, null, c));
      return this.encosta(this.feito() + ' Pedi para tirar as linhas ' + ns.slice(0, -1).join(', ') + ' e ' + ns[ns.length - 1] + '. ' + this.ondeFica()); }
    if (c && (m = t.match(/^(?:remove|remover|tira|tirar|apaga|apagar|exclui|excluir|retira|retirar|deleta|deletar)\s+a\s+ultima\s+linha(?:\s+d[aeo]s?\s+(.+))?$/))) {
      const nome = m[1] ? this.estNoTexto(m[1], c, true) : this.estAtual(c), NL = MZ.numerosLinhas(c.ctx.L), todos = c.ctx.L.ests.map((e, i) => ({ e, ns: NL[i] })).filter(x => !nome || x.e.nome === nome).flatMap(x => x.ns);
      if (!todos.length) return this.diz('Doutora, não achei a última linha.'); return this.linhaCmd('tirar', todos[todos.length - 1], null, c); }
    // ---- editar: "corrige a linha 3", "a linha 3 fica …", "reescreve a linha 2" ----
    if (c && (m = t.match(/^(?:corrige|corrigir|muda|mudar|altera|alterar|reescreve|reescrever|ajusta|ajustar|arruma|arrumar|substitui|substituir|troca|trocar|modifica|modificar)\s+(?:a\s+)?linha\s+(\d{1,3})$/))) return this.comandosEspec('editar linha ' + m[1], 'editar linha ' + m[1]);
    if (c && (m = t.match(/^(?:a\s+)?linha\s+(\d{1,3})\s+(?:fica|ficara|passa a ser|vira|deve ser|vai ser|muda para|troca por|e)\s+\S/))) return this.linhaCmd('trocar', +m[1], resto.replace(/^.*?\blinha\s+\S+\s+(?:fica|ficará|ficara|passa a ser|vira|deve ser|vai ser|muda para|troca por|é|e)\s+/i, ''), c);
    // ---- linha nova depois/antes de uma linha, sem o texto ainda ----
    if (c && (m = t.match(/^(?:adicionar|adiciona|acrescenta|acrescentar|inclui|incluir|insere|inserir|coloca|colocar|cria|criar|abre|abrir|nova|quero)\s+(?:uma\s+)?(?:nova\s+)?(?:linha|frase)\s+(?:nova\s+)?(depois|abaixo|embaixo|apos|antes|acima|em cima)\s+(?:da|de|do)\s+(?:linha\s+)?(\d{1,3})$/))) {
      let n = +m[2]; const x = MZ.linhaPorNumero(c.ctx.L, n); if (!x) return this.diz('Doutora, não tem linha ' + n + ' neste laudo.');
      if (/antes|acima|em cima/.test(m[1])) { const ant = MZ.linhaPorNumero(c.ctx.L, n - 1); if (!ant || ant.est !== x.est) return this.diz('Doutora, a linha ' + n + ' é a primeira de ' + x.est + '. Eu coloco depois de uma linha: diga, por exemplo, “depois da linha ' + n + '”.'); n -= 1; }
      const y = MZ.linhaPorNumero(c.ctx.L, n);
      return this.diz('O que eu escrevo depois da linha ' + n + ', Doutora? Pode falar, ou escolher na pesquisa que abri no laudo.', '', { pend: { tipo: 'texto', apos: n }, ed: { tipo: 'linha_apos', est: y.est, alvoT: y.l.t, num: n }, edVal: '', edQ: '' }); }
    // ---- conclusão ----
    if (c && (m = t.match(/^(?:editar|edita|edite|corrige|corrigir|muda|mudar|altera|alterar|troca|trocar|reescreve|reescrever|substitui|substituir)\s+(?:a\s+)?conclusao(?:\s+(?:para|por|pra|com)\s+\S.*)?$/))) {
      const txt = resto.replace(/^.*?conclus[aã]o\s*(?:para|por|pra|com)?\s*/i, '');
      if (/\s(para|por|pra|com)\s+\S/.test(t)) return this.proporConclusao(txt, 'trocar', c, resto);
      return this.diz('O que eu escrevo na conclusão, Doutora? Pode falar, ou escolher na pesquisa que abri no laudo.', '', { pend: { tipo: 'texto', conc: true }, ed: { tipo: 'conc_editar' }, edVal: c.Lb.conclusao || '', edQ: '' }); }
    if (c && (m = t.match(/^(?:acrescenta|acrescentar|adiciona|adicionar|coloca|colocar|poe|bota|inclui|incluir|escreve|escrever|anota)\s+(?:na|a|à|em|pra|para a)\s+conclusao\s+\S/))) return this.proporConclusao(resto.replace(/^.*?conclus[aã]o\s*[:,]?\s*/i, ''), undefined, c, resto);
    if (c && /^(?:o que (?:esta|tem|diz) na conclusao|como (?:esta|ta|ficou) a conclusao|qual (?:e|eh) a conclusao)$/.test(t)) return this.diz('Conclusão: ' + (c.Lb.conclusao || 'vazia').replace(/[.\s]+$/, '') + '.', 'local');
    // ---- listas (nada é lido: aparecem na tela) ----
    if (/^(?:(?:quero |vou |pode |vamos )?(?:adicionar|adiciona|acrescentar|acrescenta|incluir|inclui|inserir|insere|colocar|coloca|criar|cria|botar|bota)\s+(?:uma |a |outra )?(?:nova )?estrutura(?: nova)?|(?:quais|que) (?:sao )?(?:as )?estruturas(?: (?:eu )?(?:tenho|posso|existem|tem|da para|posso colocar|posso adicionar))?|(?:listar|lista|liste|mostra|mostrar|mostre) (?:as )?estruturas|(?:me )?(?:lembra|lembre) (?:as )?estruturas)$/.test(t)) return c ? this.listarEstruturas(c) : sem();
    if ((m = t.match(/^(?:(?:quero |vou |pode |vamos )?(?:adicionar|adiciona|acrescentar|acrescenta|incluir|inclui|inserir|insere|colocar|coloca|botar|bota|escolher)\s+(?:uma |a |outra )?(?:nova )?(?:linha|frase)(?: nova)?|(?:quais|que) (?:sao )?(?:as )?(?:frases|opcoes)(?: (?:que )?(?:tem|eu tenho|tenho|existem))?|(?:me )?(?:lembra|lembre|mostra|mostre|mostrar|listar|lista)(?: (?:pra|para) mim)? (?:as )?(?:frases|opcoes)(?: de frases?)?|opcoes de frases?|o que (?:eu )?(?:posso|da para|consigo) (?:falar|dizer|colocar|escrever)|(?:me )?(?:de|da|mostra|mostre|traz|traga|da me|de me)(?: as| umas| mais)? opcoes|quais (?:sao )?(?:as )?opcoes|opcoes)(?:\s+(?:(?:no|na|nos|nas|em|ao|a|à|do|da|dos|das|de|para o|para a|pro|pra)\s+)?(.+))?$/))) {
      if (!c) return sem(); const nome = m[1] ? this.estNoTexto(m[1], c, false) || (this.motor.ESTRUTURAS.find(x => this.motor.norm(x) === this.motor.norm(m[1]))) : this.estAtual(c);
      if (!nome && m[1] && /^(?:adicionar|adiciona|acrescentar|acrescenta|incluir|inclui|inserir|insere|colocar|coloca)\b/.test(t) && this.palavras(m[1]).length >= 2) { const txt = resto.replace(/^.*?\b(?:linha|frase)\b\s*(?:nova\s*)?[:,]?\s*/i, ''); return this.ditadoLivre(txt, 'escreve ' + this.motor.norm(txt), c, null, true); }
      if (!nome) return this.diz('De qual estrutura, Doutora? Diga, por exemplo, “adicionar linha no fígado”, ou o número da estrutura.');
      return this.listarOpcoes(nome, c); }
    if (c && (m = t.match(/^(?:adicionar|adiciona|acrescentar|acrescenta|incluir|inclui|inserir|insere|colocar|coloca|escrever|escreve)\s+(?:uma |a )?(?:nova )?(?:linha|frase)\s+(?!(?:no|na|nos|nas|em|ao|a|do|da|de|para|pro|pra|depois|antes|abaixo|acima|apos)\s)(.+)$/))) {
      const nomeE = this.estNoTexto(m[1], c, true) || [...this.motor.ESTRUTURAS].find(x => this.motor.norm(x) === m[1]);
      if (nomeE) return this.listarOpcoes(nomeE, c);
      const est = this.estAtual(c) || (c.Lb.ests.length ? null : 'Descrição'); if (!est) return this.diz('Em qual estrutura eu escrevo, Doutora? Diga, por exemplo, “adicionar linha no fígado: …”.');
      const texto = this.formatarDitado(resto.replace(/^.*?\b(?:linha|frase)\s+/i, ''));
      const ids = this.propor([{ tipo: 'livre', estrutura: est, texto }], MZ.laudoParaMotor(c.Lb, c.ctx.exame), c.ctx, resto); if (!ids.length) return this.diz('Doutora, isso já está no laudo.');
      return this.encosta(this.feito() + ' Linha nova em ' + est + ': “' + this.curto(texto, 90) + '”. ' + this.ondeFica()); }
    if (/^((?:quais|que) (?:sao )?(?:as )?conclusoes(?: (?:eu )?(?:tenho|posso|existem|tem))?|(?:listar|lista|mostra|mostrar|me lembra|lembra) (?:as )?conclusoes|opcoes de conclus(?:ao|oes)|(?:adicionar|adiciona|colocar|coloca|escolher) (?:uma )?conclusao)$/.test(t)) return c ? this.listarConclusoes(c) : sem();
    if (this.s.conf && /^(mais opcoes|outras opcoes|tem mais|mais|proxima pagina|mostra mais)$/.test(t)) return this.maisOpcoes();
    // ---- ler (só quando a Doutora pede) ----
    if (c && (m = t.match(/^(?:pode )?(?:ler|le|leia|me le|me leia)\s+(?:a |o )?(conclusao|laudo(?: todo| inteiro| completo)?|tudo)$/))) {
      if (m[1] === 'conclusao') return this.diz('Conclusão: ' + (c.Lb.conclusao || 'vazia').replace(/[.\s]+$/, '') + '.', 'local');
      return this.diz(MZ.textoImpressao(c.Lb).join(' ').replace(/\{c\d+\}/g, 'em branco'), 'local'); }
    if (c && (m = t.match(/^(?:pode )?(?:ler|le|leia|me le|me leia)\s+(?:a |o |as |os )?(?:estrutura\s+)?(.+)$/)) && !/^(linha|primeira|segunda|terceira|quarta|quinta|sexta|setima|oitava|nona|decima|opcao|opcoes|\d)/.test(m[1])) {
      const nome = this.estNoTexto(m[1], c, true); if (nome) { const e = c.Lb.ests.find(x => x.nome === nome); MZ.selecionarEst(c.ctx.key, nome); return this.diz(nome + ': ' + (e.linhas.map(l => MZ.preencher(l)).join(' ') || 'sem texto ainda') + '.', 'local'); } }
    // ---- código da frase ("m17", "m 17", "coloca a e3") ----
    if (c && (m = t.match(/^(?:(?:coloca|coloque|poe|bota|adiciona|adicionar|acrescenta|usa|usar|insere|inserir|inclui|incluir|frase|codigo)\s+(?:a |o )?(?:frase |codigo )?)?([a-z]{1,2}) ?(\d{1,2})$/))) {
      const cod = m[1] + m[2], fs = this.motor.FR.filter(f => f.codigo === cod), doEx = this.estDoExame(c), f = fs.find(x => doEx.includes(x.estrutura) || c.Lb.ests.some(e => e.nome === x.estrutura)) || fs[0];
      if (f) return this.usarFrase(f, c, resto); }
    // ---- revisão ----
    if (c && (m = t.match(/^(.+?)\s+(?:pode )?(?:marcar|marca|marque|marco|esta|ta|fica|ficou)\s+(?:como\s+)?(?:revisad[ao]s?|conferid[ao]s?)$/))) { const nome = this.estNoTexto(m[1], c, true); if (nome) return this.confirmarEstrutura(nome, c); }
    if (c && ((m = t.match(/^(?:pode )?(?:marcar|marca|marque|marco|deixa|deixar|coloca|coloque|considera|considerar)\s+(?:a |o |as |os )?(?:estrutura\s+)?(.*?)\s*(?:como\s+)?(?:revisad[ao]s?|conferid[ao]s?|vist[ao]s?)$/)) || (m = t.match(/^(?:a |o |as |os |esta |essa )?(.+?)\s+(?:esta |ta |foi |foram |estao |ja esta |ja foi )?(?:revisad[ao]s?|conferid[ao]s?)$/)) || (/^(revisad[ao]s?|conferid[ao]s?|revisei|ja revisei|pronto revisei)$/.test(t) && (m = [t, '']))) ) {
      const alvo = (m[1] || '').replace(/^(estrutura|esta|essa|isso|isto|aqui|ela|ele)$/, '').trim();
      const nome = alvo ? this.estNoTexto(alvo, c, true) : this.estAtual(c);
      if (nome) return this.confirmarEstrutura(nome, c);
      if (!alvo) return this.diz('Qual estrutura, Doutora? Diga o nome ou o número, por exemplo “fígado revisado” ou “marca a estrutura 2 como revisada”.'); }
    if (c && (m = t.match(/^(?:desmarcar|desmarca|desmarque|(?:tirar|tira|retirar|retira|remover|remove|reabrir|reabre|desfazer|cancelar|cancela)(?: a)? revisao(?: d[aeo]s?)?)\s*(?:a |o )?(?:estrutura\s+)?(.*?)\s*(?:como )?(?:revisad[ao]s?)?$/))) {
      const nome = m[1] ? this.estNoTexto(m[1], c, true) : this.estAtual(c); if (!nome) return this.diz('Qual estrutura eu desmarco, Doutora?');
      MZ.marcarRevisada(c.ctx.key, nome, false); MZ.registrar(c.ctx.key, { acao: 'desfazer', est: nome, txt: 'Tirou a marca de revisada', ...this.quem() }); if (this.o.mudou) this.o.mudou();
      return this.diz('Pronto, Doutora. ' + nome + ' não está mais marcada como revisada.'); }
    // ---- "adicionar mama" / "adicionar fígado": nome de estrutura sozinho ----
    if (c && !/descricao|conclusao|linha|frase/.test(t) && (m = t.match(/^(?:quero |pode )?(?:adicionar|adiciona|acrescentar|acrescenta|incluir|inclui|inserir|insere|colocar|coloca|botar|bota)\s+(?:a |o |as |os )?(.{3,40})$/))) {
      const nf = m[1], tk = this.motor.tokens(nf), ja = c.Lb.ests.find(e => this.motor.tokens(e.nome).some(w => tk.includes(w)) && tk.length <= 2);
      if (ja) return this.listarOpcoes(ja.nome, c);
      const conhecido = [...this.motor.ESTRUTURAS].find(x => { const xt = this.motor.tokens(x); return tk.length <= 3 && tk.length && tk.every(w => xt.some(y => y === w || y.startsWith(w.slice(0, 4)) && w.length >= 4)); });
      if (conhecido) return this.incluirEstrutura(conhecido, c); }
    // ---- paciente só pelo nome ("Maria Graças", "Maria gracias") ----
    if (pal <= 4 && this.selecionar('abre ' + t, 2)) return;
    return false;
  }
  // "baço … remover" → "remover baço …"; "linha 5 troca por X" → "troca a linha 5 por X\"
  reordenar(txt) {
    let m = txt.match(/^linha\s+(\S+)\s+(troca|trocar|muda|mudar|corrige|corrigir|substitui|substituir)\s+(por|para)\s+(.+)$/i); if (m) return m[2] + ' a linha ' + m[1] + ' ' + m[3] + ' ' + m[4];
    m = txt.match(/^(.{5,}?)[,.]?\s+(remover|remove|tirar|tira|apagar|apaga|excluir|exclui|retirar|retira)[.!]?$/i);
    if (!m || /^(remove|remover|tira|tirar|apaga|apagar|exclui|excluir|retira|retirar|rejeita|rejeitar|confirma|confirmar|isso|pode|nao|não)\b/i.test(m[1])) return txt;
    return m[2] + ' ' + m[1];
  }
  estDoExame(c) { const mo = this.motor.M[c.ctx.exame] && this.motor.M[c.ctx.exame][c.Lb.mi || 0]; return [...new Set([...c.Lb.ests.map(e => e.nome), ...(mo ? mo[5].map(x => x[0]) : [])])]; }
  // estrutura citada pela Doutora (ignorando as palavras da própria frase do laudo)
  estMencionada(t, nomes, ignorar) {
    const tk = new Set(this.motor.tokens(String(t).replace(/[.,;:!?“”"]/g, ' '))); if (ignorar) this.motor.tokens(ignorar).forEach(w => tk.delete(w));
    let best = null, bs = 0;
    for (const n of nomes) { const al = new Set([...this.motor.tokens(n), ...(this.motor.ESTR_ALIAS[n] || []).map(w => this.motor.raiz(w))]); let s = 0; for (const w of tk) if (al.has(w)) s++; if (s > bs) { bs = s; best = n; } }
    return best;
  }
  vocab() { if (!this._voc) { this._voc = new Set(); for (const f of this.motor.FR) this.motor.tokens(f.texto).forEach(w => this._voc.add(w)); for (const c of this.motor.CO) this.motor.tokens(c.texto).forEach(w => this._voc.add(w)); } return this._voc; }
  // parece ditado de laudo (e não conversa)? precisa de palavras de laudo, sem jeito de conversa
  // a Doutora só ganha texto livre no laudo quando pede (vídeo de 07/12, 22h20: "eu tenho que lhe dizer a palavra")
  pedeEscrita(t) { return /^(?:escreve|escreva|escrever|anota|anote|anotar|coloca|coloque|colocar|poe|ponha|bota|adiciona|adicione|adicionar|acrescenta|acrescente|acrescentar|inclui|inclua|incluir|insere|insira|inserir|digita|digite|registra|registre|ditado)\b|^(?:na |coloca na |escreve na |poe na )?conclusao\b/.test(t); }
  pareceDitado(t, est) {
    if (/^(porque|por que|eu acho|acho que|sera que|nao sei|olha|veja|entendeu|sabe|tipo|quero que|ela |voce |marina )/.test(t) || /\b(entendeu|sabe|ne)\b\??$/.test(t)) return false;
    const al = new Set([...this.motor.tokens(est || ''), ...((this.motor.ESTR_ALIAS[est] || []).map(w => this.motor.raiz(w)))]);
    const voc = this.vocab(); return this.motor.tokens(t).filter(w => !al.has(w) && voc.has(w)).length >= 2;
  }
  formatarDitado(txt) {
    let s = String(txt).trim().replace(/^(?:escreve|escrever|anota|anotar|coloca|colocar|põe|poe|bota|adiciona|adicionar|acrescenta|acrescentar|inclui|incluir|insere|inserir)\s+(?:aí\s+|ai\s+|que\s+)?/i, '').replace(/^[:,\s]+/, '').trim();
    s = s.replace(/(\d)\.(\d)/g, '$1,$2'); if (!s) return s;
    s = s.charAt(0).toUpperCase() + s.slice(1); if (!/[.!?]$/.test(s)) s += '.'; return s;
  }
  // ditado livre (pedido de 07/12): "não presa ao modelo" — escreve do jeito que a Doutora falou, provisório, na estrutura certa
  ditadoLivre(resto, t, c, r, explicito) {
    if (!c || !c.Lb) return false;
    const M = MZ.laudoParaMotor(c.Lb, c.ctx.exame);
    if (/^(na |coloca na |escreve na |poe na )?conclusao\b/.test(t)) {
      const texto = this.formatarDitado(resto.replace(/^.*?conclus[aã]o\s*(?:[:,]|é|e)?\s*/i, '')); if (this.palavras(texto).length < 2 || !this.pareceDitado(t, '')) return false;
      const ids = this.propor([{ tipo: 'conclusao_normal', texto, modo: 'auto' }], M, c.ctx, resto); if (!ids.length) return this.diz('Doutora, isso já está na conclusão.');
      return this.encosta('Coloquei na conclusão do jeito que a senhora falou: “' + this.curto(texto, 100) + '”. ' + this.ondeFica(), 'local'); }
    const nomes = this.estDoExame(c); let est = this.estMencionada(t, nomes) || MZ.selecao(c.ctx.key);
    if (est && !nomes.includes(est)) est = null;
    if (!est) { if (nomes.length) return explicito ? this.diz('Em qual estrutura eu escrevo, Doutora? Diga, por exemplo, “escreve no fígado …”, ou “vai para a estrutura 2” e depois “escreve …”.') : false; est = 'Descrição'; }
    if (!explicito && (this.palavras(resto).length < 3 || !this.pareceDitado(t, est))) return false;
    if (explicito && !this.formatarDitado(resto)) return this.diz('O que eu escrevo, Doutora?');
    const texto = this.formatarDitado(resto);
    const ids = this.propor([{ tipo: 'livre', estrutura: est, texto }], M, c.ctx, resto); if (!ids.length) return this.diz('Doutora, isso já está no laudo.');
    MZ.selecionarEst(c.ctx.key, est);
    const a0 = r && r.acoes && r.acoes[0], f0 = a0 && a0.tipo === 'frase' && this.motor.FR[a0.id], vistos = new Set();
    const alts = [...(f0 ? [{ id: a0.id, estrutura: f0.estrutura, chave: f0.chave, texto: f0.texto, valores: a0.valores || [] }] : []), ...((r && r.sugestoes) || []), ...this.motor.sugestoes(this.motor.ranquear(this.motor.norm(resto), M, est))]
      .filter(o => !o.conclusao && o.estrutura === est && !vistos.has(o.id) && vistos.add(o.id)).slice(0, explicito ? 0 : 3);   // pediu “escreve”: fica como ela falou, sem oferecer o banco
    return this.encosta('Coloquei em ' + est + ' do jeito que a senhora falou: “' + this.curto(texto, 100) + '”. ' + this.ondeFica() + (alts.length ? ' No seu banco tem parecido: “' + this.curto(alts[0].texto, 80) + '”. Quer usar a do banco? Diga “sim”. Se não, fica como a senhora falou.' : ''), 'local',
      alts.length ? { conf: { lista: alts, i: 0, falou: resto, chave: '', modo: 'busca', substituir: ids[0] } } : {});
  }
  // sugestão criada direto (sem o motor): grava, registra, marca como vista
  proporDireto(p, c) {
    MZ.gravarPropostas(c.ctx.key, [...MZ.propostasDe(c.ctx.key), p]); this.visto[p.id] = MZ.assinatura(p);
    MZ.registrar(c.ctx.key, { acao: 'propor', id: p.id, est: p.est || 'Conclusão', tipo: p.tipo, txt: MZ.textoProp(p), descricao: MZ.descrever(p), falou: p.falou, ...this.quem() });
    if (p.est) MZ.marcarRevisada(c.ctx.key, p.est, false);
    this.set({ hist: [...this.s.hist, { tipo: 'prop', key: c.ctx.key, ids: [p.id] }].slice(-20) }); if (this.o.mudou) this.o.mudou();
  }
  // ---- mudar de lugar (Esp. §11/§12). Linhas: "mover linha 7 pra baixo", "desce a linha 7 duas vezes", "sobe a linha 3",
  // "mover linha 7 para depois da 9", "coloca a linha 7 antes da 3", "mover a linha 7 para o começo", "leva a linha 7 para o fígado",
  // "substituir linha 5 com a 8" / "troca as linhas 4 e 5" (trocam de lugar). Estruturas: "sobe a estrutura 3", "desce o fígado",
  // "mover o baço para depois do fígado", "troca as estruturas 2 e 3". Pela voz vira sugestão em amarelo; os botões ↑ ↓ entram direto.
  // Mover só muda a posição: texto, valores, sugestões e histórico vão junto. Frase para outra estrutura: pergunta antes.
  cmdMover(t0, c, resto) {
    const MOV = 'mover|move|mova|movimenta|movimentar|movimente|passa|passar|passe|leva|levar|leve|joga|jogar|jogue|coloca|colocar|coloque|poe|bota|botar|bote|muda|mudar|mude|transfere|transferir|arrasta|arrastar|manda|mandar|desloca|deslocar';
    const TROCA = 'troca|trocar|troque|substitui|substituir|substitua|inverte|inverter|inverta|permuta|permutar|alterna|alternar';
    const SOBE = 'sobe|subir|suba|levanta|levantar', DESCE = 'desce|descer|desca|abaixa|abaixar|baixa|baixar';
    const DIR = '(?:(?:pra|para|p|pro|no|na)\\s+)?(?:o\\s+|a\\s+)?';
    let t = t0.replace(/^(?:e |entao |agora |marina,? )+/, '').trim(), m;
    // "linha 7 pra baixo", "a linha 7, mover para depois da 9", "estrutura 3 sobe" → verbo na frente
    if ((m = t.match(/^(?:a\s+)?(linha|estrutura)\s+(\d{1,3}),?\s+(.+)$/))) {
      const v = m[3].match(new RegExp('^(' + MOV + '|' + TROCA + '|' + SOBE + '|' + DESCE + ')\\b\\s*(.*)$'));
      if (v) t = v[1] + ' a ' + m[1] + ' ' + m[2] + (v[2] ? ' ' + v[2] : '');
      else if (new RegExp('^' + DIR + '(baixo|cima|abaixo|acima|depois|antes|comeco|inicio|topo|fim|final)\\b').test(m[3])) t = 'mover a ' + m[1] + ' ' + m[2] + ' ' + m[3]; }
    if (!new RegExp('^(' + MOV + '|' + TROCA + '|' + SOBE + '|' + DESCE + ')\\b').test(t)) return null;
    const puro = /^(mover|move|mova|movimenta|movimentar|movimente|leva|levar|leve|transfere|transferir|arrasta|arrastar|desloca|deslocar|joga|jogar|jogue)\b/.test(t);
    const eLinha = /\blinhas?\b/.test(t), eTroca = new RegExp('^(' + TROCA + ')\\b').test(t);
    if (eTroca && !/\bde lugar\b/.test(t) && !/(?:com|pela|por|e)\s+(?:a\s+)?(?:linha\s+|estrutura\s+)?\d{1,3}(?:\s+de lugar)?$/.test(t) && !/\bestruturas?\b/.test(t) && !(eLinha && /\blinhas\b/.test(t))) {
      if (!/\s(com|e)\s/.test(t)) return null; }   // "troca a linha 5 por …" é edição de texto (fica com os outros comandos)
    if (!c) return this.diz('Doutora, abra primeiro o laudo: “abre a Maria”, por exemplo.');
    const L = c.ctx.L, NL = MZ.numerosLinhas(L), agora = new Date().toTimeString().slice(0, 5);
    const sem = x => String(x).replace(/\{c\d+\}/g, '___');
    const achar = n => { const x = MZ.linhaPorNumero(L, n); if (!x) return null; const e = L.ests.find(y => y.nome === x.est); return { ...x, e, j: e.linhas.indexOf(x.l), n }; };
    const naoTem = n => this.sugPorNumero(n, c).length ? this.diz('Doutora, a linha ' + n + ' ainda é sugestão em amarelo. Confirme primeiro (“confirmar linha ' + n + '”) e depois eu mudo de lugar.')
      : this.diz('Doutora, não tem linha ' + n + ' neste laudo.');
    const num = (e, j) => NL[L.ests.indexOf(e)][j];
    const propor = (p, msg) => { this.proporDireto({ id: 'o' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5), origem: this.o.onde, falou: resto || t0, quando: agora, ...p }, c);
      return this.encosta(this.feito() + ' ' + msg + ' ' + this.ondeFica(), 'local'); };
    const estDe = x => { x = String(x || '').replace(/^(?:a|o|as|os|da|do|das|dos|de)\s+/, '').replace(/^estruturas?\s+/, '').replace(/\s+de lugar$/, '').trim(); if (!x) return null;
      if (/^\d{1,2}$/.test(x)) return MZ.estPorNumero(L, +x); const n = this.estNoTexto(x, c, true); return n && L.ests.some(e => e.nome === n) ? n : null; };
    const outra = (x, para, modo, ref, rot) => this.diz('Doutora, a linha ' + x.n + ' é de ' + x.est + '. Levo para ' + para + (rot ? ', ' + rot : '') + '? Ela sai de ' + x.est + '.', '',
      { pend: { tipo: 'mover_outra', txt: 'Levar a linha ' + x.n + ' de ' + x.est + ' para ' + para + '?', de: x.est, alvo: x.l.t, para, nova: { t: x.l.t, c: x.l.c || [], v: { ...(x.l.v || {}) }, ...(x.l.conc ? { conc: x.l.conc } : {}) },
        aposT: modo === 'apos' ? ref : undefined, antesT: modo === 'antes' ? ref : undefined, inicio: modo === 'inicio', falou: resto || t0 } });
    const QTD = '(?:\\s+(\\d{1,2})\\s+(?:vez|vezes|posicao|posicoes|lugar|lugares|linha|linhas|casa|casas))?';
    const LN = '(?:a\\s+)?linha\\s+(\\d{1,3})';
    // ===== trocar duas linhas de lugar =====
    if (eTroca && eLinha && (m = t.match(new RegExp('^(?:' + TROCA + ')\\s+(?:de\\s+lugar\\s+)?(?:as\\s+|a\\s+)?(?:linhas?\\s+)?(\\d{1,3})\\s+(?:de\\s+lugar\\s+)?(?:com|pela|por|e)\\s+(?:a\\s+)?(?:linha\\s+)?(\\d{1,3})(?:\\s+de\\s+lugar)?$')))) {
      const x = achar(+m[1]), y = achar(+m[2]); if (!x) return naoTem(+m[1]); if (!y) return naoTem(+m[2]);
      if (x.n === y.n) return this.diz('Doutora, é a mesma linha.');
      if (x.est !== y.est) return this.diz('Doutora, a linha ' + x.n + ' é de ' + x.est + ' e a ' + y.n + ' é de ' + y.est + '. Só troco de lugar dentro da mesma estrutura. Para levar uma frase para outra estrutura, diga “mover a linha ' + x.n + ' para ' + y.est.toLowerCase() + '”.');
      return propor({ tipo: 'trocar_pos', est: x.est, alvo: x.l.t, com: y.l.t, comTxt: sem(MZ.preencher(y.l)), desc: 'Trocar de lugar as linhas ' + x.n + ' e ' + y.n + ':' }, 'As linhas ' + x.n + ' e ' + y.n + ', de ' + x.est + ', trocam de lugar.'); }
    // ===== linha para cima / para baixo =====
    if (eLinha && ((m = t.match(new RegExp('^(' + SOBE + '|' + DESCE + ')\\s+' + LN + QTD + '$'))) || (m = t.match(new RegExp('^(?:' + MOV + ')\\s+' + LN + QTD + '\\s+' + DIR + '(baixo|cima|abaixo|acima)' + QTD + '$'))) || (m = t.match(new RegExp('^(?:' + MOV + ')\\s+' + DIR + '(baixo|cima)\\s+' + LN + QTD + '$'))))) {
      let dir, n, q;
      if (new RegExp('^(' + SOBE + '|' + DESCE + ')$').test(m[1])) { dir = new RegExp('^(' + SOBE + ')$').test(m[1]) ? -1 : 1; n = +m[2]; q = +(m[3] || 1); }
      else if (/^\d/.test(m[1])) { n = +m[1]; dir = /^(cima|acima)$/.test(m[3]) ? -1 : 1; q = +(m[2] || m[4] || 1); }
      else { dir = m[1] === 'cima' ? -1 : 1; n = +m[2]; q = +(m[3] || 1); }
      const x = achar(n); if (!x) return naoTem(n);
      return this.andarPorVoz(c, 'mover', x.est, x.l.t, dir * q, 'a linha ' + n, x.est, propor); }
    // ===== linha antes / depois / no lugar de outra =====
    if (eLinha && (m = t.match(new RegExp('^(?:' + MOV + ')\\s+' + LN + '\\s+' + DIR + '(depois|apos|abaixo|embaixo|debaixo|antes|acima|em cima|lugar|no lugar)\\s+(?:da|de|do)\\s+(?:linha\\s+)?(\\d{1,3})$')))) {
      const x = achar(+m[1]), y = achar(+m[3]); if (!x) return naoTem(+m[1]); if (!y) return naoTem(+m[3]);
      if (x.n === y.n) return this.diz('Doutora, é a mesma linha.');
      let modo = /^(depois|apos|abaixo|embaixo|debaixo)$/.test(m[2]) ? 'apos' : /lugar/.test(m[2]) ? (y.j > x.j ? 'apos' : 'antes') : 'antes';
      if (x.est !== y.est) return outra(x, y.est, /lugar/.test(m[2]) ? 'antes' : modo, y.l.t, (modo === 'apos' ? 'depois' : 'antes') + ' da linha ' + y.n);
      if ((modo === 'apos' && y.j === x.j - 1) || (modo === 'antes' && y.j === x.j + 1)) return this.diz('Doutora, a linha ' + x.n + ' já está ' + (modo === 'apos' ? 'logo depois' : 'logo antes') + ' da linha ' + y.n + '.');
      return propor({ tipo: 'mover', est: x.est, alvo: x.l.t, modo, ref: y.l.t, desc: 'Linha ' + x.n + ' vai para ' + (modo === 'apos' ? 'depois' : 'antes') + ' da linha ' + y.n + ':' },
        'A linha ' + x.n + ' vai para ' + (modo === 'apos' ? 'depois' : 'antes') + ' da linha ' + y.n + ', em ' + x.est + '.'); }
    // ===== linha para o começo / fim (da estrutura dela ou de outra) =====
    if (eLinha && (m = t.match(new RegExp('^(?:' + MOV + ')\\s+' + LN + '\\s+' + DIR + '(comeco|inicio|topo|primeira posicao|primeiro lugar|primeira linha|fim|final|ultima posicao|ultimo lugar|ultima linha)(?:\\s+(?:d[oa]s?|de|em|n[oa])\\s+(.+))?$')))) {
      const x = achar(+m[1]); if (!x) return naoTem(+m[1]);
      const ini = /^(comeco|inicio|topo|primeir)/.test(m[2]), dest = m[3] ? estDe(m[3]) : x.est;
      if (!dest) return this.diz('Doutora, não achei a estrutura ' + m[3] + ' neste laudo.');
      if (dest !== x.est) { const de = L.ests.find(e => e.nome === dest); return outra(x, dest, ini ? (de.linhas.length ? 'antes' : 'inicio') : 'fim', ini && de.linhas.length ? de.linhas[0].t : null, ini ? 'no começo' : 'no fim'); }
      if ((ini && x.j === 0) || (!ini && x.j === x.e.linhas.length - 1)) return this.diz('Doutora, a linha ' + x.n + ' já é a ' + (ini ? 'primeira' : 'última') + ' de ' + x.est + '.');
      return propor({ tipo: 'mover', est: x.est, alvo: x.l.t, modo: ini ? 'inicio' : 'fim', desc: 'Linha ' + x.n + ' vai para o ' + (ini ? 'começo' : 'fim') + ' de ' + x.est + ':' }, 'A linha ' + x.n + ' vai para o ' + (ini ? 'começo' : 'fim') + ' de ' + x.est + '.'); }
    // ===== linha para outra estrutura: "mover a linha 7 para o fígado" =====
    if (eLinha && (m = t.match(new RegExp('^(?:' + MOV + ')\\s+' + LN + '\\s+(?:pra|para|pro|p|no|na|em|dentro d[oa])\\s+(.+)$')))) {
      if (!puro) return null; const x = achar(+m[1]); if (!x) return naoTem(+m[1]); const dest = estDe(m[2]);
      const tk = this.motor.tokens(m[2].replace(/^(?:a|o|as|os)\s+/, '').replace(/^estrutura\s+/, '')), nomeTk = dest ? [...this.motor.tokens(dest), ...(this.motor.ESTR_ALIAS[dest] || []).map(w => this.motor.raiz(w))] : [];
      if (dest && !/^\d/.test(m[2].trim()) && !tk.every(w => nomeTk.includes(w))) return null;
      if (!dest) return this.diz('Doutora, para onde vai a linha ' + x.n + '? Pode dizer “pra baixo”, “pra cima”, “depois da linha 9” ou o nome da estrutura.');
      if (dest === x.est) return this.diz('Doutora, a linha ' + x.n + ' já está em ' + x.est + '. Diga “pra cima”, “pra baixo” ou “depois da linha …”.');
      return outra(x, dest, 'fim', null, 'no fim'); }
    if (eLinha) return eTroca || !puro ? null : this.diz('Doutora, não entendi para onde vai a linha. Pode dizer: “mover linha 7 pra baixo”, “sobe a linha 7”, “mover linha 7 para depois da 9” ou “trocar a linha 5 com a 8”.');
    // ===== estruturas =====
    const idx = nome => L.ests.findIndex(e => e.nome === nome);
    if (eTroca && (m = t.match(new RegExp('^(?:' + TROCA + ')\\s+(?:de\\s+lugar\\s+)?(?:as\\s+|a\\s+|o\\s+|os\\s+)?(?:estruturas?\\s+)?(.+?)\\s+(?:com|e|pela|pelo)\\s+(?:a\\s+|o\\s+)?(?:estrutura\\s+)?(.+?)(?:\\s+de\\s+lugar)?$')))) {
      const a = estDe(m[1]), b = estDe(m[2]); if (!a || !b) return /\bestruturas?\b|\bde lugar\b/.test(t) ? this.diz('Doutora, não achei ' + (!a ? m[1] : m[2]) + ' entre as estruturas do laudo.') : null;
      if (a === b) return this.diz('Doutora, é a mesma estrutura.');
      return propor({ tipo: 'trocar_estruturas', est: a, com: b, desc: a + ' e ' + b + ' trocam de lugar' }, a + ' e ' + b + ' trocam de lugar. Cada uma leva todas as linhas dela.'); }
    if (eTroca) return null;
    let a = null, dir = 0, q = 1;
    if ((m = t.match(new RegExp('^(' + SOBE + '|' + DESCE + ')\\s+(.+?)' + QTD + '$')))) { a = estDe(m[2]); dir = new RegExp('^(' + SOBE + ')$').test(m[1]) ? -1 : 1; q = +(m[3] || 1); if (!a) return /\bestrutura\b/.test(t) ? this.diz('Doutora, não achei a estrutura ' + m[2] + ' neste laudo.') : null; }
    else if ((m = t.match(new RegExp('^(?:' + MOV + ')\\s+(.+?)' + QTD + '\\s+' + DIR + '(baixo|cima|abaixo|acima)' + QTD + '$')))) { a = estDe(m[1]); dir = /cima/.test(m[3]) ? -1 : 1; q = +(m[2] || m[4] || 1); if (!a) return /\bestrutura\b/.test(t) ? this.diz('Doutora, não achei a estrutura ' + m[1] + ' neste laudo.') : null; }
    if (a) return this.andarPorVoz(c, 'mover_estrutura', null, a, dir * q, a, 'o laudo', propor);
    if ((m = t.match(new RegExp('^(?:' + MOV + ')\\s+(.+?)\\s+' + DIR + '(depois|apos|abaixo|embaixo|debaixo|antes|acima|em cima)\\s+(?:d[aeo]s?)\\s+(.+)$')))) {
      const x = estDe(m[1]), y = estDe(m[3]); if (!x || !y) return /\bestrutura\b/.test(t) ? this.diz('Doutora, não achei ' + (!x ? m[1] : m[3]) + ' entre as estruturas do laudo.') : null;
      if (x === y) return this.diz('Doutora, é a mesma estrutura.'); const modo = /^(antes|acima|em cima)$/.test(m[2]) ? 'antes' : 'apos', i = idx(x), j = idx(y);
      if ((modo === 'apos' && j === i - 1) || (modo === 'antes' && j === i + 1)) return this.diz('Doutora, ' + x + ' já está logo ' + (modo === 'apos' ? 'depois' : 'antes') + ' de ' + y + '.');
      return propor({ tipo: 'mover_estrutura', est: x, modo, ref: y, desc: x + ' vai para ' + (modo === 'apos' ? 'depois' : 'antes') + ' de ' + y }, x + ' vai para ' + (modo === 'apos' ? 'depois' : 'antes') + ' de ' + y + ', com todas as linhas.'); }
    if ((m = t.match(new RegExp('^(?:' + MOV + ')\\s+(.+?)\\s+' + DIR + '(comeco|inicio|topo|primeira posicao|primeiro lugar|fim|final|ultima posicao|ultimo lugar)(?:\\s+do laudo)?$')))) {
      const x = estDe(m[1]); if (!x) return /\bestrutura\b/.test(t) ? this.diz('Doutora, não achei a estrutura ' + m[1] + ' neste laudo.') : null;
      const ini = /^(comeco|inicio|topo|primeir)/.test(m[2]), i = idx(x); if ((ini && i === 0) || (!ini && i === L.ests.length - 1)) return this.diz('Doutora, ' + x + ' já é a ' + (ini ? 'primeira' : 'última') + ' estrutura do laudo.');
      return propor({ tipo: 'mover_estrutura', est: x, modo: ini ? 'inicio' : 'fim', desc: x + ' vai para o ' + (ini ? 'começo' : 'fim') + ' do laudo' }, x + ' vai para o ' + (ini ? 'começo' : 'fim') + ' do laudo, com todas as linhas.'); }
    return /\bestrutura\b/.test(t) ? this.diz('Doutora, não entendi para onde vai a estrutura. Pode dizer: “sobe a estrutura 3”, “desce o fígado”, “mover o baço para depois do fígado” ou “trocar as estruturas 2 e 3”.') : null;
  }
  linhaCmd(acao, n, novo, c) {
    // os números são os do laudo confirmado (o que aparece numerado na tela); sugestões têm o número no cartão
    const x = MZ.linhaPorNumero(c.ctx.L, n), tot = MZ.numerosLinhas(c.ctx.L).reduce((s, l) => s + l.length, 0);
    if (!x) {   // linha que ainda é sugestão (cartão amarelo com o número)
      const sp = this.sugPorNumero(n, c);
      if (sp.length) {
        if (acao === 'ler') return this.encosta('Linha ' + n + ', ainda em amarelo: ' + sp.map(p => MZ.descrever(p).replace(/:$/, '') + (p.tipo === 'incluir_estrutura' && !p.nova ? '' : ': “' + this.curto(MZ.textoProp(p), 200) + '”')).join('; ') + '.', 'local');
        if (acao === 'tirar') return this.executarDecisao('rejeitar', sp, c);
        if (acao === 'trocar' && novo) { this.editarProposta(c.ctx.key, sp[0].id, this.formatarDitado(novo)); if (this.o.mudou) this.o.mudou(); return this.diz('Pronto, Doutora. Editei a linha ' + n + ': “' + this.curto(this.formatarDitado(novo), 90) + '”. Continua em amarelo até a senhora confirmar.'); }
        return this.diz('Doutora, a linha ' + n + ' ainda é sugestão em amarelo. Confirme primeiro (“confirmar linha ' + n + '”) e depois eu escrevo depois dela.'); }
      return this.diz('Doutora, não tem linha ' + n + '. O laudo tem ' + tot + ' linhas' + (MZ.propostasDe(c.ctx.key).length ? ' e as sugestões em amarelo têm o número no cartão.' : '.')); }
    const txt = MZ.preencher(x.l); MZ.selecionarEst(c.ctx.key, x.est);
    if (acao === 'ler') return this.encosta('Linha ' + n + ', em ' + x.est + ': “' + txt + '”.', 'local');
    const quando = new Date().toTimeString().slice(0, 5), base = { origem: this.o.onde, falou: 'linha ' + n + (novo ? ': ' + novo : ''), quando };
    if (acao === 'apos') { const nova = this.formatarDitado(novo); if (!nova) return this.diz('Doutora, o que eu escrevo depois da linha ' + n + '?');
      this.proporDireto({ id: 'l' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5), tipo: 'incluir', est: x.est, aposT: x.l.t, nova: { t: nova, c: [], v: {} }, novaDaDra: true, ...base }, c);
      return this.encosta(this.feito() + ' Depois da linha ' + n + ', em ' + x.est + ': “' + this.curto(nova, 90) + '”. ' + this.ondeFica(), 'local'); }
    const M = MZ.laudoParaMotor(c.Lb, c.ctx.exame);
    if (acao === 'tirar') { const ids = this.propor([{ tipo: 'remover_linha', estrutura: x.est, texto: x.l.t }], M, c.ctx, base.falou); if (!ids.length) return this.diz('Doutora, não consegui tirar a linha ' + n + '.');
      return this.encosta(this.feito() + ' Pedi para tirar a linha ' + n + ', de ' + x.est + ': “' + this.curto(txt, 80) + '”. ' + this.ondeFica(), 'local'); }
    const nova = this.formatarDitado(novo); if (!nova) return this.diz('Doutora, por qual texto eu troco a linha ' + n + '?');
    this.proporDireto({ id: 'l' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5), tipo: 'trocar', est: x.est, alvo: x.l.t, nova: { t: nova, c: [], v: {} }, novaDaDra: true, ...base }, c);
    return this.encosta(this.feito() + ' Linha ' + n + ', em ' + x.est + ', passa a ser: “' + this.curto(nova, 90) + '”. ' + this.ondeFica(), 'local');
  }
  revisarTodas(c) {
    const pend = new Set(MZ.propostasDe(c.ctx.key).map(p => p.est)), ok = [], fica = [];
    c.Lb.ests.forEach(e => { if (pend.has(e.nome)) fica.push(e.nome); else if (!MZ.revisadas(c.ctx.key)[e.nome]) { MZ.marcarRevisada(c.ctx.key, e.nome, true); MZ.registrar(c.ctx.key, { acao: 'revisar', est: e.nome, txt: 'Estrutura revisada', ...this.quem() }); ok.push(e.nome); } });
    if (this.o.mudou) this.o.mudou();
    return this.encosta((ok.length ? 'Marquei como revisadas: ' + ok.join(', ') + '.' : 'Nada novo para marcar.') + (fica.length ? ' Ficaram de fora, porque têm sugestão esperando: ' + fica.join(', ') + '.' : ' Todas as estruturas estão revisadas.'), 'local');
  }
  // §17 "confirmar laudo": pergunta antes; a confirmação é da Doutora (o "sim" dela)
  pedirConfirmarLaudo(c) {
    const n = MZ.propostasDe(c.ctx.key).length;
    if (n) { const mapa = MZ.numerosSugestoes(c.ctx.L, MZ.propostasDe(c.ctx.key)), esp = Object.values(mapa).sort((a, b) => a - b); return this.diz('Doutora, antes de confirmar o laudo, decida ' + (n === 1 ? 'a sugestão amarela, linha ' + esp[0] : 'as ' + n + ' sugestões amarelas, linhas ' + esp.join(', ')) + '. Pode dizer “confirmar linha ' + esp[0] + '” ou “rejeitar linha ' + esp[0] + '”.'); }
    if (this.exameConfirmado(c.ctx.key)) return this.diz('Doutora, o laudo de ' + c.ctx.rotulo + ' já está confirmado. Se quiser, diga “imprimir o laudo”.');
    const rev = MZ.revisadas(c.ctx.key), nr = c.Lb.ests.filter(e => rev[e.nome]).length, tot = c.Lb.ests.length;
    return this.diz('Doutora, confirmo o laudo de ' + c.ctx.rotulo + '?' + (nr < tot ? ' ' + nr + ' de ' + tot + ' estruturas foram marcadas como revisadas.' : '') + ' Depois disso a impressão fica liberada.', '', { pend: { tipo: 'confirmar_exame' } });
  }
  // §19 imprimir por voz: só depois de confirmado; pergunta a impressora; nunca diz "impresso"
  pedirImpressao(c, falada) {
    if (!this.exameConfirmado(c.ctx.key)) return this.diz('Doutora, o laudo só pode ser impresso depois de confirmado. Quer confirmar? Diga “confirmar laudo”.');
    let i = 0; if (falada) { const f = this.motor.norm(falada); const j = MZ.IMPRESSORAS.findIndex(n => this.motor.norm(n).split(' ').some(w => w.length > 3 && f.includes(w) && !/impressora/.test(w))); if (j >= 0) i = j; }
    return this.diz('Imprimo o laudo de ' + c.ctx.rotulo + ' na ' + MZ.IMPRESSORAS[i] + '?', '', { pend: { tipo: 'imprimir', impressora: i } });
  }
  // imprimir neste aparelho ou salvar PDF: a folha A4 com o mesmo modelo do PC (no app: o PDF do PdfLaudo, baixado do servidor)
  saidaCelular(c, modo) {
    if (!this.exameConfirmado(c.ctx.key)) return this.diz('Doutora, o laudo só pode ser impresso depois de confirmado. Quer confirmar? Diga “confirmar laudo”.');
    this.set({ folhaCel: modo }); if (modo === 'imprimir') setTimeout(() => { try { window.print(); } catch (e) {} }, 400);
    return this.encosta(modo === 'pdf' ? 'Abri o PDF do laudo de ' + c.ctx.rotulo + ', Doutora. Toque em “Salvar PDF” para guardar ou mandar.' : 'Abri o laudo de ' + c.ctx.rotulo + ' para imprimir neste aparelho, Doutora. Escolha a impressora na janela do celular.', 'local');
  }
  // "Imprimir no PC": o laudo fica na fila de impressão do PC; qualquer pessoa com acesso no PC imprime (ou tira da fila)
  mandarParaPC(c) {
    if (!this.exameConfirmado(c.ctx.key)) return this.diz('Doutora, o laudo só pode ser impresso depois de confirmado. Quer confirmar? Diga “confirmar laudo”.');
    const f = MZ.filaImpressao(); if (f.some(x => x.key === c.ctx.key)) return this.diz('Doutora, o laudo de ' + c.ctx.rotulo + ' já está na fila de impressão do PC.');
    MZ.gravar('econ.impressao.fila', [...f, { key: c.ctx.key, rotulo: c.ctx.rotulo, quando: new Date().toTimeString().slice(0, 5), de: this.o.onde }]);
    MZ.registrar(c.ctx.key, { acao: 'fila_impressao', est: 'Laudo', txt: 'Na fila de impressão do PC', ...this.quem() }); this.set({}); if (this.o.mudou) this.o.mudou();
    return this.encosta('Pronto, Doutora. O laudo de ' + c.ctx.rotulo + ' ficou na fila de impressão do PC. Quem estiver no PC imprime.', 'local');
  }
  tirarDaFila(key, porque) { MZ.gravar('econ.impressao.fila', MZ.filaImpressao().filter(x => x.key !== key)); if (porque) MZ.registrar(key, { acao: 'fila_impressao', est: 'Laudo', txt: porque, ...this.quem() }); this.set({}); if (this.o.mudou) this.o.mudou(); }
  // no PC: imprimir um laudo da fila (a impressão de verdade é a mesma do botão Imprimir da tela Laudos)
  imprimirDaFila(x) {
    if (this.o.imprimir) this.o.imprimir(x.key, 0);
    else MZ.registrar(x.key, { acao: 'imprimir', est: 'Laudo', txt: 'Enviado à ' + MZ.IMPRESSORAS[0] + ' (fila do PC)', ...this.quem() });
    this.tirarDaFila(x.key); this.diz('Mandei o laudo de ' + x.rotulo + ' para a ' + MZ.IMPRESSORAS[0] + '. Confira a folha.');
  }
  imprimirAgora(c, i) {
    const imp = MZ.IMPRESSORAS[i || 0];
    if (this.o.imprimir) { this.o.imprimir(c.ctx.key, i || 0); return this.encosta('Envio para a ' + imp + ' solicitado, Doutora. Aviso quando o documento for enviado à impressora.', 'local'); }
    MZ.pedirAoPC({ key: c.ctx.key, acao: 'imprimir', ids: [], impressora: i || 0, quem: this.quem() });
    return this.encosta('Pedi ao PC para mandar o laudo para a ' + imp + ', Doutora. A impressora não avisa quando termina: confira a folha.', 'local');
  }
  // botões do corpo do laudo (pedido de 07/12): a própria Doutora mexe, sem falar com a Marina.
  // Entra direto no laudo (é ação dela), fica no histórico como "clique" e pode ser desfeito/restaurado.
  editarManual(ed, valor) {
    const c = this.ctxLaudo(); if (!c) return;
    const quando = new Date().toTimeString().slice(0, 5), id = 'm' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5);
    const base = { id, origem: this.o.onde, falou: '(botão)', quando, novaDaDra: !(valor && typeof valor === 'object') }, txt = valor && typeof valor === 'object' ? valor.t : this.formatarDitado(valor || ''), nova = valor && typeof valor === 'object' ? valor : { t: txt, c: [], v: {} };
    let p = null;
    if (ed.tipo === 'tirar') p = { ...base, tipo: 'tirar', est: ed.est, alvo: ed.alvoT };
    else if (!txt) return this.set({ ed: null });
    else if ((ed.tipo === 'conc_editar' && txt === (c.Lb.conclusao || '').trim()) || (ed.tipo === 'editar' && typeof valor === 'string' && valor.trim() === MZ.preencher((c.Lb.ests.find(e => e.nome === ed.est) || { linhas: [] }).linhas.find(l => l.t === ed.alvoT) || { t: '' }).trim())) return this.set({ ed: null, edVal: '', edQ: '' });   // nada mudou
    else if (ed.tipo === 'conc_editar' || ed.tipo === 'conc_add') p = { ...base, tipo: 'conclusao', modo: ed.tipo === 'conc_editar' ? 'trocar' : undefined, nova };
    else if (ed.tipo === 'estrutura') { const nome = txt.replace(/\.$/, ''); if (c.Lb.ests.some(e => e.nome.toLowerCase() === nome.toLowerCase())) return this.set({ ed: null }); p = { ...base, tipo: 'incluir_estrutura', est: nome, estNova: true, pos: ed.depoisDe || undefined }; }
    else if (ed.tipo === 'editar') p = { ...base, tipo: 'trocar', est: ed.est, alvo: ed.alvoT, nova };
    else p = { ...base, tipo: 'incluir', est: ed.est, aposT: ed.tipo === 'linha_apos' ? ed.alvoT : undefined, nova };
    const quem = { onde: this.o.onde, origem: 'manual' };
    MZ.gravarPropostas(c.ctx.key, [...MZ.propostasDe(c.ctx.key), p]);
    MZ.registrar(c.ctx.key, { acao: 'propor', id, est: p.est || 'Conclusão', tipo: p.tipo, txt: MZ.textoProp(p), descricao: MZ.descrever(p), ...quem });
    this.aplicarJa(c.ctx.key, p, quem);
    this.set({ ed: null, edVal: '', edQ: '', hist: [...this.s.hist, { tipo: 'manual', key: c.ctx.key, id, est: p.est || 'Conclusão' }].slice(-20) }); if (this.o.mudou) this.o.mudou();
  }
  // nova posição de uma linha (tipo 'mover', est) ou estrutura ('mover_estrutura') andando "delta" casas a partir de onde ela
  // está AGORA (laudo confirmado + mudanças de lugar ainda em amarelo do mesmo item). Para na ponta. Devolve a proposta
  // (relativa a outro item, nunca número) e as sugestões antigas de lugar desse item, que ela substitui.
  posicaoNova(c, tipo, est, alvo, delta) {
    const L = c.ctx.L, linha = tipo === 'mover', ehDele = p => linha ? (p.est === est && p.alvo === alvo && (p.tipo === 'mover' || p.tipo === 'trocar_pos')) : (p.est === alvo && MZ.DE_ESTRUTURAS.includes(p.tipo));
    const velhas = MZ.propostasDe(c.ctx.key).filter(ehDele); let Lc = L; for (const p of velhas) Lc = MZ.aplicar(Lc, p);
    const lista = linha ? ((Lc.ests.find(e => e.nome === est) || { linhas: [] }).linhas.map(l => l.t)) : Lc.ests.map(e => e.nome), base = linha ? ((L.ests.find(e => e.nome === est) || { linhas: [] }).linhas.map(l => l.t)) : L.ests.map(e => e.nome);
    const k0 = lista.indexOf(alvo); if (k0 < 0) return null; const k = Math.max(0, Math.min(lista.length - 1, k0 + delta)), sem = base.filter(x => x !== alvo);
    // destino final em relação à ordem confirmada: na posição k da lista sem o item
    const destino = k === 0 ? { modo: 'inicio' } : { modo: 'apos', ref: lista.filter(x => x !== alvo)[k - 1] };
    if (destino.ref && !sem.includes(destino.ref)) return null;
    const volta = base.indexOf(alvo) === k;   // voltou ao lugar de antes: só retira as amarelas
    return { k0, k, limite: k === k0, volta, velhas, total: lista.length, p: { tipo, est: linha ? est : alvo, ...(linha ? { alvo } : {}), ...destino } };
  }
  // "desce a linha 2" (de novo): anda a partir de onde está agora, junta com a sugestão anterior e para na ponta
  andarPorVoz(c, tipo, est, alvo, delta, nome, onde, propor) {
    const r = this.posicaoNova(c, tipo, est, alvo, delta), Nome = nome.charAt(0).toUpperCase() + nome.slice(1), linha = tipo === 'mover';
    if (!r) return this.diz('Doutora, não consegui mudar ' + nome + ' de lugar.');
    if (r.limite) return this.diz('Doutora, ' + nome + ' já é ' + (linha ? 'a ' : 'a ') + (delta < 0 ? 'primeira' : 'última') + (linha ? ' de ' + onde + '.' : ' estrutura do laudo.') + (linha ? ' Para levar a outra estrutura, diga “mover ' + nome + ' para …” e o nome da estrutura.' : ''));
    this.tirarVelhas(c, r.velhas, 'Juntou com o novo pedido de mudar de lugar');
    if (r.volta) { this.set({}); if (this.o.mudou) this.o.mudou(); return this.diz('Pronto, Doutora. ' + Nome + ' volta ao lugar de antes; tirei a sugestão de mudar de lugar.'); }
    const ponta = r.k === r.total - 1 ? ' (a última)' : r.k === 0 ? ' (a primeira)' : '';
    return propor({ ...r.p, desc: Nome + ' vai para a posição ' + (r.k + 1) + ' de ' + r.total + (linha ? ' em ' + onde : ' no laudo') + ponta + (linha ? ':' : '') },
      Nome + (delta < 0 ? ' sobe' : ' desce') + ' para a posição ' + (r.k + 1) + ' de ' + r.total + (linha ? ', em ' + onde : ' no laudo, com todas as linhas') + ponta + '.'); }
  tirarVelhas(c, velhas, porque) { if (!velhas.length) return; const ids = velhas.map(p => p.id); MZ.gravarPropostas(c.ctx.key, MZ.propostasDe(c.ctx.key).filter(p => !ids.includes(p.id)));
    velhas.forEach(p => MZ.registrar(c.ctx.key, { acao: 'desfazer', id: p.id, est: p.est, tipo: p.tipo, txt: porque, ...this.quem() })); }
  // ↑ ↓ da Doutora: mudança de lugar entra direto (é ação dela), fica no histórico e "desfaz" volta a ordem
  // botão: anda uma casa a partir de onde está; na ponta não faz nada. Sugestões amarelas de lugar do mesmo item saem (a Doutora decidiu).
  moverBotao(c, tipo, est, alvo, delta, desc) { const r = this.posicaoNova(c, tipo, est, alvo, delta); if (!r || r.limite) return;
    this.tirarVelhas(c, r.velhas, 'A Doutora mudou de lugar pelo botão'); const L = c.ctx.L, lst = tipo === 'mover' ? (L.ests.find(e => e.nome === est) || { linhas: [] }).linhas.map(l => l.t) : L.ests.map(e => e.nome);
    if (lst.indexOf(alvo) === r.k) { this.set({}); if (this.o.mudou) this.o.mudou(); return; }
    this.moverManual({ ...r.p, desc }); }
  moverManual(p0) {
    const c = this.ctxLaudo(); if (!c) return;
    const id = 'm' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5), p = { id, origem: this.o.onde, falou: '(botão)', quando: new Date().toTimeString().slice(0, 5), ...p0 }, quem = { onde: this.o.onde, origem: 'manual' };
    MZ.gravarPropostas(c.ctx.key, [...MZ.propostasDe(c.ctx.key), p]);
    MZ.registrar(c.ctx.key, { acao: 'propor', id, est: p.est, tipo: p.tipo, txt: MZ.textoProp(p), descricao: MZ.descrever(p), ...quem });
    this.aplicarJa(c.ctx.key, p, quem);
    this.set({ hist: [...this.s.hist, { tipo: 'manual', key: c.ctx.key, id, est: p.est }].slice(-20) }); if (this.o.mudou) this.o.mudou();
  }
  // ação da própria Doutora (botão ou "desfaz" do botão): entra direto, sem cartão amarelo
  aplicarJa(key, p, quem) {
    if (this.o.decidir) this.o.decidir('confirmar', [p.id], quem, { [p.id]: MZ.assinatura(p) });
    else if (this.o.dados && this.o.dados.MOD) { MZ.decidirGuardado(key, this.o.dados.MOD, 'confirmar', [p.id], quem, { [p.id]: MZ.assinatura(p) }); this.set({}); }
    else MZ.pedirAoPC({ key, acao: 'confirmar', ids: [p.id], vistos: { [p.id]: MZ.assinatura(p) }, quem });
  }
  // pesquisa manual no banco da Dra. (igual à tela Laudos: frases da estrutura — todas se a busca está vazia —
  // e conclusões do exame, a partir de 2 letras). Escolher entra direto, com os campos de valor da frase.
  buscaManual(ctx) {
    const ed = this.s.ed; if (!ed || ed.tipo === 'estrutura') return [];
    const norm = x => (x || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase(), q = norm(this.s.edQ || '').trim();
    const sem = t => t.replace(/\{c\d+\}/g, '___');
    if (ed.tipo === 'conc_editar' || ed.tipo === 'conc_add') {
      if (q.length < 2) return [];
      return this.motor.CO.filter(c => (!c.exame || c.exame === ctx.exame) && norm(c.texto).includes(q)).slice(0, 12)
        .map(c => ({ rot: '', txt: sem(c.texto), temConc: false, conc: '', usar: () => this.usarDoBanco({ t: c.texto, c: c.campos || [], v: this.padroes(c.campos) }) }));
    }
    return this.motor.FR.filter(f => f.estrutura === ed.est && !f.doModelo && (!q || norm(f.chave + ' ' + f.texto).includes(q))).slice(0, 60)
      .map(f => ({ rot: f.chave ? f.chave + ' –' : '', txt: sem(f.texto), temConc: !!f.conc, conc: f.conc || '', usar: () => this.usarDoBanco({ t: f.texto, c: f.campos || [], v: this.padroes(f.campos), conc: f.conc || null }) }));
  }
  padroes(campos) { return Object.fromEntries((campos || []).filter(z => z.tipo === 'escolha').map(z => [z.chave, z.padrao || (z.opcoes || [])[0]])); }
  usarDoBanco(nova) {
    const ed = this.s.ed; if (!ed) return;
    if (ed.tipo === 'conc_editar') { const atual = (this.s.edVal || '').trim(), normal = /limites da normalidade|ecograficamente norma/i.test(atual);
      return this.set({ edVal: (!atual || normal ? '' : atual + ' ') + nova.t.replace(/\{c\d+\}/g, '___'), edQ: '' }); }   // na edição, junta ao texto (como no PC)
    this.editarManual(ed, nova);
  }
  exameConfirmado(key) { const h = MZ.historico(key); for (let i = h.length - 1; i >= 0; i--) { if (h[i].acao === 'finalizar') return h[i]; if (['propor', 'confirmar', 'restaurar', 'editar', 'reabrir'].includes(h[i].acao)) return null; } return null; }
  // §17/§18 confirmar o exame pelo celular: ação explícita da Doutora (toque); quem guarda o laudo confirma
  confirmarExame() {
    const c = this.ctxLaudo(); if (!c) return this.diz('Doutora, não tem laudo aberto agora.');
    const n = MZ.propostasDe(c.ctx.key).length;
    if (n) return this.diz('Doutora, antes de confirmar o exame, decida ' + (n === 1 ? 'a sugestão amarela' : 'as ' + n + ' sugestões amarelas') + '.');
    if (this.o.finalizarExame) { this.o.finalizarExame(c.ctx.key, this.quem()); if (this.o.mudou) this.o.mudou(); return this.encosta('Laudo de ' + c.ctx.rotulo + ' confirmado pela senhora, Doutora. Se quiser, diga “imprimir o laudo”.', 'local'); }
    if (this.o.dados && this.o.dados.MOD) { MZ.registrar(c.ctx.key, { acao: 'finalizar', est: 'Laudo', txt: 'Laudo confirmado pela Doutora', ...this.quem() }); this.set({}); if (this.o.mudou) this.o.mudou();
      return this.encosta('Laudo de ' + c.ctx.rotulo + ' confirmado, Doutora. Já pode imprimir.', 'local'); }
    MZ.pedirAoPC({ key: c.ctx.key, acao: 'finalizar', ids: [], quem: this.quem() }); if (this.o.mudou) this.o.mudou();
    return this.encosta('Pronto, Doutora. Mandei para o PC confirmar o exame de ' + c.ctx.rotulo + '. A impressão fica liberada lá.', 'local');
  }
  dadosLaudo() {
    const c = this.ctxLaudo(), vazio = { tem: false, ests: [], novas: [], propsConc: [], conc: '', rotulo: '', pendTxt: '', revTxt: '' };
    if (!c) return vazio;
    const ctx = c.ctx, L = ctx.L, props = MZ.propostasDe(ctx.key), rev = MZ.revisadas(ctx.key), sel = MZ.selecao(ctx.key), NL = MZ.numerosLinhas(L), ed = this.s.ed;
    const usadas = new Set(), item = p => { usadas.add(p.id); return this.itemProp(p, ctx); };
    // a Doutora acompanha: o que acabou de entrar no laudo fica verde por alguns segundos
    const agora = Date.now(), recentes = MZ.historico(ctx.key).filter(h => h.acao === 'confirmar' && agora - (h.ts || 0) < 12000);
    if (recentes.length && !this.tVerde) this.tVerde = setTimeout(() => { this.tVerde = null; this.set({}); if (this.o.mudou) this.o.mudou(); }, 12500);
    const nomesL = new Set(L.ests.map(e => e.nome));
    // mudanças de lugar ainda em amarelo: a linha/estrutura já aparece no lugar novo, com um selo pequeno (sem cartão repetindo o texto)
    const MOVS = ['mover', 'trocar_pos', ...MZ.DE_ESTRUTURAS], movs = props.filter(p => MOVS.includes(p.tipo)); let Lv = L; for (const p of movs) Lv = MZ.aplicar(Lv, p);
    const numL = {}, numE = {}; L.ests.forEach((e, k) => { numE[e.nome] = k + 1; e.linhas.forEach((l, j) => { numL[e.nome + '\u0001' + l.t] = NL[k][j]; }); });
    const decidirMov = (acao, ps) => () => { this.origemAtual = 'manual'; ps.forEach(x => { this.visto[x.id] = MZ.assinatura(x); }); this.executarDecisao(acao, ps, c); };
    const ests = Lv.ests.map((e, k) => {
      const pe = props.filter(p => p.est === e.nome && !MOVS.includes(p.tipo)), mvE = movs.filter(p => MZ.DE_ESTRUTURAS.includes(p.tipo) && (p.est === e.nome || p.com === e.nome));
      const linhas = e.linhas.map((l, j) => { const pl = pe.filter(p => (p.alvo === l.t && ['trocar', 'tirar'].includes(p.tipo)) || (p.tipo === 'incluir' && p.aposT === l.t));
        const muda = pl.some(p => p.alvo === l.t && (p.tipo === 'trocar' || p.tipo === 'tirar')), mvL = movs.filter(p => p.est === e.nome && (p.alvo === l.t || p.com === l.t) && (p.tipo === 'mover' || p.tipo === 'trocar_pos')), anda = mvL.length > 0, novo = recentes.some(h => h.est === e.nome && h.txt === MZ.preencher(l));
        // campos de valor como na tela Laudos do PC (caixa laranja com "—"): a Doutora digita e entra direto (Enter ou ao sair da caixa)
        const ve = this.s.valEd || {}, idL = e.nome + '|' + j, partes = l.t.split(/(\{c\d+\})/).filter(x => x !== '').map(x => { const mk = x.match(/^\{(c\d+)\}$/);
          if (!mk) return { texto: true, t: x };
          const id = idL + '|' + mk[1], atual = (l.v && l.v[mk[1]]) || '', cp = (l.c || []).find(z => z.chave === mk[1]) || {}, val = ve[id] !== undefined ? ve[id] : atual;
          const salvar = () => { const nv = ((this.s.valEd || {})[id] ?? atual).trim(); const r = { ...(this.s.valEd || {}) }; delete r[id]; this.set({ valEd: r });
            if (nv !== atual) this.editarManual({ tipo: 'editar', est: e.nome, alvoT: l.t }, { t: l.t, c: l.c || [], v: { ...(l.v || {}), [mk[1]]: nv } }); };
          return { campo: true, val, vazio: !val, rot: 'Valor ' + (cp.nome || mk[1]) + ' da linha ' + numL[e.nome + '\u0001' + l.t], muda: ev => this.set({ valEd: { ...(this.s.valEd || {}), [id]: ev.target.value } }), salvar,
            tecla: ev => { if (ev.key === 'Enter') { ev.preventDefault && ev.preventDefault(); salvar(); } if (ev.key === 'Escape') { const r = { ...(this.s.valEd || {}) }; delete r[id]; this.set({ valEd: r }); } } }; });
        return { num: numL[e.nome + '\u0001' + l.t], txt: MZ.preencher(l), partes, props: pl.map(item), temProps: pl.length > 0,
          add: () => this.set({ ed: { tipo: 'linha_apos', est: e.nome, alvoT: l.t, num: numL[e.nome + '\u0001' + l.t] }, edVal: '', edQ: '' }),
          edit: () => this.set({ ed: { tipo: 'editar', est: e.nome, alvoT: l.t, num: numL[e.nome + '\u0001' + l.t] }, edVal: MZ.preencher(l), edQ: '' }),
          del: () => this.editarManual({ tipo: 'tirar', est: e.nome, alvoT: l.t }),
          // ↑ ↓ da própria Doutora (PC e celular): muda só o lugar, entra direto e "desfaz" volta
          upSt: MZ.BT_SETA + (j > 0 ? '' : ';visibility:hidden'), downSt: MZ.BT_SETA + (j < e.linhas.length - 1 ? '' : ';visibility:hidden'),
          frenteCls: 'mzsw-frente' + (this.s.abertaLn === e.nome + '|' + l.t ? ' aberta' : ''), abrir: () => this.set({ abertaLn: e.nome + '|' + l.t }), alternar: () => this.set({ abertaLn: this.s.abertaLn === e.nome + '|' + l.t ? null : e.nome + '|' + l.t }), aberta: this.s.abertaLn === e.nome + '|' + l.t ? 'true' : 'false', fechar: () => this.s.abertaLn && this.set({ abertaLn: null }),
          upVis: j > 0 ? '' : 'opacity:.35;pointer-events:none', downVis: j < e.linhas.length - 1 ? '' : 'opacity:.35;pointer-events:none',
          editFecha: () => this.set({ abertaLn: null, ed: { tipo: 'editar', est: e.nome, alvoT: l.t, num: numL[e.nome + '\u0001' + l.t] }, edVal: MZ.preencher(l), edQ: '' }),
          delFecha: () => { this.set({ abertaLn: null }); this.editarManual({ tipo: 'tirar', est: e.nome, alvoT: l.t }); },
          mvOn: anda, mvTxt: anda ? 'lugar novo' : '', mvSim: decidirMov('confirmar', mvL), mvNao: decidirMov('rejeitar', mvL),
          podeSubir: j > 0, podeDescer: j < e.linhas.length - 1, naoSobe: j === 0, naoDesce: j === e.linhas.length - 1,
          sobe: () => this.moverBotao(c, 'mover', e.nome, l.t, -1, 'Linha ' + numL[e.nome + '\u0001' + l.t] + ' subiu'),
          desce: () => this.moverBotao(c, 'mover', e.nome, l.t, 1, 'Linha ' + numL[e.nome + '\u0001' + l.t] + ' desceu'),
          txtStyle: 'flex:1;min-width:0;font:14px/1.45 Georgia,serif;color:#12302F;' + (muda ? 'text-decoration:line-through;text-decoration-color:#C9A100;color:#6B5A1E' : '') + (novo ? 'background:#DFF3E5;border-radius:4px;box-shadow:0 0 0 3px #DFF3E5' : '') + (anda ? 'background:#FFF6D6;border-radius:4px;box-shadow:0 0 0 3px #FFF6D6' : '') }; });
      const resto = pe.filter(p => !usadas.has(p.id)).map(item), r0 = rev[e.nome];
      return { num: numE[e.nome] || k + 1, mvOn: mvE.length > 0, mvSim: decidirMov('confirmar', mvE), mvNao: decidirMov('rejeitar', mvE), nome: e.nome, nomeUp: e.nome.toUpperCase(), linhas, vazia: !e.linhas.length, props: resto, temProps: resto.length > 0,
        revisada: !!r0, naoRevisada: !r0, revHora: r0 || '',
        cardStyle: 'background:#fff;border-radius:12px;padding:10px 12px;display:flex;flex-direction:column;gap:5px;' + (pe.length ? 'box-shadow:0 0 0 2px #F2DC7A;' : 'border:1px solid #E3EAE9;') + (sel === e.nome ? 'outline:3px solid #3BB8BE;outline-offset:1px;' : ''),
        selecionar: () => { MZ.selecionarEst(ctx.key, e.nome); this.set({}); if (this.o.mudou) this.o.mudou(); },
        estSobe: () => this.moverBotao(c, 'mover_estrutura', null, e.nome, -1, e.nome + ' subiu'),
        estDesce: () => this.moverBotao(c, 'mover_estrutura', null, e.nome, 1, e.nome + ' desceu'),
        upSt: MZ.BT_SETA + (k > 0 ? '' : ';display:none'), downSt: MZ.BT_SETA + (k < L.ests.length - 1 ? '' : ';display:none'),
        estPodeSubir: k > 0, estPodeDescer: k < L.ests.length - 1,
        addEst: () => this.set({ ed: { tipo: 'estrutura', depoisDe: e.nome }, edVal: '' }), addLinha: () => this.set({ ed: { tipo: 'linha_fim', est: e.nome }, edVal: '', edQ: '' }),
        edOn: !!(ed && ed.est === e.nome && ed.tipo !== 'estrutura'), edEstOn: !!(ed && ed.tipo === 'estrutura' && ed.depoisDe === e.nome),
        edRot: ed && ed.est === e.nome ? (ed.tipo === 'editar' ? 'Editar a linha ' + ed.num : ed.tipo === 'linha_apos' ? 'Nova linha depois da linha ' + ed.num : 'Nova linha no fim de ' + e.nome) : '',
        confirmarEst: () => { this.origemAtual = 'manual'; this.confirmarEstrutura(e.nome, c); },
        desrevisar: () => { MZ.marcarRevisada(ctx.key, e.nome, false); MZ.registrar(ctx.key, { acao: 'desfazer', est: e.nome, txt: 'Tirou a marca de revisada', onde: this.o.onde, origem: 'manual' }); this.set({}); if (this.o.mudou) this.o.mudou(); } };
    });
    const novas = [...new Set(props.filter(p => p.est && !nomesL.has(p.est) && p.tipo !== 'conclusao').map(p => p.est))].map(nome => ({ nome, props: props.filter(p => p.est === nome && !usadas.has(p.id)).map(item) }));
    const propsConc = props.filter(p => p.tipo === 'conclusao').map(item), nRev = L.ests.filter(e => rev[e.nome]).length, conf = this.exameConfirmado(ctx.key);
    const sugs = []; L.ests.forEach(e => e.linhas.forEach(l => { if (l.conc && l.imp !== false && !(L.conclusao || '').includes(l.conc) && !sugs.some(x => x.t === l.conc)) sugs.push({ t: l.conc, usar: () => this.editarManual({ tipo: 'conc_add' }, l.conc.charAt(0).toUpperCase() + l.conc.slice(1)) }); }));
    const concNova = recentes.some(h => h.est === 'Conclusão');
    return { tem: true, rotulo: ctx.rotulo, ests, novas, temNovas: novas.length > 0, conc: L.conclusao || '—', propsConc, temPropsConc: propsConc.length > 0,
      sugs, temSugs: sugs.length > 0, concStyle: 'font:600 14px/1.45 Georgia,serif;' + (concNova ? 'background:#DFF3E5;border-radius:4px;box-shadow:0 0 0 3px #DFF3E5' : ''),
      concEditar: () => this.set({ ed: { tipo: 'conc_editar' }, edVal: L.conclusao || '', edQ: '' }), concAdd: () => this.set({ ed: { tipo: 'conc_add' }, edVal: '', edQ: '' }),
      concEdOn: !!(ed && (ed.tipo === 'conc_editar' || ed.tipo === 'conc_add')), concEdRot: ed && ed.tipo === 'conc_editar' ? 'Editar a conclusão' : 'Acrescentar à conclusão',
      nPend: props.length, pendTxt: props.length ? props.length + (props.length === 1 ? ' sugestão esperando' : ' sugestões esperando') : 'Nada esperando',
      revTxt: nRev + ' de ' + L.ests.length + ' estruturas revisadas', podeConfirmar: !props.length && !conf, bloqueado: props.length > 0, confirmado: !!conf, confHora: conf ? conf.em : '' };
  }
  // §9/§12/§18 confirmar ou rejeitar. Quem guarda o laudo (PC ou página de teste) aplica; o celular manda o pedido para o PC.
  executarDecisao(acao, ps, c, extra) {
    extra = extra || {}; if (!ps.length) return this.diz('Doutora, não tem sugestão esperando.');
    const mudou = ps.find(p => this.visto[p.id] && this.visto[p.id] !== MZ.assinatura(p));
    if (mudou) { this.visto[mudou.id] = MZ.assinatura(mudou); MZ.registrar(c.ctx.key, { acao: 'conflito', ids: [mudou.id], est: mudou.est || 'Conclusão', txt: 'Mudou depois que a Doutora ouviu: ' + MZ.textoProp(mudou), ...this.quem() });
      return this.diz('Doutora, essa sugestão de ' + (mudou.est || 'Conclusão') + ' mudou depois que eu li para a senhora. Agora está: “' + this.curto(MZ.textoProp(mudou), 110) + '”. ' + (acao === 'confirmar' ? 'Confirmo assim?' : 'Rejeito assim mesmo?'), '', { pend: { tipo: 'decidir', acao, ids: [mudou.id] } }); }
    const vistos = {}; ps.forEach(p => { vistos[p.id] = MZ.assinatura(p); });
    let r;
    if (this.o.decidir) r = this.o.decidir(acao, ps.map(p => p.id), this.quem(), vistos, extra.revisar);
    else { MZ.pedirAoPC({ key: c.ctx.key, acao, ids: ps.map(p => p.id), vistos, quem: this.quem(), revisar: extra.revisar }); r = { pc: true }; }
    if (r && r.conflito) return this.diz('Doutora, essa sugestão já tinha sido decidida ou mudou no PC. Não mexi em nada; veja a lista atualizada.');
    this.set({ hist: this.s.hist.filter(h => !(h.tipo === 'prop' && h.ids.some(id => ps.some(p => p.id === id)))) });
    const n = ps.length, o = ps[0], onde = o.est || 'Conclusão';
    const txt = acao === 'confirmar' ? (n === 1 ? 'Confirmado em ' + onde + ': “' + this.curto(MZ.textoProp(o), 80) + '”.' : 'Confirmei as ' + n + ' sugestões.')
      : extra.comoDesfazer ? 'Desfiz a última sugestão, em ' + onde + '.' : (n === 1 ? 'Rejeitei a sugestão de ' + onde + '. O texto anterior continua.' : 'Rejeitei as ' + n + ' sugestões.');
    return this.encosta(this.feito() + ' ' + txt + (extra.revisar ? ' E ' + extra.revisar + ' ficou revisada.' : '') + (r && r.pc ? ' Mandei para o PC.' : ''), 'local');
  }
  decidirPorVoz(acao, c, nome, tudo) {
    const l = MZ.propostasDe(c.ctx.key), daEst = nome ? l.filter(p => (p.est || 'Conclusão') === nome) : l;
    if (tudo) return this.executarDecisao(acao, l, c);
    if (nome && !daEst.length) return this.diz('Doutora, não tem sugestão esperando em ' + nome + '.');
    // "essa" = a mais recente que eu propus ou mudei (pela ordem do histórico)
    const ordem = MZ.historico(c.ctx.key).map(e => e.id), p = daEst.slice().sort((a, b) => ordem.lastIndexOf(a.id) - ordem.lastIndexOf(b.id)).pop();
    if (!p) return this.diz('Doutora, não tem sugestão esperando neste laudo.');
    return this.executarDecisao(acao, [p], c);
  }
  // §17 confirmar uma estrutura (revisada). Não finaliza o exame.
  confirmarEstrutura(nome, c) {
    const pend = MZ.propostasDe(c.ctx.key).filter(p => p.est === nome);
    if (pend.length) { pend.forEach(p => { this.visto[p.id] = MZ.assinatura(p); });
      return this.diz('Doutora, em ' + nome + ' ainda ' + (pend.length === 1 ? 'tem uma sugestão esperando: “' + this.curto(MZ.textoProp(pend[0]), 90) + '”' : 'tem ' + pend.length + ' sugestões esperando') + '. Confirmo ' + (pend.length === 1 ? 'ela' : 'elas') + ' e marco a estrutura como revisada?', '', { pend: { tipo: 'conf_est', est: nome, ids: pend.map(p => p.id), acao: 'confirmar' } }); }
    MZ.marcarRevisada(c.ctx.key, nome, true); MZ.registrar(c.ctx.key, { acao: 'revisar', est: nome, txt: 'Estrutura revisada', ...this.quem() });
    const rev = MZ.revisadas(c.ctx.key), tot = c.Lb.ests.length, nr = c.Lb.ests.filter(e => rev[e.nome]).length, i0 = c.Lb.ests.findIndex(e => e.nome === nome), prox = [...c.Lb.ests.slice(i0 + 1), ...c.Lb.ests.slice(0, i0)].find(e => !rev[e.nome]);
    if (prox) MZ.selecionarEst(c.ctx.key, prox.nome); if (this.o.mudou) this.o.mudou();
    return this.encosta('Marquei ' + nome + ' como revisada, Doutora. ' + (prox ? nr + ' de ' + tot + ' estruturas revisadas. Próxima: ' + MZ.numeros(c.Lb)[prox.nome] + ', ' + prox.nome + '.' : (tot === 1 ? 'A estrutura do laudo está revisada.' : 'Todas as ' + tot + ' estruturas estão revisadas.') + ' Confira a conclusão e, quando quiser, diga “confirmar laudo”.'), 'local');
  }
  // §12 voltar uma estrutura (ou a conclusão) a como estava antes da última mudança confirmada — como sugestão provisória
  restaurar(nome, c) {
    const u = MZ.historico(c.ctx.key).filter(e => e.acao === 'confirmar' && e.est === nome && e.antes).pop();
    if (!u) return this.diz('Doutora, ' + nome + ' não teve mudança confirmada para eu voltar.');
    const base = { id: 'r' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5), origem: this.o.onde, falou: 'restaurar ' + nome, quando: new Date().toTimeString().slice(0, 5), restaura: u.id };
    const p = MZ.inversa(u, nome, base);
    MZ.gravarPropostas(c.ctx.key, [...MZ.propostasDe(c.ctx.key), p]); this.visto[p.id] = MZ.assinatura(p);
    MZ.registrar(c.ctx.key, { acao: 'restaurar', id: p.id, est: nome, tipo: p.tipo, txt: MZ.textoProp(p), descricao: 'Voltar a como estava antes de ' + u.em, ...this.quem() });
    this.set({ hist: [...this.s.hist, { tipo: 'prop', key: c.ctx.key, ids: [p.id] }].slice(-20) }); if (this.o.mudou) this.o.mudou();
    return this.encosta('Preparei ' + nome + ' como estava antes da mudança das ' + u.em + ' (“' + this.curto(u.txt, 70) + '”). Fica em amarelo até a senhora confirmar.', 'local');
  }
  itensHistorico(key, max) {
    const COR = { confirmar: '#1E6B3A', rejeitar: '#A1350B', desfazer: '#7A5A00', conflito: '#A1350B', revisar: '#0B6B6A', finalizar: '#2B4C86', imprimir: '#2B4C86' };
    return MZ.historico(key).slice(-(max || 40)).reverse().map(e => ({ hora: e.em, acao: MZ.ESTADO[e.acao] || e.acao, est: e.est || '', txt: this.curto(e.txt || '', 110), temTxt: !!e.txt,
      onde: (e.onde === 'celular' ? 'celular' : e.onde === 'pc' ? 'PC' : e.onde || '') + ' · ' + (e.origem === 'voz' ? 'voz' : e.origem === 'manual' ? 'clique' : 'texto'),
      estilo: 'flex:none;font-size:11px;font-weight:700;border-radius:999px;padding:1px 8px;color:#fff;background:' + (COR[e.acao] || '#8A7A2A') }));
  }
  mostrarHistorico(c) {
    const h = MZ.historico(c.ctx.key); if (!h.length) return this.diz('Doutora, ainda não tem nenhuma alteração neste laudo.');
    const ult = h.slice(-3).reverse().map(e => (MZ.ESTADO[e.acao] || e.acao) + (e.est ? ' em ' + e.est : '') + ' às ' + e.em).join('; ');
    return this.encosta('Doutora, são ' + h.length + (h.length === 1 ? ' registro' : ' registros') + ' neste laudo. Os últimos: ' + ult + '.', '', { historico: true, resumo: false });
  }
  comandosEspec(t, resto) {
    const c = this.ctxLaudo(), semLaudo = () => this.diz('Doutora, não tem laudo aberto agora. ' + (this.o.semLaudo || ''));
    let m;
    if (/^(mostra|mostrar|me mostra|abre|abrir|ver|ve|quero ver|le|ler)?\s*(o )?historico( de alteracoes| das alteracoes| do laudo| de mudancas)?$|^o que (foi|voce|a senhora|a marina) (mudou|alterou|mudado|alterado)/.test(t)) return c ? this.mostrarHistorico(c) : semLaudo();
    if (/^(fecha|fechar|esconde) (o )?historico/.test(t)) return this.diz('Certo, Doutora.', '', { historico: false });
    // "listar tudo do pâncreas": até 8 opções do banco da estrutura
    if ((m = t.match(/^(?:listar|lista|liste|mostra|mostrar|me mostra)\s+(?:tudo|todas|todas as frases|as frases|todas as opcoes|as opcoes|mais opcoes|mais)(?:\s+(?:de|do|da|dos|das|para|pra|sobre|em)?\s*(.+))?$/))) {
      if (!c) return semLaudo(); const nome = m[1] ? this.estNoTexto(m[1], c, false) : ((this.s.conf && this.s.conf.lista[0] && this.s.conf.lista[0].estrutura) || MZ.selecao(c.ctx.key));
      if (!nome) return this.diz('De qual estrutura, Doutora? Pode dizer o nome ou o número.'); return this.listarOpcoes(nome, c); }
    // linhas numeradas (pedido de 07/12): "tira a linha 5", "troca a linha 5 por …", "depois da linha 5 escreve …", "lê a linha 5"
    if ((m = t.match(/^(?:remove|remover|tira|tirar|apaga|apagar|exclui|excluir|retira|retirar)\s+(?:a\s+)?linha\s+(\d{1,3})$/))) return c ? this.linhaCmd('tirar', +m[1], null, c) : semLaudo();
    if ((m = t.match(/^(?:troca|trocar|substitui|substituir|muda|mudar|corrige|corrigir|altera|alterar|reescreve)\s+(?:a\s+)?linha\s+(\d{1,3})\s+(?:por|para)\s+\S/))) return c ? this.linhaCmd('trocar', +m[1], resto.replace(/^.*?\blinha\s+\S+\s+(?:por|para)\s+/i, ''), c) : semLaudo();
    if ((m = t.match(/^(?:depois|abaixo|embaixo|apos)\s+(?:da|de)\s+linha\s+(\d{1,3}),?\s+(?:escreve|escrever|coloca|colocar|acrescenta|acrescentar|adiciona|adicionar|inclui|incluir|poe|bota|anota)\s+\S/))) return c ? this.linhaCmd('apos', +m[1], resto.replace(/^.*?\blinha\s+\S+,?\s+\S+\s+/i, ''), c) : semLaudo();
    if ((m = t.match(/^(?:le|ler|leia|me le|qual e|o que diz|o que tem na)\s+(?:a\s+)?linha\s+(\d{1,3})\??$/))) return c ? this.linhaCmd('ler', +m[1], null, c) : semLaudo();
    // "editar linha 3", "editar a linha 3 para …", "editar" (vídeo de 07/12, noite)
    if ((m = t.match(/^(?:editar|edita|edite|editor|corrigir|corrige|corrija|alterar|altera|altere)\s*(?:(?:a |essa |esta )?(?:linha\s+(\d{1,3})|sugestao|alteracao|mudanca))?(?:\s*(?:para|pra|por|com|:|,|fica|ficando)\s+(.+))?$/))) {
      if (!c) return semLaudo(); const ps = MZ.propostasDe(c.ctx.key), ns = MZ.numerosSugestoes(c.ctx.L, ps);
      const textoOrig = m[2] ? resto.replace(/^.*?\b(?:para|pra|por|com|fica|ficando)\b\s*|^[^:,]*[:,]\s*/i, '') : '';
      let p = m[1] ? ps.find(x => ns[x.id] === +m[1]) : ps[ps.length - 1];
      if (p && !p.nova && p.tipo !== 'incluir_estrutura') p = null;
      if (p) { const n = ns[p.id];
        if (textoOrig) { this.editarProposta(c.ctx.key, p.id, this.formatarDitado(textoOrig)); if (this.o.mudou) this.o.mudou(); return this.diz('Pronto, Doutora. Editei a linha ' + n + ': “' + this.curto(this.formatarDitado(textoOrig), 90) + '”. Continua em amarelo até a senhora confirmar.', '', { editando: null, pend: null }); }
        return this.diz('O que eu escrevo na linha ' + n + ', Doutora? Pode falar, ou digitar no cartão amarelo.', '', { editando: p.id, editTxt: MZ.textoProp(p), pend: { tipo: 'texto', sug: p.id, n } }); }
      if (!m[1]) return this.diz(ps.length ? 'Doutora, essa sugestão não tem texto para editar. Diga “editar linha” e o número de uma linha.' : 'Qual linha, Doutora? Diga “editar linha 3”, por exemplo.');
      const L = c.ctx.L, l = MZ.linhaPorNumero(L, +m[1]); if (!l) return this.diz('Doutora, não achei a linha ' + m[1] + ' neste laudo.');
      if (textoOrig) return this.linhaCmd('trocar', +m[1], textoOrig, c);
      return this.diz('O que eu escrevo na linha ' + m[1] + ', Doutora? Pode falar, ou digitar na caixa que abri no laudo (tem a pesquisa no banco).', '', { ed: { tipo: 'editar', est: l.est, alvoT: l.l.t, num: +m[1] }, edVal: MZ.preencher(l.l), edQ: '', pend: { tipo: 'texto', linha: +m[1] } }); }
    // "rejeitar linha" sem número: uma só sugestão → é ela; várias → pergunta qual (vídeo de 07/12)
    if ((m = t.match(/^(?:pode )?(confirma|confirmar|confirmo|aceita|aceitar|aprova|aprovar|rejeita|rejeitar|rejeito|descarta|descartar|recusa|recusar)\s+(?:a |essa |esta )?linha(?:\s+(?:e|por favor))?$/))) {
      if (!c) return semLaudo(); const ps = MZ.propostasDe(c.ctx.key), acao = /^(confirm|aceit|aprov)/.test(m[1]) ? 'confirmar' : 'rejeitar';
      if (!ps.length) return this.diz('Doutora, não tem nenhuma linha amarela esperando.');
      if (ps.length === 1) return this.executarDecisao(acao, ps, c);
      const ns = MZ.numerosSugestoes(c.ctx.L, ps), lst = [...new Set(ps.map(p => ns[p.id]))].sort((x, y) => x - y);
      return this.diz('Qual linha, Doutora? As amarelas são ' + (lst.length > 1 ? lst.slice(0, -1).join(', ') + ' e ' + lst[lst.length - 1] : lst[0]) + '. Diga, por exemplo, “' + (acao === 'confirmar' ? 'confirmar' : 'rejeitar') + ' linha ' + lst[0] + '”.'); }
    // "confirmar linha 3", "rejeitar linhas 3 e 7" (número que aparece no cartão amarelo)
    if ((m = t.match(/^(?:pode )?(confirma|confirmar|confirmo|aceita|aceitar|aprova|aprovar|rejeita|rejeitar|rejeito|descarta|descartar|recusa|recusar|desfaz|desfazer)\s+(?:a |as )?linhas?\s+(\d{1,3}(?:\s*(?:,|e)\s*\d{1,3})*)(?:\s+(?:e|por favor))?$/))) {
      if (!c) return semLaudo(); this.set({ conf: null });
      const nums = m[2].split(/\s*(?:,|e)\s*/).map(Number), mapa = MZ.numerosSugestoes(c.ctx.L, MZ.propostasDe(c.ctx.key));
      const ps = MZ.propostasDe(c.ctx.key).filter(p => nums.includes(mapa[p.id])), faltam = nums.filter(n => !ps.some(p => mapa[p.id] === n));
      if (!ps.length) { const esp = MZ.propostasDe(c.ctx.key).map(p => mapa[p.id]).sort((a, b) => a - b); return this.diz('Doutora, ' + (nums.length === 1 ? 'a linha ' + nums[0] + ' não tem' : 'essas linhas não têm') + ' sugestão esperando.' + (esp.length ? ' Esperando: ' + (esp.length === 1 ? 'linha ' : 'linhas ') + esp.join(', ') + '.' : '')); }
      ps.forEach(p => { this.visto[p.id] = this.visto[p.id] || MZ.assinatura(p); });
      const r0 = this.executarDecisao(/^(confirm|aceit|aprov)/.test(m[1]) ? 'confirmar' : 'rejeitar', ps, c);
      if (faltam.length) this.diz(this.s.conversa.slice(-1)[0].texto + ' A linha ' + faltam.join(' e ') + ' não tinha sugestão.');
      return r0; }
    // revisões (§17): "confirmar revisão da estrutura 2", "confirmar todas as revisões"
    if (c && /^(?:pode )?(?:confirma|confirmar|marca|marcar)\s+(?:todas as revisoes|tudo como revisado|todas as estruturas como revisadas|todas as estruturas)$/.test(t)) return this.revisarTodas(c);
    if (c && (m = t.match(/^(?:pode )?(?:confirma|confirmar)\s+(?:a\s+)?revisao\s+(?:d[aeo]\s+)?(?:estrutura\s+)?(.+)$/))) { const nome = this.estNoTexto(m[1], c, false); if (!nome) return this.diz('Qual estrutura, Doutora? Pode dizer o número.'); return this.confirmarEstrutura(nome, c); }
    // laudo (§17) e impressão (§19), sempre com a pergunta antes
    if (/^(?:pode )?(?:confirma|confirmar|confirmo|finaliza|finalizar|fecha|fechar|encerra|encerrar)\s+(?:o |esse |este )?(?:laudo|exame)$|^(?:pode )?salvar e (?:finalizar|confirmar)(?: o laudo| o exame)?$|^laudo (?:pronto|finalizado|confirmado)$/.test(t)) return c ? this.pedirConfirmarLaudo(c) : semLaudo();
    // três saídas (pedido de 08/12): imprimir no PC (fica na fila do PC), imprimir no celular, PDF
    if ((m = t.match(/^(?:pode |quero )?(?:imprime|imprimir|imprima|manda imprimir|mandar imprimir|manda|mandar|envia|enviar)(?:\s+(?:o |esse |este )?(?:laudo|exame))?\s+(?:no|pelo|para o|pro|neste|nesse|aqui no|pelo meu|no meu)\s+(celular|telefone|smartphone|pc|computador)$/))) return c ? (/^(pc|computador)$/.test(m[1]) ? (this.o.onde === 'pc' ? this.pedirImpressao(c) : this.mandarParaPC(c)) : this.saidaCelular(c, 'imprimir')) : semLaudo();
    if (/\bpdf\b/.test(t) && /^(?:pode |quero |me )?(?:gera|gerar|gere|salva|salvar|salve|baixa|baixar|baixe|exporta|exportar|manda|mandar|da|de|abre|abrir|abra|mostra|cria|criar|faz|fazer|o |em |laudo|pdf)/.test(t)) return c ? this.saidaCelular(c, 'pdf') : semLaudo();
    if ((m = t.match(/^(?:pode )?(?:imprime|imprimir|imprima|manda imprimir|mandar imprimir|manda para a impressora|envia para a impressora)(?:\s+(?:o |esse |este )?(?:laudo|exame))?(?:\s+(?:na|pela|para a)\s+(?:impressora\s+)?(?:d[aeo]\s+)?(.+))?$/))) return c ? this.pedirImpressao(c, m[1]) : semLaudo();
    // "rejeitar" / "isso, confirma" sozinhos: vale a sugestão mais recente
    if (/^(isso,? |entao |pode |nao,? )?(rejeita|rejeitar|rejeito|descarta|descartar|recusa|recusar)$/.test(t)) { this.set({ conf: null }); return c ? this.decidirPorVoz('rejeitar', c) : semLaudo(); }
    if (/^(isso,? |entao |pode )?(confirma|confirmar|confirmo|aceita|aceitar|aprova|aprovar)$/.test(t) && c && !this.s.pend) {
      if (this.s.conf && this.s.conf.substituir) { const q = MZ.propostasDe(c.ctx.key).find(x => x.id === this.s.conf.substituir); this.set({ conf: null }); if (q) return this.executarDecisao('confirmar', [q], c); }
      if (!this.s.conf && MZ.propostasDe(c.ctx.key).length) return this.decidirPorVoz('confirmar', c); }
    // navegar entre estruturas (§3)
    if (/^(proxima estrutura|estrutura seguinte|(vai|vamos|passa) (para|pra) (a )?proxima estrutura)$/.test(t)) return c ? this.navegar(1, c) : semLaudo();
    if (/^((volta|voltar|vai|vamos|ir) (para|pra) (a )?estrutura anterior|estrutura anterior|volta (para|pra) a anterior)$/.test(t)) return c ? this.navegar(-1, c) : semLaudo();
    if (c && (m = t.match(/^(?:vai|vamos|ir|passa|pula|seleciona|selecionar)\s+(?:para |pra )?(?:a |o )?(?:estrutura )?(.+)$/))) { const nome = this.estNoTexto(m[1], c, true); if (nome) return this.irParaEstrutura(nome, c); }
    if (c && (m = t.match(/^estrutura (.+)$/))) { const nome = this.estNoTexto(m[1], c, true); if (nome) return this.irParaEstrutura(nome, c); }
    // §7 incluir estrutura
    if ((m = resto.match(/^(?:adiciona|adicionar|acrescenta|acrescentar|inclui|incluir|insere|inserir|coloca|colocar|cria|criar)\s+(?:a |uma |o )?(?:nova )?estrutura\s+(?:d[aeo]s?\s+)?(.+?)[.!]?$/i))) return c ? this.incluirEstrutura(m[1], c) : semLaudo();
    // §6 descrição para uma estrutura
    if ((m = t.match(/^(?:adicionar|adiciona|acrescentar|acrescenta|incluir|inclui|inserir|insere|gerar|gera|criar|cria|fazer|faz|escrever|escreve|colocar|coloca|sugerir|sugere)\s+(?:uma |a |1 )?descricao(?:\s+(?:a|ao|na|no|nos|nas|do|da|para o|para a|para|pro|pra|em)\s+(.+))?$/))) {
      if (!c) return semLaudo(); const nome = m[1] ? this.estNoTexto(m[1], c, false) : MZ.selecao(c.ctx.key);
      if (!nome) return this.diz(m[1] ? 'Doutora, não achei a estrutura “' + m[1] + '” neste laudo. Qual estrutura? Pode dizer o número.' : 'Para qual estrutura, Doutora? Pode dizer o nome ou o número.');
      return this.oferecerDescricao(nome, c); }
    // §9 confirmar / rejeitar sugestões
    const ALVO = '(?:\\s+(?:d[aeo]s?|em|na|no|nas|nos)\\s+(.+))?$';
    if ((m = t.match(new RegExp('^(?:pode )?(?:confirma|confirmar|confirmo|aceita|aceitar|aprova|aprovar)\\s+(?:a |esta |essa |aquela |a ultima )?(alteracao|mudanca|sugestao)' + ALVO)))) { if (!c) return semLaudo(); const nome = m[2] ? this.estNoTexto(m[2], c, false) : null; return this.decidirPorVoz('confirmar', c, nome); }
    if ((m = t.match(new RegExp('^(?:pode )?(?:rejeita|rejeitar|rejeito|recusa|recusar|descarta|descartar|nao quero|tira)\\s+(?:a |esta |essa |aquela |a ultima )?(alteracao|mudanca|sugestao)' + ALVO)))) { if (!c) return semLaudo(); const nome = m[2] ? this.estNoTexto(m[2], c, false) : null; return this.decidirPorVoz('rejeitar', c, nome); }
    if (/^(?:pode )?(?:confirma|confirmar|aprova|aprovar) (?:todas as )?(?:tudo|todas|todos|sugestoes|mudancas)/.test(t)) return c ? this.decidirPorVoz('confirmar', c, null, true) : semLaudo();
    if (/^(?:pode )?(?:rejeita|rejeitar|descarta|descartar) (?:todas as )?(?:tudo|todas|todos|sugestoes|mudancas)/.test(t)) return c ? this.decidirPorVoz('rejeitar', c, null, true) : semLaudo();
    // §12 desfazer a alteração de uma estrutura / restaurar
    if ((m = t.match(/^(?:desfaz|desfazer|desfaca)\s+(?:a |as )?(?:alteracao|alteracoes|mudanca|mudancas)\s+(?:d[aeo]s?|em|na|no)\s+(.+)$/))) { if (!c) return semLaudo(); const nome = this.estNoTexto(m[1], c, false) || (/conclus/.test(m[1]) ? 'Conclusão' : null);
      if (!nome) return this.diz('Doutora, qual estrutura? Pode dizer o número.'); const pend = MZ.propostasDe(c.ctx.key).filter(p => (p.est || 'Conclusão') === nome);
      return pend.length ? this.executarDecisao('rejeitar', [pend[pend.length - 1]], c, { comoDesfazer: true }) : this.restaurar(nome, c); }
    if ((m = t.match(/^(?:restaura|restaurar|restaure)\s+(?:o |a )?(?:estrutura )?(.+?)(?: como (?:estava|era)| ao que (?:estava|era))?(?: antes)?$/)) || (m = t.match(/^(?:volta|voltar|volte|deixa)\s+(?:o |a )?(.+?) (?:como (?:estava|era)|ao que (?:estava|era))(?: antes)?$/))) {
      if (!c) return semLaudo(); const nome = /^conclus/.test(m[1]) ? 'Conclusão' : this.estNoTexto(m[1], c, false); if (!nome) return this.diz('Doutora, qual estrutura eu restauro? Pode dizer o número.'); return this.restaurar(nome, c); }
    // §17 estrutura revisada
    if (c) {
      if ((m = t.match(/^(?:pode )?(?:confirma|confirmar|confirmo|revisa|revisar)\s+(?:a |esta |essa )?estrutura(?:\s+(.+))?$/)) || /^(?:esta |essa |a )?estrutura (?:esta )?(?:revisada|conferida|ok|certa)$/.test(t) && (m = [t, null])) {
        const nome = m[1] ? this.estNoTexto(m[1], c, false) : MZ.selecao(c.ctx.key); if (!nome) return this.diz('Qual estrutura, Doutora? Pode dizer o nome ou o número.'); return this.confirmarEstrutura(nome, c); }
      if ((m = t.match(/^(?:pode )?(?:confirma|confirmar|confirmo)\s+(?:o |a )?(.+)$/)) || (m = t.match(/^(.+?) (?:esta |ta )?(?:revisad[oa]|conferid[oa])$/))) { const nome = this.estNoTexto(m[1], c, true); if (nome) return this.confirmarEstrutura(nome, c); }
    }
    return false;
  }
  // ---------- aprender com cada laudo que a Doutora termina ----------
  // Só aprende coisas de laudo: frases usadas, conclusões que vêm junto, estruturas que ela costuma tirar e textos que ela escreve.
  estilo() { const A = this.motor.A, e = A.estilo || (A.estilo = { laudos: 0, pares: {}, tiradas: {}, novos: {} }); e.juntos = e.juntos || {}; e.porExame = e.porExame || {}; return e; }
  revisar(L, exame) {
    const e = this.estilo(), mo = this.motor.M[exame] && this.motor.M[exame][L.mi || 0];
    e.laudos++;
    if (mo) for (const [est] of mo[5]) if (!L.ests.some(x => x.nome === est)) { const k2 = exame + '|' + est; e.tiradas[k2] = (e.tiradas[k2] || 0) + 1; }
    const conc = (L.conclusao || '').trim(), concNormal = /limites da normalidade|ecograficamente norma/i.test(conc);
    let aprendeu = 0; const usadas = [];
    for (const es of L.ests) for (const l of es.linhas) {
      const f = this.motor.FR.find(x => x.estrutura === es.nome && x.texto === l.t);
      if (f && l.origem !== 'modelo') { this.motor.contarUso(f); aprendeu++; usadas.push(f.estrutura + '|' + f.texto); const pe = e.porExame[exame] || (e.porExame[exame] = {}); pe[f.estrutura + '|' + f.texto] = (pe[f.estrutura + '|' + f.texto] || 0) + 1;
        if (conc && !concNormal) { const k2 = f.estrutura + '|' + f.texto; const p = e.pares[k2] || (e.pares[k2] = {}); p[conc] = (p[conc] || 0) + 1; } }
      if (!f && l.t && l.t.trim() && l.origem !== 'modelo') { const k2 = es.nome + '|' + l.t.trim(); const n = e.novos[k2] || (e.novos[k2] = { texto: l.t.trim(), est: es.nome, exame, n: 0 }); n.n++; aprendeu++; }
    }
    for (const a of usadas) for (const b of usadas) if (a !== b) { const j = e.juntos[a] || (e.juntos[a] = {}); j[b] = (j[b] || 0) + 1; }
    this.gravarAprendido(); this.set({});
    return { laudos: e.laudos, aprendeu };
  }
  fraseHabitual(f, Lb) {
    const j = this.estilo().juntos[f.estrutura + '|' + f.texto]; if (!j) return null;
    const ja = new Set(Lb.ests.flatMap(e => e.linhas.map(l => e.nome + '|' + l.t)));
    const [k2, n] = Object.entries(j).filter(([x]) => !ja.has(x)).sort((a, b) => b[1] - a[1])[0] || [];
    if (!k2 || n < 2) return null; const [est, txt] = [k2.slice(0, k2.indexOf('|')), k2.slice(k2.indexOf('|') + 1)];
    const g = this.motor.FR.find(x => x.estrutura === est && x.texto === txt); return g ? { f: g, n } : null;
  }
  conclusaoHabitual(f, Lb) {
    const p = this.estilo().pares[f.estrutura + '|' + f.texto]; if (!p) return null;
    const [txt, n] = Object.entries(p).sort((a, b) => b[1] - a[1])[0] || [];
    if (!txt || n < 2 || (Lb && (Lb.conclusao || '').includes(txt))) return null;
    return { texto: txt, n };
  }
  // ---------- perguntar à Doutora qual frase ela quis dizer ----------
  perguntar(lista, falou, modo) {
    // não lê as frases: mostra várias numeradas na tela e espera a Doutora ("ler a primeira", "coloque a terceira")
    const ctx = this.o.contexto(), Lb = ctx && ctx.L ? this.laudoBranch(ctx) : null, est = lista[0] && !lista[0].conclusao ? lista[0].estrutura : null, vistos = new Set(lista.map(o => (o.conclusao ? 'c' : 'f') + o.id));
    const mais = this.motor.sugestoes(this.motor.ranquear(this.motor.norm(falou), Lb ? MZ.laudoParaMotor(Lb, ctx.exame) : null, est)).concat(est ? this.motor.FR.filter(f => f.estrutura === est && !f.doModelo).map(f => ({ id: f.id, estrutura: f.estrutura, chave: f.chave, texto: f.texto, valores: [] })) : [])
      .filter(o => !vistos.has((o.conclusao ? 'c' : 'f') + o.id) && vistos.add((o.conclusao ? 'c' : 'f') + o.id));
    const todas = [...lista, ...mais];
    this.set({ conf: { lista: todas.slice(0, MZ.POR_PAGINA), todas, pag: 0, i: 0, falou, chave: this.motor.chaveAlias(this.motor.norm(falou)), modo } });
    this.diz('Doutora, não tenho certeza. Separei ' + Math.min(todas.length, MZ.POR_PAGINA) + ' opções' + (est ? ' de ' + est : '') + ' na tela; a primeira é a mais parecida. Diga “sim” para a primeira, “coloque a terceira”, ou “ler a primeira” que eu leio.', 'local');
  }
  // lista na tela, sem ler (frases, estruturas, conclusões, busca)
  mostrarOpcoes(todas, falou, modo, rotulo) {
    if (!todas.length) return false;
    this.set({ conf: { lista: todas.slice(0, MZ.POR_PAGINA), todas, pag: 0, i: -1, falou, chave: '', modo, pedida: true } });
    return this.diz('Doutora, separei ' + (todas.length > MZ.POR_PAGINA ? MZ.POR_PAGINA + ' de ' + todas.length : todas.length) + ' ' + rotulo + ' na tela. Diga “coloque a terceira”, “coloque a segunda e a quarta”, ou “ler a primeira”.' + (todas.length > MZ.POR_PAGINA ? ' Para ver mais, diga “mais opções”.' : ''), 'local');
  }
  buscar(q) {
    const ctx = this.o.contexto(), Lb = ctx && ctx.L ? this.laudoBranch(ctx) : null, nq = this.motor.norm(q);
    const R = this.motor.ranquear(nq, Lb ? MZ.laudoParaMotor(Lb, ctx.exame) : null), lista = this.motor.sugestoes(R).slice(0, 3);
    const tk = this.motor.tokens(nq), extra = this.motor.FR.filter(f => !f.doModelo && tk.length && tk.every(w => [...f.t].some(x => x.startsWith(w.slice(0, 5))))).map(f => ({ id: f.id, estrutura: f.estrutura, chave: f.chave, texto: f.texto, valores: [] }));
    const concs = this.motor.CO.filter(c0 => (!ctx || !c0.exame || c0.exame === ctx.exame) && tk.length && tk.every(w => [...c0.t].some(x => x.startsWith(w.slice(0, 5))))).map(c0 => ({ conclusao: true, id: c0.id, texto: c0.texto, valores: [] }));
    const vistos = new Set(), todas = [...(R.lista.length && R.lista[0].s >= 0.3 ? lista : []), ...extra, ...concs].filter(o => !vistos.has((o.conclusao ? 'c' : 'f') + o.id) && vistos.add((o.conclusao ? 'c' : 'f') + o.id));
    if (!todas.length) return this.diz('Doutora, não encontrei nada sobre “' + q + '” no seu banco.');
    return this.mostrarOpcoes(todas, q, 'busca', 'opções sobre “' + q + '”');
  }
  responderConf(t) {
    const c = this.s.conf;
    if (/^(mais opcoes|outras opcoes|mais|tem mais|proxima pagina|proximas|ler as outras( opcoes)?|mostra mais|mostrar mais|quero ver mais)\b/.test(t)) { this.maisOpcoes(); return true; }
    let m = t.match(/^(?:pode )?(?:ler|le|leia|lê|ler pra mim|me le|me leia)\s+(.*)$/);
    if (m) { const idx = MZ.ordinais(m[1]); if (idx.length || /^(as |todas|tudo|a lista|as opcoes)/.test(m[1])) { this.lerOpcoes(idx); return true; } }
    m = t.match(/^(?:(?:coloca|coloque|coloco|poe|ponha|bota|usa|usar|use|quero|escolho|pode ser|fica|adiciona|adicionar|inclui|incluir|insere|inserir|pega|pegue)\s+)?(?:a |o |as |os )?(?:opcao |opcoes |numero |numeros )?((?:primeira|segunda|terceira|quarta|quinta|sexta|setima|oitava|nona|decima|\d{1,2})\b.*)$/);
    if (m && /\b(ler|leia|le)\b/.test(m[1])) m = null;
    if (m) { const idx = MZ.ordinais(m[1]).filter(i => c.lista[i]); if (idx.length) { this.escolherVarias(idx); return true; } }
    if (/^(sim|isso|essa|esta|pode|correto|certa|certo|exato|e essa|e isso|confirmo|confirma|perfeito)\b/.test(t)) { if (c.i < 0) { this.diz('Qual delas, Doutora? Diga “coloque a primeira”, “a segunda”… ou “ler a primeira”.'); return true; } this.escolherConf(c.i); return true; }
    if (/^(nao|a proxima|proxima|outra|nao e essa|nao e|errado|errada|tem outra)\b/.test(t)) {
      const i = c.i + 1;
      if (i < c.lista.length) { this.set({ conf: { ...c, i } }); this.diz('E esta, Doutora: “' + this.curto(c.lista[i].texto, 140) + '”?', 'local'); }
      else { this.set({ conf: null }); this.diz('Doutora, não achei outra parecida no seu banco. Pode dizer de outro jeito? Se for um texto novo, diga “escreve” e o texto, que eu anoto e a senhora pode me ensinar depois.'); }
      return true; }
    if (/^(cancela|deixa|esquece|nenhuma|nada)\b/.test(t)) { this.set({ conf: null }); this.diz('Tudo bem, Doutora. Não mudei nada.'); return true; }
    this.set({ conf: null }); return false;   // é outro comando
  }
  escolherVarias(idxs) {
    const c = this.s.conf; if (idxs.length === 1) return this.escolherConf(idxs[0]);
    const nomes = []; for (const i of idxs) { this.set({ conf: c }); this.escolherConf(i, true); nomes.push(['primeira', 'segunda', 'terceira', 'quarta', 'quinta', 'sexta', 'sétima', 'oitava', 'nona', 'décima', 'décima primeira', 'décima segunda'][i]); }
    this.set({ conf: null });
    return this.encosta(this.feito() + ' Coloquei a ' + nomes.slice(0, -1).join(', a ') + ' e a ' + nomes[nomes.length - 1] + '. ' + (c.modo === 'estruturas' ? 'As estruturas ficam em amarelo até a senhora confirmar.' : this.ondeFica()));
  }
  escolherConf(i, calado) {
    const c = this.s.conf, o = c.lista[i]; this.set({ conf: null });
    // lista que a Doutora pediu ("me dê opções", "adicionar linha no fígado"): continua aberta para "e a quinta"
    if (!calado && c.pedida) setTimeout(() => { if (!this.s.conf) this.set({ conf: { ...c, i: -1 } }); }, 0);
    if (c.modo === 'estruturas' || o.estruturaNova) { const cx = this.ctxLaudo(); if (!cx) return this.diz('Doutora, não tem laudo aberto agora.'); return calado ? this.incluirEstrutura(o.texto, cx, true) : this.incluirEstrutura(o.texto, cx); }
    if (c.substituir) { const cx = this.o.contexto(); if (cx) { const q = MZ.propostasDe(cx.key).find(x => x.id === c.substituir); if (q) { MZ.registrar(cx.key, { acao: 'desfazer', id: q.id, est: q.est || 'Conclusão', tipo: q.tipo, txt: MZ.textoProp(q), ...this.quem() }); MZ.gravarPropostas(cx.key, MZ.propostasDe(cx.key).filter(x => x.id !== q.id)); } } }
    if (c.modo === 'ensinar' && !o.conclusao) { this.motor.aprender(c.chave, this.motor.FR[o.id], c.falou); this.gravarAprendido(); return this.diz('Anotado, Doutora! Quando a senhora disser “' + c.falou + '”, eu uso essa frase.', 'aprendido'); }
    const ctx = this.o.contexto(); if (!ctx || !ctx.L) return this.diz('Doutora, não tem laudo aberto agora.');
    const M = MZ.laudoParaMotor(this.laudoBranch(ctx), ctx.exame);
    if (o.livre) { const ids2 = this.propor([{ tipo: 'conclusao_normal', texto: o.texto, modo: 'auto' }], M, ctx, c.falou); return this.encosta(ids2.length ? 'Adicionado à conclusão: “' + this.curto(o.texto, 90) + '”. ' + this.ondeFica() : 'Doutora, essa conclusão já está no laudo.'); }
    // a escolha da Doutora treina a rede: a escolhida sobe, as que ela recusou descem
    if (!o.conclusao) { const rec = c.lista.slice(0, Math.max(i, c.i + 1)).filter((x, j) => j !== i && !x.conclusao).map(x => x.id); this.motor.treinar(c.falou, M, o.id, rec); this.gravarAprendido(); }
    const ids = this.propor([o.conclusao ? { tipo: 'conclusao', id: o.id, valores: o.valores, ...(c.pedida ? { modo: 'acrescentar' } : {}) } : { tipo: 'frase', id: o.id, valores: o.valores, modo: c.pedida ? 'acrescentar' : 'auto' }], M, ctx, c.falou);   // da lista pedida: acrescenta, não troca
    if (!o.conclusao && c.chave && c.modo !== 'busca') { this.motor.aprender(c.chave, this.motor.FR[o.id], c.falou); this.gravarAprendido(); }
    if (!ids.length) return calado ? null : this.diz('Doutora, essa frase já está no laudo.');
    if (calado) return; this.encosta(this.feito() + ' Pedi para ' + this.descreverPedido(ids, ctx) + '. ' + this.ondeFica() + (c.modo !== 'busca' && !o.conclusao ? ' E já aprendi esse jeito de falar.' : ''), 'aprendido', { festa: Date.now() }); setTimeout(() => this.set({ festa: 0 }), 1700);
  }
  // ---------- escolher paciente e exame pela voz ----------
  // fila de hoje na ordem combinada (a mesma no PC e no celular: chave econ.fila, só os códigos dos atendimentos)
  pacientes() { return MZ.ordenarFila(this.o.pacientes ? this.o.pacientes() : []); }
  // "Mudar a ordem ‹ ›": troca o paciente com o vizinho e grava a ordem para todos os aparelhos
  moverFila(p, d) { const ps = this.pacientes(), i = ps.findIndex(x => x.code === p.code), j = i + d; if (i < 0 || j < 0 || j >= ps.length) return;
    const o = ps.map(x => x.code); [o[i], o[j]] = [o[j], o[i]]; const resto = (MZ.ler('econ.fila') || []).filter(c => !o.includes(c)); MZ.gravar('econ.fila', [...o, ...resto]); this.set({}); if (this.o.mudou) this.o.mudou(); }
  // impressão pelo celular (pedido de 08/12): mesma regra do PC (só depois de confirmado) e o mesmo modelo de folha.
  // Duas saídas: mandar para uma impressora da clínica (o PC/servidor imprime) ou abrir a folha A4 aqui para imprimir/salvar PDF.
  valsImpressao(chip) {
    const s = this.s, c = this.ctxLaudo(), key = c && c.ctx.key, conf = key ? !!this.exameConfirmado(key) : false, pend = key ? MZ.propostasDe(key).length : 0;
    const hs = key ? MZ.historico(key).filter(h => h.acao === 'imprimir') : [], ult = hs[hs.length - 1], pedido = key && (MZ.ler('econ.marina.pedidos') || []).some(p => p.key === key && p.acao === 'imprimir');
    const naFila = key && MZ.filaImpressao().find(x => x.key === key), sel = s.impCel || 0, titulo = /^(.*?) · (.*)$/.exec(c ? c.ctx.rotulo : '') || [];
    return { mzImpTem: !!c, mzImpPode: conf, mzImpNao: !conf, mzImpPend: pend > 0,
      mzImpAviso: pend ? 'Decida ' + (pend === 1 ? 'a sugestão em amarelo' : 'as ' + pend + ' sugestões em amarelo') + ' e confirme o laudo para imprimir.' : 'O laudo só pode ser impresso depois de confirmado.',
      mzImpConfirmar: () => { this.origemAtual = 'manual'; this.confirmarExame(); },
      mzImprimirPC: () => { const cx = this.ctxLaudo(); if (!cx) return; this.origemAtual = 'manual'; if (this.o.onde === 'pc') { if (this.exameConfirmado(cx.ctx.key)) this.imprimirAgora(cx, sel); } else this.mandarParaPC(cx); },
      mzImprimirCel: () => { const cx = this.ctxLaudo(); if (cx) { this.origemAtual = 'manual'; this.saidaCelular(cx, 'imprimir'); } },
      mzPdf: () => { const cx = this.ctxLaudo(); if (cx) { this.origemAtual = 'manual'; this.saidaCelular(cx, 'pdf'); } },
      mzNaFila: !!naFila, mzFilaTxt: naFila ? 'Na fila de impressão do PC desde ' + naFila.quando + '. Qualquer pessoa com acesso no PC pode imprimir.' : '', mzTirarFila: () => key && this.tirarDaFila(key, 'Tirado da fila de impressão pela Doutora'),
      mzFolhaBotao: s.folhaCel === 'pdf' ? 'Salvar PDF' : 'Imprimir',
      mzImpEstado: pedido ? 'Pedido enviado para a clínica. Confira a folha na impressora.' : ult ? ult.txt + ' às ' + ult.em + '.' : '',
      mzFolhaOn: !!s.folhaCel, mzFolhaAbrir: () => this.set({ folhaCel: 'pdf' }), mzFolhaFechar: () => this.set({ folhaCel: false }),
      mzFolhaPaciente: titulo[1] || '', mzFolhaExame: (titulo[2] || '').toUpperCase(),
      mzFolhaLinhas: c ? MZ.textoImpressao(c.ctx.L).map(t => ({ t })) : [], mzFolhaPaginas: c && s.folhaCel ? MZ.paginasLaudo(c.ctx.L) : [],
      mzFolhaImprimir: () => { try { window.print(); } catch (e) {} } };
  }
  // situação igual à da fila da tela Laudos do PC: "Aguardando · 2 exames", "Laudo · 0 de 3 exames prontos"
  progPaciente(p) { const t = p.exames.length, d = p.exames.filter(ex => this.exameConfirmado(p.code + '|' + ex)).length;
    return ['Agendado', 'Confirmado', 'Sem resposta'].includes(p.status) ? p.status + ' · ainda não chegou' : p.status === 'Aguardando' ? 'Aguardando · ' + t + (t === 1 ? ' exame' : ' exames') : p.status + ' · ' + d + ' de ' + t + (t === 1 ? ' exame pronto' : ' exames prontos'); }
  focar(p, ex) {
    const r = this.o.focar ? this.o.focar(p.code, ex) : false; const nome = MZ.curto(p.nome);
    if (r) MZ.gravar('econ.marina.foco', { code: p.code, ex: ex || p.exames[0], de: this.o.onde, t: Date.now() });   // o PC e o celular acompanham
    if (r === 'comecar') return this.diz('Doutora, abri ' + (ex ? ex + ' de ' : '') + nome + ', mas o atendimento ainda não começou. Quer que eu comece agora?', '', { pend: { tipo: 'comecar', code: p.code, nome } });
    if (!r) return this.diz('Doutora, não consegui abrir ' + nome + ' aqui.');
    const exA = ex || p.exames[0], hab = Object.entries(this.estilo().tiradas).filter(([k2, n]) => n >= 3 && k2.startsWith(exA + '|')).map(([k2]) => k2.split('|')[1]);
    if (hab.length) return this.encosta(this.feito() + ' Abri ' + exA + ' de ' + nome + '. A senhora costuma tirar ' + hab.join(' e ') + ' desse exame. Quer que eu tire?', '', { pend: { tipo: 'tirar_habito', ests: hab } });
    this.encosta(this.feito() + ' Abri ' + exA + ' de ' + nome + '. Pode falar.');
  }
  abrirExame(ex) {
    const ctx = this.o.contexto(), ps = this.pacientes();
    const atual = ctx && ps.find(p => ctx.key && ctx.key.startsWith(p.code + '|'));
    if (atual && atual.exames.includes(ex)) return this.focar(atual, ex);
    const outro = ps.find(p => p.exames.includes(ex));
    if (outro) return this.focar(outro, ex);
    return this.diz('Doutora, nenhum paciente de hoje tem ' + ex + '.' + (atual ? ' ' + MZ.curto(atual.nome) + ' tem: ' + atual.exames.join(', ') + '.' : ''));
  }
  selecionar(t, minimo) {
    const ps = this.pacientes(); if (!ps.length) return false;
    const ctx = this.o.contexto(), atual = ctx && ps.find(p => ctx.key && ctx.key.startsWith(p.code + '|')), exAt = ctx && ctx.exame;
    if (/^(proximo exame|exame seguinte|proximo laudo|outro exame)/.test(t)) {
      if (!atual) { this.diz('Doutora, diga primeiro o paciente.'); return true; }
      const i = atual.exames.indexOf(exAt); if (i + 1 >= atual.exames.length) { this.diz('Doutora, esse é o último exame de ' + MZ.curto(atual.nome) + '.'); return true; }
      this.focar(atual, atual.exames[i + 1]); return true; }
    if (/^(exame anterior|voltar o exame|volta o exame)/.test(t)) {
      if (!atual) return false; const i = atual.exames.indexOf(exAt); if (i <= 0) { this.diz('Doutora, esse já é o primeiro exame.'); return true; }
      this.focar(atual, atual.exames[i - 1]); return true; }
    if (/^(proximo paciente|paciente seguinte|proxima paciente)/.test(t)) {
      const i = atual ? ps.indexOf(atual) : -1, p = ps[i + 1];
      if (!p) { this.diz('Doutora, não tem mais ninguém depois na fila de hoje.'); return true; }
      this.focar(p, p.exames[0]); return true; }
    const m = t.match(/^(?:abre|abrir|abra|paciente|vamos para|vai para|ir para|mostra|seleciona|escolhe|laudo|atender|atende|chama)\s+(?:o |a )?(?:laudo |exame |atendimento |paciente )?(?:d[oa] |de |da paciente |do paciente )?(.+)$/);
    if (!m) return false;
    const pal = m[1].split(' ').filter(w => w.length > 2 && !['das', 'dos', 'com', 'para'].includes(w));
    let best = null, bs = 0;
    const parece = (a, b) => a === b || (a.length >= 4 && b.length >= 4 && a.slice(0, 3) === b.slice(0, 3) && MZ.distancia(a, b) <= (Math.max(a.length, b.length) >= 6 ? 2 : 1));
    for (const p of ps) { const nw = this.motor.norm(p.nome).split(' '); const sc = pal.filter(w => nw.some(x => parece(w, x))).length; if (sc > bs) { bs = sc; best = p; } }
    if (!best || bs < (minimo || 1)) return false;   // não é nome de paciente: segue (pode ser "abrir tireoide")
    const ex = best.exames.find(x => m[1].includes(this.motor.norm(x))) || best.exames.find(x => this.motor.tokens(x).some(w => this.motor.tokens(m[1]).includes(w) && !this.motor.tokens(best.nome).includes(w))) || null;
    this.focar(best, ex || best.exames[0]); return true;
  }
  confirmarPend() {
    const p = this.s.pend; if (!p) return;
    if (p.tipo === 'mover_outra') { this.set({ pend: null }); const c = this.ctxLaudo(); if (!c) return this.diz('Doutora, o laudo fechou.');
      const base = { origem: this.o.onde, falou: p.falou, quando: new Date().toTimeString().slice(0, 5) }, id = x => 'o' + x + Date.now().toString(36) + Math.random().toString(36).slice(2, 5);
      this.proporDireto({ id: id(1), tipo: 'tirar', est: p.de, alvo: p.alvo, ...base }, c);
      this.proporDireto({ id: id(2), tipo: 'incluir', est: p.para, nova: p.nova, aposT: p.aposT, antesT: p.antesT, inicio: p.inicio, ...base }, c);
      return this.encosta(this.feito() + ' A frase sai de ' + p.de + ' e entra em ' + p.para + '. São duas sugestões em amarelo. ' + this.ondeFica(), 'local'); }
    if (p.tipo === 'confirmar_exame') { this.set({ pend: null }); return this.confirmarExame(); }
    if (p.tipo === 'imprimir') { this.set({ pend: null }); const c = this.ctxLaudo(); return c ? this.imprimirAgora(c, p.impressora) : this.diz('Doutora, o laudo fechou.'); }
    if (p.tipo === 'conf_est' || p.tipo === 'decidir') { this.set({ pend: null }); const c = this.ctxLaudo(); if (!c) return this.diz('Doutora, o laudo fechou.');
      const ps = MZ.propostasDe(c.ctx.key).filter(x => p.ids.includes(x.id)); ps.forEach(x => { this.visto[x.id] = MZ.assinatura(x); });
      return this.executarDecisao(p.acao || 'confirmar', ps, c, p.tipo === 'conf_est' ? { revisar: p.est } : {}); }
    if (p.tipo === 'finalizar') { this.set({ pend: null }); const r0 = this.o.finalizar(); return this.encosta('Laudo salvo e finalizado com sucesso, Doutora. ' + (r0 || 'Qual é o próximo?')); }
    if (p.tipo === 'tirar_habito') { this.set({ pend: null }); const ctx = this.o.contexto(); if (!ctx || !ctx.L) return this.diz('Doutora, o atendimento precisa estar começado.');
      const M = MZ.laudoParaMotor(this.laudoBranch(ctx), ctx.exame); this.propor(p.ests.map(e2 => ({ tipo: 'remover_estrutura', estrutura: e2 })), M, ctx, 'como de costume');
      return this.encosta(this.feito() + ' Pedi para tirar ' + p.ests.join(' e ') + '. ' + this.ondeFica()); }
    if (p.tipo === 'comecar') { this.set({ pend: null }); if (this.o.comecar) this.o.comecar(p.code); return this.diz('Pronto, Doutora. Comecei o atendimento de ' + p.nome + '. Pode falar.'); }
    return this.confirmarAgenda();
  }
  propor(acoes, M, ctx, cmd) {
    const novas = []; for (const a of acoes) { novas.push(...this.motor.propor(M, a, { origem: this.o.onde, falou: cmd, quando: new Date().toTimeString().slice(0, 5) })); if (a.tipo === 'frase') this.motor.contarUso(this.motor.FR[a.id]); }
    if (!novas.length) return [];
    // nova ordem sobre uma linha que já é sugestão pendente: atualiza a sugestão em vez de empilhar
    let lista = MZ.propostasDe(ctx.key); const entram = [];
    for (const p of novas) {
      if (p.tipo === 'normal') lista = lista.filter(x => !(x.tipo === 'tirar_estrutura' && x.est === p.est));
      if (p.tipo === 'tirar_estrutura') { const n0 = lista.length; lista = lista.filter(x => x.est !== p.est); if (lista.length < n0 && p.estNova !== false && !this.o.contexto().L.ests.some(e => e.nome === p.est)) { entram.push({ id: 'x', atualizou: true }); continue; } }
      const q = (p.tipo === 'trocar' || p.tipo === 'tirar') && lista.find(x => x.est === p.est && x.nova && x.nova.t === p.alvo && (x.tipo === 'trocar' || x.tipo === 'incluir'));
      if (!q) { entram.push(p); continue; }
      if (p.tipo === 'trocar') lista = lista.map(x => x === q ? { ...q, nova: p.nova, falou: p.falou, quando: p.quando, origem: p.origem, novaDaDra: q.novaDaDra || p.novaDaDra } : x);
      else if (q.tipo === 'incluir') lista = lista.filter(x => x !== q);
      else lista = lista.map(x => x === q ? { ...q, tipo: 'tirar', nova: null, falou: p.falou } : x);
      entram.push({ id: q.id, atualizou: true });
    }
    MZ.gravarPropostas(ctx.key, [...lista, ...entram.filter(p => !p.atualizou)]); this.gravarAprendido();
    const quem = { onde: this.o.onde, origem: this.origemAtual || 'texto' }, atuais = MZ.propostasDe(ctx.key);
    novas.forEach((p, i) => { const e = entram[i] || {}, id = e.atualizou ? e.id : p.id, q = atuais.find(x => x.id === id);
      if (q) { MZ.registrar(ctx.key, { acao: e.atualizou ? 'editar' : 'propor', id, est: q.est || 'Conclusão', tipo: q.tipo, txt: MZ.textoProp(q), descricao: MZ.descrever(q), falou: cmd, ...quem }); this.visto[id] = MZ.assinatura(q); }
      if (p.est) MZ.marcarRevisada(ctx.key, p.est, false); });
    this.set({ hist: [...this.s.hist, { tipo: 'prop', key: ctx.key, ids: novas.map(p => p.id) }].slice(-20) });
    if (this.o.mudou) this.o.mudou();
    return novas.map(p => p.id);
  }
  guardarNaBiblioteca(a, exame) {
    const b = MZ.biblioteca();
    if (a.tipo === 'aprender_frase') { (b.frases[a.estrutura] || (b.frases[a.estrutura] = [])).push(a.item); this.motor.adicionarFrase(a.estrutura, a.item); }
    else { const c = this.motor.criarFrase(a.texto, ''); b.conclusoes.push([c.item[1], c.item[2], exame || '']); this.motor.adicionarConclusao(a.texto, exame); }
    MZ.gravar('econ.marina.biblioteca', b); if (this.o.mudou) this.o.mudou();
  }
  // a Dra. confirmou e pediu para a Marina guardar o texto novo (vem do laudo)
  ensinarTexto(texto, est, exame) {
    const nf = this.motor.criarFrase(texto, est || this.motor.estruturaProvavel(texto, exame).estrutura);
    this.guardarNaBiblioteca({ tipo: 'aprender_frase', estrutura: nf.estrutura, item: nf.item }, exame); return nf;
  }
  // "desfaz": volta a última ação deste laudo, qualquer que seja (sugestão, confirmar, rejeitar, editar, botão, revisão,
  // confirmação do exame). Cada "desfaz" vai um passo para trás. Agenda: desfaz a última mudança da agenda.
  ultimaAcao(key) {
    const hs = MZ.historico(key), feitos = new Set(hs.filter(e => e.alvo).map(e => e.alvo)), pend = new Set(MZ.propostasDe(key).map(p => p.id));
    for (let i = hs.length - 1; i >= 0; i--) { const e = hs[i], chave = e.id + '|' + e.acao + '|' + e.ts;
      if (feitos.has(chave) || e.restaura || (e.desfeito && e.acao !== 'propor')) continue;
      if (e.acao === 'propor' || e.acao === 'editar') { if (pend.has(e.id)) return { e, chave }; continue; }
      if (['confirmar', 'rejeitar', 'revisar', 'finalizar'].includes(e.acao)) return { e, chave }; }
    return null;
  }
  desfazer() {
    const h = this.s.hist, u = h[h.length - 1], c = this.ctxLaudo(), ult = c ? this.ultimaAcao(c.ctx.key) : null;
    if (u && u.tipo === 'agenda' && (!ult || (u.ts || 0) > (ult.e.ts || 0))) { MZ.gravar('econ.atend', u.antes); if (this.o.onAgenda) this.o.onAgenda(u.antes); if (this.o.mudou) this.o.mudou();
      return this.diz('Pronto, Doutora. Desfiz a mudança na agenda.', '', { hist: h.slice(0, -1), conf: null }); }
    if (!c) return this.diz('Doutora, não tem nada meu para desfazer.');
    // no app quem desfaz é o banco (um passo por vez); a tela pede e a Marina diz o que voltou
    if (this.o.desfazer) { Promise.resolve(this.o.desfazer(c.ctx.key, { onde: this.o.onde, origem: this.origemAtual || 'texto' })).then(msg => {
      if (this.o.mudou) this.o.mudou(); this.diz(msg ? 'Pronto, Doutora. ' + msg : 'Doutora, não tem nada para desfazer neste laudo.', '', { conf: null, editando: null }); }); return; }
    if (!ult) return this.diz(MZ.historico(c.ctx.key).some(e => e.acao === 'desfazer') ? 'Doutora, já desfiz tudo o que dava neste laudo.' : 'Doutora, não tem nada para desfazer neste laudo.');
    const key = c.ctx.key, e = ult.e, quem = { onde: this.o.onde, origem: this.origemAtual || 'texto' }, nome = e.est || 'Conclusão';
    const reg = (txt, extra) => MZ.registrar(key, { acao: 'desfazer', id: e.id, est: nome, tipo: e.tipo, txt, alvo: ult.chave, ...extra, ...quem });
    const novoId = () => 'r' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5), feito = (msg, extra) => { if (this.o.mudou) this.o.mudou(); return this.diz(msg, '', { conf: null, editando: null, ...(extra || {}) }); };
    if (e.acao === 'propor') { const p = MZ.propostasDe(key).find(x => x.id === e.id); MZ.gravarPropostas(key, MZ.propostasDe(key).filter(x => x.id !== e.id)); reg('Retirou a sugestão: ' + (p ? MZ.textoProp(p) : e.txt));
      return feito('Pronto, Doutora. Retirei a sugestão de ' + nome + ' (“' + this.curto(e.txt || '', 70) + '”).'); }
    if (e.acao === 'editar') { const p = MZ.propostasDe(key).find(x => x.id === e.id);
      if (p && e.antesNova) { MZ.gravarPropostas(key, MZ.propostasDe(key).map(x => x.id === e.id ? { ...x, nova: e.antesNova } : x)); const q = MZ.propostasDe(key).find(x => x.id === e.id); this.visto[e.id] = MZ.assinatura(q); }
      reg('Voltou o texto da sugestão'); return feito('Pronto, Doutora. A sugestão de ' + nome + ' voltou ao texto de antes da edição: “' + this.curto(e.antesNova ? MZ.preencher(e.antesNova) : '', 70) + '”.'); }
    if (e.acao === 'rejeitar') { if (!e.prop) return this.diz('Doutora, essa rejeição é antiga e eu não guardei a sugestão inteira para trazer de volta.');
      const p = { ...e.prop, id: novoId(), quando: new Date().toTimeString().slice(0, 5), falou: 'desfaz' }; delete p.restaura;
      MZ.gravarPropostas(key, [...MZ.propostasDe(key), p]); this.visto[p.id] = MZ.assinatura(p); reg('Voltou a sugestão rejeitada: ' + MZ.textoProp(p), { novaId: p.id });
      MZ.registrar(key, { acao: 'propor', id: p.id, est: nome, tipo: p.tipo, txt: MZ.textoProp(p), descricao: MZ.descrever(p), desfeito: true, ...quem });
      return feito('Pronto, Doutora. Desfiz a rejeição: a sugestão de ' + nome + ' voltou em amarelo (“' + this.curto(MZ.textoProp(p), 70) + '”).'); }
    if (e.acao === 'revisar') { MZ.marcarRevisada(key, nome, false); reg('Tirou a marca de revisada'); return feito('Pronto, Doutora. ' + nome + ' não está mais marcada como revisada.'); }
    if (e.acao === 'finalizar') { reg('Desfez a confirmação do exame'); MZ.registrar(key, { acao: 'reabrir', est: 'Laudo', txt: 'Laudo reaberto (desfazer)', ...quem }); return feito('Pronto, Doutora. Desfiz a confirmação do exame; o laudo voltou a ficar aberto.'); }
    // confirmar: volta o laudo a como estava antes. Se foi a própria Doutora (botão ou decisão), volta direto.
    if (!e.antes) return this.diz('Doutora, não consegui achar como estava antes dessa mudança.');
    const p = MZ.inversa(e, nome, { id: novoId(), origem: this.o.onde, falou: 'desfaz', quando: new Date().toTimeString().slice(0, 5), restaura: e.id });
    MZ.gravarPropostas(key, [...MZ.propostasDe(key), p]); reg('Desfez: ' + (e.txt || ''));
    this.aplicarJa(key, p, quem);
    // era sugestão da Marina: volta para o amarelo (como antes de confirmar). Se foi o botão da Doutora, só volta o laudo.
    if (e.prop && e.prop.falou !== '(botão)' && !e.prop.restaura) { const q = { ...e.prop, id: novoId(), quando: new Date().toTimeString().slice(0, 5) };
      MZ.gravarPropostas(key, [...MZ.propostasDe(key), q]); this.visto[q.id] = MZ.assinatura(q);
      MZ.registrar(key, { acao: 'propor', id: q.id, est: nome, tipo: q.tipo, txt: MZ.textoProp(q), descricao: MZ.descrever(q), desfeito: true, ...quem });
      return feito('Pronto, Doutora. Desfiz a confirmação em ' + nome + ': o laudo voltou a como estava e a sugestão voltou em amarelo (“' + this.curto(MZ.textoProp(q), 60) + '”).'); }
    return feito('Pronto, Doutora. Desfiz a mudança em ' + nome + (e.txt ? ' (“' + this.curto(e.txt, 60) + '”)' : '') + '.');
  }
  confirmarAgenda(fala) {
    const p = this.s.pend; if (!p) return; const antes = this.atend();
    let l = antes.map(x => ({ ...x })), msg = ''; const dias = this.o.dias;
    const agora = '26/11 ' + new Date().toTimeString().slice(0, 5) + ' · Marina (voz da Dra.' + (this.o.onde === 'celular' ? ', celular' : '') + ')';
    for (const a of p.acoes) {
      if (a.tipo === 'agenda_marcar') { const n = Math.max(...l.map(x => Number(x.code.slice(3)))) + 1, code = 'AT-' + String(n).padStart(6, '0');
        const pc = a.pcode || 'PAC-' + String(Math.max(...l.map(x => Number((x.pcode || 'PAC-0').slice(4)))) + 1).padStart(6, '0');
        l.push({ code, day: a.dia, time: a.hora, pcode: pc, name: a.nome, exams: a.exames, pay: 'Particular', status: 'Agendado', urg: !!a.urg, log: [agora + ' marcou'] });
        msg = (a.encaixe ? 'Encaixe confirmado: ' : '') + a.nome + (a.encaixe ? ' agendada para ' : ' marcado(a) para ') + (a.dia === this.o.hoje ? 'hoje' : a.dia === this.o.hoje + 1 ? 'amanhã' : dias[a.dia]) + ' às ' + this.motor.hFala(a.hora) + ', ' + a.exames.join(' e ').toLowerCase() + '.'; }
      else if (a.tipo === 'agenda_obs') { l = l.map(x => x.code === a.code ? { ...x, obs: a.obs, log: [...(x.log || []), agora + ' anotou: ' + a.obs] } : x); msg = fala || 'Observação adicionada.'; }
      else if (a.tipo === 'agenda_bloquear') { const b = MZ.ler('econ.agenda.bloqueios') || []; b.push({ dia: a.dia, de: a.de, ate: a.ate, por: 'Marina (voz da Dra.)' }); MZ.gravar('econ.agenda.bloqueios', b);
        msg = 'Sua agenda de ' + dias[a.dia] + ' está bloqueada das ' + this.motor.hFala(a.de) + ' às ' + this.motor.hFala(a.ate) + '.'; }
      else if (a.tipo === 'agenda_status') { l = l.map(x => x.code === a.code ? { ...x, status: a.status, log: [...(x.log || []), agora + ' mudou o status: ' + x.status + ' → ' + a.status] } : x); const x = l.find(y => y.code === a.code); msg = a.liberar ? 'Horário das ' + this.motor.hFala(x.time) + ' cancelado e liberado novamente na sua agenda.' : x.name + ': agora está ' + a.status + '.'; }
      else if (a.tipo === 'agenda_mudar') { l = l.map(x => x.code === a.code ? { ...x, day: a.dia, time: a.hora, log: [...(x.log || []), agora + ' remarcou para ' + dias[a.dia] + ' ' + a.hora] } : x); const x = l.find(y => y.code === a.code); msg = 'Horário alterado. ' + MZ.curto(x.name) + ' foi para ' + (a.dia === this.o.hoje ? 'hoje' : dias[a.dia]) + ' às ' + this.motor.hFala(a.hora) + '.'; }
    }
    MZ.gravar('econ.atend', l); if (this.o.onAgenda) this.o.onAgenda(l);
    this.encosta(this.feito() + ' ' + msg, 'local', { pend: null, hist: [...this.s.hist, { tipo: 'agenda', antes, ts: Date.now() }].slice(-20) });
  }
  // resumo do laudo (com as mudanças que ainda esperam aprovação)
  dadosResumo() {
    const ctx = this.o.contexto(); if (!ctx || !ctx.L) return null;
    const props = MZ.propostasDe(ctx.key), L = this.laudoBranch(ctx), mo = this.motor.M[ctx.exame] && this.motor.M[ctx.exame][L.mi || 0];
    const vazios = l => (l.t.match(/\{c\d+\}/g) || []).filter(c => !(l.v && l.v[c.slice(1, -1)])).length;
    const rev = MZ.revisadas(ctx.key), nums = MZ.numeros(L);
    const itens = L.ests.map(e => {
      const pend = props.filter(p => p.est === e.nome), alt = e.linhas.filter(l => l.origem && l.origem !== 'modelo'), nv = e.linhas.reduce((t, l) => t + vazios(l), 0);
      const st = pend.length ? ['Esperando aprovação', 'background:#FFF1B8;color:#5A4500'] : alt.length ? ['Alterado', 'background:#E3ECFB;color:#2B4C86'] : nv ? ['Valores em branco', 'background:#FDEBDC;color:#8A4208'] : ['Normal', 'background:#E6F4EA;color:#1E6B3A'];
      return { num: nums[e.nome], revisada: !!rev[e.nome], nome: e.nome, rot: st[0], rotStyle: 'flex:none;font-size:11.5px;font-weight:700;border-radius:999px;padding:2px 9px;' + st[1], nv, temNv: nv > 0,
        linhas: alt.map(l => this.curto(MZ.preencher(l), 120)), temLinhas: alt.length > 0, pend: pend.length };
    });
    const fora = mo ? mo[5].map(x => x[0]).filter(n => !L.ests.some(e => e.nome === n)) : [];
    const nv = itens.reduce((t, i) => t + i.nv, 0);
    const nRev = L.ests.filter(e => rev[e.nome]).length;
    return { ctx, itens, nRev, revTxt: nRev + ' de ' + L.ests.length + ' estruturas revisadas', fora, foraTxt: fora.join(', '), temFora: fora.length > 0, conc: L.conclusao || '—', nMud: props.length, nv,
      rodape: (props.length ? props.length + (props.length === 1 ? ' mudança esperando' : ' mudanças esperando') + ' a sua aprovação' : 'Nada esperando aprovação') + (nv ? ' · ' + nv + (nv === 1 ? ' valor em branco' : ' valores em branco') : '') };
  }
  mostrarResumo() {
    const d = this.dadosResumo(); if (!d) return this.diz('Doutora, não tem laudo aberto agora. Diga o nome do paciente que eu abro.');
    const alt = d.itens.filter(i => i.rot !== 'Normal'), nor = d.itens.filter(i => i.rot === 'Normal').map(i => i.nome);
    let f = 'Doutora, o laudo de ' + d.ctx.rotulo.replace(' · ', ', ') + ': ';
    f += alt.length ? alt.map(i => i.nome + (i.rot === 'Alterado' ? ' alterado' : i.rot === 'Esperando aprovação' ? ' com mudança esperando a senhora' : ' com valor em branco')).join('; ') + '. ' : 'tudo no texto normal. ';
    if (nor.length && alt.length) f += (nor.length > 3 ? nor.length + ' estruturas' : nor.join(', ')) + ' normais. ';
    if (d.temFora) f += 'Fora do laudo: ' + d.fora.join(', ') + '. ';
    f += 'Conclusão: ' + this.curto(d.conc, 120).replace(/[.…]+$/, '') + '. ' + (d.nMud ? 'São ' + d.nMud + (d.nMud === 1 ? ' mudança esperando' : ' mudanças esperando') + ' a sua aprovação.' : '');
    this.encosta(f, '', { resumo: true });
  }
  resumo(L, ctx) {
    const np = MZ.propostasDe(ctx.key).length;
    return 'Doutora, ' + ctx.rotulo + ': ' + L.ests.map(e => e.nome).join(', ') + '. ' + (np ? np + (np === 1 ? ' mudança esperando' : ' mudanças esperando') + ' a sua aprovação. ' : '') + 'Conclusão: ' + (L.conclusao || 'nenhuma ainda');
  }
  // ---------- microfone ----------
  ligarMic() {
    const SR = window.SpeechRecognition || window.webkitSpeechRecognition;
    if (!SR) { this.set({ erroMic: 'Doutora, este navegador não reconhece voz. Use o Chrome ou o Edge, ou digite abaixo.' }); return; }
    if (this.rec) { try { this.rec.onend = null; this.rec.abort(); } catch (e) {} }
    const rec = new SR(); this.rec = rec; this.parar = false; this.inicioMic = Date.now(); this.ouviuAlgo = false;
    rec.lang = 'pt-BR'; rec.interimResults = true; rec.continuous = true;
    rec.onstart = () => { this.rodando = true; };
    rec.onresult = ev => {
      if (Date.now() < (this.falandoAte || 0)) { const ult = ev.results[ev.results.length - 1], fal = ult && this.limparEco(ult[0].transcript);
        if (fal && this.palavras(fal).length >= 2 && this.s.estado === 'falando') { try { window.speechSynthesis.cancel(); } catch (e) {} this.falandoAte = 0; this.set({ estado: 'ouvindo', parcial: fal }); if (ult.isFinal) { this.set({ parcial: '', ouviu: fal }); this.juntarFala(fal); } return; }
        const r = ev.results[ev.results.length - 1]; if (r && r.isFinal) this.set({ ouviu: r[0].transcript + ' (ignorei: eu estava falando)' }); return; }   // é a própria Marina falando
      this.ouviuAlgo = true; let parcial = '';
      for (let i = ev.resultIndex; i < ev.results.length; i++) { const r = ev.results[i]; if (r.isFinal) { const limpo = this.limparEco(r[0].transcript); this.set({ parcial: '', ouviu: limpo === null ? r[0].transcript + ' (era a minha própria voz: ignorei)' : limpo, ...(this.s.erroMic && /internet|parou/.test(this.s.erroMic) ? { erroMic: '' } : {}) }); if (limpo) this.juntarFala(limpo); } else parcial += r[0].transcript; }
      if (parcial) { const pn = this.motor.norm(parcial), le = this.limparEco(parcial);
        if (window.speechSynthesis && window.speechSynthesis.speaking && (/^(marina )?(pare|para|chega|espera|silencio|nao leia)\b/.test(pn) || (le && this.palavras(le).length >= 3 && !/\bdoutora\b/.test(this.motor.norm(le))))) { try { window.speechSynthesis.cancel(); } catch (e) {} this.falandoAte = 0; }   // a Doutora tem prioridade na fala
        this.set({ parcial: ((this.bufFala || '') + ' ' + parcial).trim(), estado: 'ouvindo' }); if (this.tFala) { clearTimeout(this.tFala); this.tFala = setTimeout(() => this.soltarFala(), this.esperaFala()); } } };
    rec.onerror = ev => { const m = { 'not-allowed': 'Doutora, o microfone está bloqueado aqui. Libere no cadeado do navegador (ou abra a página de teste da Marina) e toque em Ouvir.', 'service-not-allowed': 'Doutora, o microfone está bloqueado nesta tela. Abra a página de teste da Marina, ou digite abaixo.', 'no-speech': '', 'aborted': '', 'audio-capture': 'Doutora, não encontrei nenhum microfone ligado.', 'network': 'Doutora, a voz do navegador precisa de internet. Por enquanto, digite abaixo.' };
      let t = m[ev.error] ?? 'O microfone parou. Toque em Ouvir de novo.';
      if (ev.error === 'network') { const ag = Date.now(); this.erRede = (this.erRede || []).filter(x => ag - x < 30000).concat(ag); if (this.erRede.length < 3) t = ''; }   // falha rápida da internet: tenta de novo sem avisar
      if (t) this.set({ erroMic: t }); if (/not-allowed/.test(ev.error)) { this.parar = true; this.set({ ouvindo: false, estado: 'parada' }); } };
    rec.onend = () => { this.rodando = false; if (!this.parar && (this.s.palco || this.s.maosLivres)) { setTimeout(() => { if (!this.parar && !this.rodando) { try { rec.start(); } catch (e) {} } }, 250); return; } this.set({ ouvindo: false, parcial: '', estado: 'parada' }); };
    try { rec.start(); this.set({ ouvindo: true, erroMic: '', estado: 'ouvindo' }); } catch (e) { this.set({ erroMic: 'Não consegui ligar o microfone. Digite abaixo.' }); }
    // vigia: se o reconhecimento cair sozinho, liga de novo; se não chega som nenhum, avisa a Doutora
    clearInterval(this.vigia);
    this.vigia = setInterval(() => {
      if (this.parar) return clearInterval(this.vigia);
      if (!this.rodando) { try { this.rec.start(); } catch (e) {} }
      if (!this.ouviuAlgo && !this.somDetectado && Date.now() - this.inicioMic > 9000 && !this.s.erroMic && this.s.palco)
        this.set({ erroMic: 'Doutora, não estou recebendo som do microfone. Dentro do quadro do protótipo o navegador bloqueia o microfone: abra a página de teste da Marina. Enquanto isso, a senhora pode digitar.' });
    }, 3000);
    this.ligarNivel();
  }
  // não cortar a Doutora (pedido de 07/12): junta os pedaços da fala e só responde depois de ~1,2 s de silêncio
  esperaFala() { return this.o.esperaFala || 1200; }
  juntarFala(txt) {
    const t = this.motor.norm(txt);
    if (/^(marina[, ]+)?(pare|parar|para de falar|espera|espere|aguarda|aguarde|chega|silencio)\b/.test(t)) { this.bufFala = ''; clearTimeout(this.tFala); this.tFala = null; return this.processar(txt, 'voz'); }
    this.bufFala = ((this.bufFala || '') + ' ' + txt).trim(); clearTimeout(this.tFala);
    this.set({ parcial: this.bufFala, estado: 'ouvindo' });
    this.tFala = setTimeout(() => this.soltarFala(), this.esperaFala());
  }
  soltarFala() { const f = this.limparJuntada((this.bufFala || '').trim()); this.bufFala = ''; this.tFala = null; this.set({ parcial: '' }); if (f) this.processar(f, 'voz'); }
  // o microfone pode pegar a voz da Marina junto com a da Doutora (vídeo de 07/12, 22h22: "certinho doutora confirmado em fígado, Marina fígado revisado")
  limparJuntada(f) {
    if (!f) return f; const n = this.motor.norm(f).replace(/[,.;:!?]/g, ' ').replace(/\s+/g, ' ').trim(), ws = n.split(' ');
    // a Doutora não chama a si mesma de "doutora": começo assim é a Marina falando
    const ecoNoComeco = ws.slice(0, 4).includes('doutora') || /^(pronto|prontinho|certinho|feito|desculpe|hum|marquei|separei|parei|coloquei|rejeitei|confirmei|desfiz|tudo bem|que bom|imagina|pois nao|diga|claro)\b/.test(n) && ws.slice(0, 7).includes('doutora');
    const iM = ws.lastIndexOf('marina');
    if (iM > 0 && (ecoNoComeco || ws.length - iM - 1 >= 2)) { const orig = f.split(/\s+/); const k = orig.findIndex((w, i) => i >= iM - 1 && this.motor.norm(w).replace(/[^a-z]/g, '') === 'marina'); return (k >= 0 ? orig.slice(k) : orig.slice(iM)).join(' '); }
    if (ecoNoComeco) {   // tira o pedaço que é a frase dela; o que sobra depois é da Doutora
      const ult = (this.falas || [])[(this.falas || []).length - 1], tem = w => !!ult && (ult.w.has ? ult.w.has(w) : ult.w.includes(w)) || /^(doutora|pronto|prontinho|certinho|feito|desculpe|hum|ok)$/.test(w);
      const orig = f.split(/\s+/); let i = 0; while (i < orig.length && (tem(this.palavras(orig[i])[0] || '') || !(this.palavras(orig[i])[0]))) i++;
      if (ult && i > 0 && i < orig.length && orig.length - i <= 8) return orig.slice(i).join(' ');
      this.set({ ouviu: f + ' (era a minha própria voz: ignorei)' }); return ''; }
    // "…pare, vesícula biliar marcar revisada": vale o que vem depois do último "pare"
    const iP = ws.lastIndexOf('pare'); if (iP > 0 && iP < ws.length - 1) { try { window.speechSynthesis.cancel(); } catch (e) {} return f.split(/\s+/).slice(iP + 1).join(' '); }
    return f;
  }
  // nível da voz da Doutora: faz a Marina e as ondas reagirem enquanto ela fala
  ligarNivel() {
    if (this.nivelOn || !navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) return;
    this.nivelOn = true;
    navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true } }).then(st => {
      const AC = window.AudioContext || window.webkitAudioContext, ac = new AC(), src = ac.createMediaStreamSource(st), an = ac.createAnalyser();
      an.fftSize = 512; src.connect(an); const buf = new Uint8Array(an.fftSize); let suave = 0;
      const passo = () => {
        an.getByteTimeDomainData(buf); let s = 0; for (const b of buf) { const x = (b - 128) / 128; s += x * x; }
        const rms = Math.sqrt(s / buf.length), alvo = Math.min(1, rms * 7); suave = suave * 0.75 + alvo * 0.25;
        if (rms > 0.03) this.somDetectado = true;
        const nv = Date.now() < (this.falandoAte || 0) ? 0.35 + 0.25 * Math.abs(Math.sin(Date.now() / 140)) : suave;   // enquanto ela fala, pulsa com a fala dela
        document.querySelectorAll('.mz-nivel').forEach(el => el.style.setProperty('--nv', nv.toFixed(3)));
        requestAnimationFrame(passo);
      };
      passo();
    }).catch(() => { this.nivelOn = false; });
  }
  desligarMic() { this.parar = true; clearInterval(this.vigia); try { this.rec && this.rec.abort(); } catch (e) {} this.set({ ouvindo: false, parcial: '', estado: 'parada' }); }
  // ---------- valores para a tela ----------
  vals(exemplos) {
    const s = this.s, m = this.motor, ctx = this.o.contexto() || {};
    const FONTE = { local: ['entendi', 'background:#E3F1F0;color:#0B4746'], aprendido: ['aprendido', 'background:#E6F4EA;color:#1E6B3A'] };
    const ap = Object.entries(m.A.aliases), bib = MZ.biblioteca(), nBib = Object.values(bib.frases).reduce((t, v) => t + v.length, 0) + bib.conclusoes.length;
    const props = ctx.key ? MZ.propostasDe(ctx.key) : [], pendTotal = ctx.key ? props.length : Object.values(MZ.propostas()).reduce((t, v) => t + v.length, 0);
    const ult = [...s.conversa].reverse().find(c => c.quem === 'marina');
    const ps = this.pacientes(), atual = ctx.key ? ps.find(p => ctx.key.startsWith(p.code + '|')) : null;
    const chip = on => 'padding:7px 12px;border-radius:999px;font:600 13px Inter,sans-serif;cursor:pointer;min-height:36px;white-space:nowrap;flex:none;transition:transform .15s,box-shadow .15s;' + (on ? 'background:#3BE3EC;color:#06303A;border:1px solid #1A9FA6' : 'background:#fff;color:#12302F;border:1px solid #B9CCCB');
    const est = s.estado;
    return {
      mzFesta: !!s.festa, mzAoVivo: !!s.parcial, mzAoVivoTxt: s.parcial,
      mzEstrVivo: s.parcial ? (m.acharEstrutura(new Set(m.tokens(s.parcial)), null) || '') : '', mzTemEstrVivo: !!(s.parcial && m.acharEstrutura(new Set(m.tokens(s.parcial)), null)),
      mzLigada: !MZ.ler('econ.marina.desligada'), mzDesligada: !!MZ.ler('econ.marina.desligada'), mzLigaTxt: MZ.ler('econ.marina.desligada') ? 'Ativar a Marina' : 'Desligar a Marina (trabalhar manualmente)',
      mzAlternarLigada: () => { const d = !MZ.ler('econ.marina.desligada'); MZ.gravar('econ.marina.desligada', d); if (d) { try { window.speechSynthesis.cancel(); } catch (e) {} } this.set({ conf: null, pend: null, ultima: d ? 'Desligada: não mexo em nada. Toque em ⏻ para eu voltar.' : 'Voltei, Doutora. Pode falar.' }); if (this.o.mudou) this.o.mudou(); },
      mzMaisOn: !!s.mais, mzMaisTxt: s.mais ? 'true' : 'false', mzAlternarMais: () => this.set({ mais: !s.mais }), mzMicMini: s.ouvindo ? 'background:#3BE3EC;color:#06303A;border-color:#3BE3EC' : '',
      mzCheio: s.palco && s.modo !== 'canto', mzCanto: s.palco && s.modo === 'canto', mzExpandir: () => this.set({ modo: 'cheio' }), mzEncostar: () => this.set({ modo: 'canto' }),
      mzComandos: MZ.COMANDOS.map(g => ({ g: g.g, x: g.x.map(z => '“' + z + '”').join('  ·  ') })), mzAjudaOn: !!s.ajuda, mzFecharAjuda: () => this.set({ ajuda: false }),
      mzEdQ: s.edQ || '', mzEdMudaQ: e => this.set({ edQ: e.target.value }), mzBusca: ctx.key ? this.buscaManual(ctx) : [],
      mzBuscaVazia: !!(s.ed && s.ed.tipo !== 'estrutura' && ctx.key && (s.edQ || '').trim().length >= 2 && !this.buscaManual(ctx).length),
      mzBuscaDica: s.ed && /^conc/.test(s.ed.tipo) ? 'Pesquisar nas conclusões da Dra. (2 letras ou mais): cálculo, esteatose…' : 'Pesquisar nas frases da Dra. desta estrutura: esteatose, cisto, nódulo…',
      mzEdVal: s.edVal || '', mzEdMuda: e => this.set({ edVal: e.target.value }), mzEdCancelar: () => this.set({ ed: null, edVal: '' }),
      mzEdSalvar: () => this.editarManual(this.s.ed, this.s.edVal), mzEdTecla: e => { if (e.key === 'Enter') { e.preventDefault && e.preventDefault(); this.editarManual(this.s.ed, (e.target && e.target.value) || this.s.edVal); } if (e.key === 'Escape') this.set({ ed: null }); },
      mzAddEstInicio: () => this.set({ ed: { tipo: 'estrutura', depoisDe: 'inicio' }, edVal: '' }), mzEdEstInicio: !!(s.ed && s.ed.tipo === 'estrutura' && s.ed.depoisDe === 'inicio'),
      mzL: this.dadosLaudo(), mzTemL: !!ctx.key, mzSemL: !ctx.key, mzConfirmarExame: () => { this.origemAtual = 'manual'; this.confirmarExame(); },
      mzHistTodos: ctx.key ? this.itensHistorico(ctx.key, 60) : [], mzTemHist: !!(ctx.key && MZ.historico(ctx.key).length), mzSemHist: !(ctx.key && MZ.historico(ctx.key).length),
      ...(() => { const aba = s.historico ? 'hist' : (s.modo === 'canto' || s.resumo) ? 'laudo' : 'marina', tab = on => 'flex:1;display:flex;flex-direction:column;align-items:center;gap:2px;padding:8px 4px;border:0;background:none;cursor:pointer;font:600 12px Inter,sans-serif;min-height:56px;' + (on ? 'color:#0B6B6A' : 'color:#7A8A89');
        return { mzAbaMarina: aba === 'marina', mzAbaLaudo: aba === 'laudo', mzAbaHist: aba === 'hist', mzTabMarina: tab(aba === 'marina'), mzTabLaudo: tab(aba === 'laudo'), mzTabHist: tab(aba === 'hist'),
          mzIrMarina: () => this.set({ palco: true, modo: 'cheio', resumo: false, historico: false }), mzIrLaudo: () => this.set({ palco: true, modo: 'canto', resumo: true, historico: false }), mzIrHist: () => this.set({ palco: true, historico: true }) }; })(),
      mzHistOn: !!(s.palco && s.historico && ctx.key), mzHist: s.palco && s.historico && ctx.key ? this.itensHistorico(ctx.key, 40) : [], mzFecharHist: () => this.set({ historico: false }),
      mzAbrirHist: () => { const c = this.ctxLaudo(); if (c) this.mostrarHistorico(c); else this.diz('Doutora, não tem laudo aberto agora.'); },
      mzSel: ctx.key ? (MZ.selecao(ctx.key) || '') : '',
      mzResumoOn: !!(s.palco && s.resumo && this.dadosResumo()), mzFecharResumo: () => this.set({ resumo: false }), mzAbrirResumo: () => this.mostrarResumo(),
      mzResumo: (s.palco && s.resumo && this.dadosResumo()) || { itens: [], fora: [], conc: '', rodape: '', ctx: { rotulo: '' } },
      mzResumoTit: s.palco && s.resumo && this.dadosResumo() ? this.dadosResumo().ctx.rotulo : '', mzAprovarTodas: () => this.o.aprovarTudo && this.o.aprovarTudo(),
      mzPalco: s.palco, mzForaPalco: !s.palco, mzChamar: () => this.chamar(), mzDispensar: () => this.dispensar(),
      mzPend: pendTotal, mzTemPend: pendTotal > 0,
      mzFaceOuv: est === 'ouvindo', mzFacePen: est === 'pensando', mzFaceFal: est === 'falando', mzFacePar: !['ouvindo', 'pensando', 'falando'].includes(est),
      mzStatus: { ouvindo: 'Estou ouvindo, Doutora…', pensando: 'Procurando no seu banco…', falando: 'Falando…' }[est] || (s.ouvindo ? 'Estou ouvindo, Doutora…' : 'Toque no microfone para falar'),
      mzUltima: ult ? ult.texto : 'Em que posso ajudar, Doutora?', mzParcial: s.parcial, mzTemParcial: !!s.parcial, mzErroOn: !!s.erroMic, mzErro: s.erroMic,
      mzFoco: ctx.rotulo ? ctx.rotulo : 'Nenhum laudo aberto',
      mzOuvindo: s.ouvindo, mzMic: () => s.ouvindo ? this.desligarMic() : this.ligarMic(), mzMicTxt: s.ouvindo ? 'Pausar' : 'Ouvir',
      mzMicStyle: 'display:flex;align-items:center;gap:6px;padding:8px 14px;border-radius:999px;border:0;cursor:pointer;font:600 13px Inter,sans-serif;min-height:40px;color:#fff;' + (s.ouvindo ? 'background:#C62828' : 'background:#0B6B6A'),
      mzTexto: s.texto, mzMudaTexto: e => this.set({ texto: e.target.value }),
      mzTecla: e => { if (e.key === 'Enter') { const t = (e.target && e.target.value) || this.s.texto; this.set({ texto: '' }); this.processar(t, 'texto'); } },
      mzEnviar: () => { const t = this.s.texto; this.set({ texto: '' }); this.processar(t, 'texto'); },
      mzSempre: !!this.o.sempre, mzComOpcoes: !this.o.sempre, mzEscuta: s.ouvindo ? 'Ouvindo · diga “Marina”' : 'Toque na Marina para liberar o microfone',
      mzMaos: s.maosLivres, mzTogMaos: () => { const v = !s.maosLivres; this.set({ maosLivres: v }); if (v && !s.ouvindo) this.ligarMic(); },
      mzFalar: s.falar, mzTogFalar: () => { if (this.o.sempre) return; try { window.speechSynthesis.cancel(); } catch (e) {} this.set({ falar: !s.falar }); },
      mzConfOn: !!s.conf, mzConf: s.conf ? s.conf.lista.map((o, i) => ({ n: (i + 1) + 'ª', rot: o.conclusao ? 'Conclusão' : (o.estrutura || '') + (o.chave ? ' · ' + o.chave : ''), texto: this.curto(o.texto, 160),
        style: 'flex:none;text-align:left;display:flex;gap:8px;align-items:flex-start;padding:6px 10px;border-radius:9px;font:13px Inter,sans-serif;cursor:pointer;min-height:34px;color:#12302F;' + (i === s.conf.i ? 'background:#FFF6C7;border:2px solid #D4A800' : 'background:#fff;border:1px solid #DDE5E4'),
        pick: () => this.escolherConf(i) })) : [], mzConfNenhuma: () => { this.set({ conf: null }); this.diz('Tudo bem, Doutora. Não mudei nada.'); },
      mzPendOn: !!s.pend, mzPendTxt: s.pend ? (s.pend.tipo === 'finalizar' ? 'Finalizar o laudo agora?' : s.pend.tipo === 'comecar' ? 'Começar o atendimento de ' + s.pend.nome + '?' : s.pend.tipo === 'tirar_habito' ? 'Tirar ' + s.pend.ests.join(' e ') + ' deste exame?' : s.pend.tipo === 'confirmar_exame' ? 'Confirmar o laudo agora?' : s.pend.tipo === 'imprimir' ? 'Imprimir na ' + MZ.IMPRESSORAS[s.pend.impressora || 0] + '?' : s.pend.tipo === 'conf_est' ? 'Confirmar as sugestões de ' + s.pend.est + ' e marcar como revisada?' : s.pend.tipo === 'decidir' ? (s.pend.acao === 'confirmar' ? 'Confirmar' : 'Rejeitar') + ' a sugestão como está agora?' : s.pend.txt) : '', mzSim: () => this.confirmarPend(), mzNao: () => this.diz('Tudo bem, Doutora. Não mudei nada.', '', { pend: null }),
      ...this.valsImpressao(chip),
      mzTemFilaImp: this.o.onde === 'pc' && MZ.filaImpressao().length > 0, mzFilaImpN: MZ.filaImpressao().length,
      mzFilaImp: this.o.onde === 'pc' ? MZ.filaImpressao().map(x => ({ rotulo: x.rotulo, quando: 'pedido ' + (x.de === 'pc' ? 'no PC' : 'pelo celular') + ' às ' + x.quando, imprimir: () => this.imprimirDaFila(x), tirar: () => this.tirarDaFila(x.key, 'Tirado da fila de impressão no PC') })) : [],
      mzTemPacs: ps.length > 0, mzFilaPodeMover: !!atual && ps.length > 1, mzFilaEsq: () => atual && this.moverFila(atual, -1), mzFilaDir: () => atual && this.moverFila(atual, 1),
      mzPacs: ps.map((p, i) => ({ nome: MZ.curto(p.nome), status: p.status, pos: i + 1, prog: this.progPaciente(p), chegou: p.status === 'Aguardando' && !!MZ.horaChegada(p.log), chegouHora: MZ.horaChegada(p.log),
        chegouStyle: 'display:inline-flex;gap:4px;align-items:center;font-weight:600;' + (atual === p ? 'color:#06303A' : 'color:#7A5A00'),
        cardStyle: 'flex:none;text-align:left;padding:7px 12px;border-radius:10px;cursor:pointer;font:14px Inter,sans-serif;min-height:44px;min-width:128px;' + (atual === p ? 'background:#3BE3EC;color:#06303A;border:1px solid #1A9FA6' : ['Agendado', 'Confirmado', 'Sem resposta'].includes(p.status) ? 'background:rgba(255,255,255,0.75);color:#5E6E6D;border:1px dashed #B9CCCB' : 'background:#fff;color:#12302F;border:1px solid #DDE5E4') + (s.parcial && m.norm(s.parcial).includes(m.norm(p.nome.split(' ')[0])) ? ';box-shadow:0 0 0 3px #F2C200' : ''), style: chip(atual === p) + (s.parcial && m.norm(s.parcial).includes(m.norm(p.nome.split(' ')[0])) ? ';box-shadow:0 0 0 3px #F2C200;transform:scale(1.06)' : ''), pick: () => this.focar(p, p.exames[0]) })),
      mzTemExames: !!atual, mzExames: atual ? atual.exames.map(ex => ({ nome: ex, style: chip(ex === ctx.exame) + (s.parcial && m.norm(s.parcial).includes(m.norm(ex).split(' ')[0]) ? ';box-shadow:0 0 0 3px #F2C200;transform:scale(1.06)' : ''), pick: () => this.focar(atual, ex) })) : [],
      mzTemMud: props.length > 0, mzNMud: props.length, mzPodeAprovar: true,
      mzMudancas: props.map(p => this.itemProp(p, ctx)),
      mzVerConversa: s.verConversa, mzTogConversa: () => this.set({ verConversa: !s.verConversa }), mzConversaTxt: s.verConversa ? 'Esconder conversa e aprendizado' : 'Ver conversa e o que aprendi',
      mzConversa: [...s.conversa].reverse().slice(0, 10).map(c => ({ texto: c.texto, temFonte: !!FONTE[c.fonte], fonte: FONTE[c.fonte] ? FONTE[c.fonte][0] : '',
        fonteStyle: 'font-size:10px;font-weight:700;border-radius:999px;padding:1px 6px;' + (FONTE[c.fonte] ? FONTE[c.fonte][1] : ''),
        wrap: 'display:flex;justify-content:' + (c.quem === 'dra' ? 'flex-end' : 'flex-start'),
        style: 'padding:7px 10px;border-radius:10px;font-size:12.5px;line-height:1.4;max-width:92%;' + (c.quem === 'dra' ? (c.ignorado ? 'background:#F1F4F4;color:#7A8A89;font-style:italic' : 'background:#0F3B3A;color:#fff') : 'background:#F3F0FF;color:#1E1A3A') })),
      mzPodeDesfazer: s.hist.length > 0, mzDesfazer: () => this.desfazer(),
      mzExemplos: (exemplos || []).map(t => ({ t, usar: () => this.processar(t, 'texto') })),
      mzNApr: ap.length + nBib, mzResumoBase: m.EXAMES.length + ' exames, ' + m.FR.length + ' frases e ' + m.CO.length + ' conclusões da Doutora.',
      mzLaudosRevisados: this.estilo().laudos, mzRede: (m.A.rede ? m.A.rede.n : 0),
      mzAprendidos: [
        ...Object.entries(m.A.usos || {}).sort((a, b) => b[1] - a[1]).slice(0, 6).map(([k2, n]) => { const e = this.estilo(), exs = Object.entries(e.porExame).filter(([, pe]) => pe[k2]).map(([x]) => x), j = Object.entries(e.juntos[k2] || {}).sort((a, b) => b[1] - a[1])[0];
          return { podeAprender: false, k: 'Banco da Doutora · usada ' + n + 'x · ' + k2.split('|')[0] + (exs.length ? ' · ' + exs.join(', ') : '') + (j ? ' · costuma vir com “' + j[0].split('|')[1].replace(/\{c\d+\}/g, '___').slice(0, 40) + '…”' : ''), v: k2.split('|')[1].replace(/\{c\d+\}/g, '___').slice(0, 110), esquecer: () => { delete m.A.usos[k2]; this.gravarAprendido(); this.set({}); } }; }),
        ...Object.values(this.estilo().novos).filter(n => n.n >= 2).map(n => ({ k: 'A senhora escreveu ' + n.n + ' vezes em ' + n.est + ' (' + n.exame + ')', v: n.texto, podeAprender: true,
          aprender: () => { const nf = this.ensinarTexto(n.texto, n.est, n.exame); delete this.estilo().novos[n.est + '|' + n.texto]; this.gravarAprendido(); this.diz('Anotado, Doutora! Agora “' + nf.item[0] + '” faz parte das suas frases de ' + nf.estrutura + '.', 'aprendido'); },
          esquecer: () => { delete this.estilo().novos[n.est + '|' + n.texto]; this.gravarAprendido(); this.set({}); } })),
        ...Object.entries(this.estilo().pares).flatMap(([k2, p]) => Object.entries(p).filter(([, n]) => n >= 2).map(([c, n]) => ({ k: 'Hábito: com “' + k2.split('|')[1].replace(/\{c\d+\}/g, '___').slice(0, 50) + '…” a senhora conclui (' + n + 'x)', v: c, esquecer: () => { delete this.estilo().pares[k2][c]; this.gravarAprendido(); this.set({}); } }))),
        ...Object.entries(this.estilo().tiradas).filter(([, n]) => n >= 3).map(([k2, n]) => ({ k: 'Hábito: costuma tirar (' + n + 'x)', v: k2.replace('|', ' → '), esquecer: () => { delete this.estilo().tiradas[k2]; this.gravarAprendido(); this.set({}); } })),
        ...Object.entries(bib.frases).flatMap(([e, l]) => l.map((it, i) => ({ podeAprender: false, k: 'Frase nova · ' + e + ' · ' + it[0], v: it[1].replace(/\{c\d+\}/g, '___'), esquecer: () => { const b = MZ.biblioteca(); b.frases[e].splice(i, 1); if (!b.frases[e].length) delete b.frases[e]; MZ.gravar('econ.marina.biblioteca', b); this.montarMotor(); this.set({}); if (this.o.mudou) this.o.mudou(); } }))),
        ...bib.conclusoes.map((c, i) => ({ k: 'Conclusão nova', v: c[0].replace(/\{c\d+\}/g, '___'), esquecer: () => { const b = MZ.biblioteca(); b.conclusoes.splice(i, 1); MZ.gravar('econ.marina.biblioteca', b); this.montarMotor(); this.set({}); } })),
        ...ap.slice(-10).reverse().map(([k, v]) => ({ k: 'Quando a Doutora fala “' + (v.falou || k) + '”', v: v.estrutura + ': ' + v.texto.replace(/\{c\d+\}/g, '___').slice(0, 90), esquecer: () => { delete m.A.aliases[k]; this.gravarAprendido(); this.set({}); } }))],
      mzSemAprendidos: !ap.length && !nBib
    };
  }
}

// Arrastar a linha da direita para a esquerda (celular, como no FatSecret): aparecem "Editar" e "Tirar" por baixo.
// Só no toque; no PC continuam os botões ✎ × ao passar o mouse. Toque fora fecha. Tirar entra direto e "desfaz" volta.
if (typeof document !== 'undefined' && typeof window !== 'undefined' && !window.__mzArrastar) { window.__mzArrastar = true;
  let a = null;
  const larg = f => { const x = f.parentNode && f.parentNode.querySelector('.mzsw-atras'); return x && x.offsetWidth ? x.offsetWidth : 152; };
  const fechar = fora => document.querySelectorAll('.mzsw-frente.aberta').forEach(f => { if (f !== fora) { const b = f.parentNode && f.parentNode.querySelector('.mzsw-fecha'); if (b) b.click(); } });
  document.addEventListener('pointerdown', e => { if (e.pointerType === 'mouse' || !e.target.closest) return;
    if (e.target.closest('.mzsw-atras')) return; const f = e.target.closest('.mzsw-frente'); fechar(f);
    if (!f || e.target.closest('input,button,textarea')) return;
    a = { f, x: e.clientX, y: e.clientY, base: f.classList.contains('aberta') ? -larg(f) : 0, dx: 0, mov: false }; }, { passive: true });
  document.addEventListener('pointermove', e => { if (!a) return; const dx = e.clientX - a.x, dy = e.clientY - a.y;
    if (!a.mov) { if (Math.abs(dy) > 10 && Math.abs(dy) > Math.abs(dx)) { a = null; return; } if (Math.abs(dx) < 8) return; a.mov = true; a.f.classList.add('arrastando'); }
    a.dx = Math.max(-larg(a.f), Math.min(0, a.base + dx)); a.f.style.transform = 'translateX(' + a.dx + 'px)'; }, { passive: true });
  const toca = (f, cls) => { const b = f.parentNode && f.parentNode.querySelector(cls); if (b) b.click(); };
  const soltar = () => { if (!a) return; const f = a.f, w = larg(f), era = a.base < 0; f.classList.remove('arrastando'); f.style.transform = '';
    if (a.mov) { const abre = a.dx < -w / 3; if (abre && !era) toca(f, '.mzsw-abre'); else if (!abre && era) toca(f, '.mzsw-fecha'); } a = null; };
  document.addEventListener('pointerup', soltar); document.addEventListener('pointercancel', soltar);
}
