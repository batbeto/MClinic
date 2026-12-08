// CÓPIA de docs/marina/motor.js para o app (Parte 03) — não editar aqui: mude em docs/marina e copie de novo (o teste docs/marina/testes/ponte.js confere).
// PROTÓTIPO — Marina: entende comandos de voz da Dra. e monta o laudo com os textos dela.
// Motor local (sem internet): só usa frases, palavras-chave e conclusões cadastradas pela médica.
// Quando não tem certeza, a página pode pedir ajuda à IA, que escolhe entre as MESMAS frases (pelo id).
class MarinaMotor {
  constructor(modelos, frases, conclusoes, aprendido) {
    this.M = modelos; this.F = frases; this.C = conclusoes;
    this.A = aprendido || { aliases: {}, usos: {} };
    this.EXAMES = Object.keys(modelos);
    this.STOP = new Set('a o as os de do da dos das e em no na nos nas um uma com por para pra que se ao aos the mede medindo mede-se cm mm centimetros centimetro milimetros milimetro ml cerca tem esta estao ela ele marina doutora dra coloca coloque poe bota escreve escrever quero'.split(' '));
    // Sinônimos falados → palavras dos textos da médica
    this.SIN = { gordura: 'esteatose', gorduroso: 'esteatose', pedra: 'calculo', pedras: 'calculo', calculos: 'calculo', microcalculo: 'microcalculos',
      aumentado: 'aumento', aumentada: 'aumento', grande: 'aumento', reduzido: 'reduzidas', reduzida: 'reduzidas', pequeno: 'reduzidas',
      moderada: 'moderado', grave: 'grave', importante: 'grave', leve: 'leve', discreta: 'discreto', discreto: 'discreto',
      colelitiase: 'calculo vesicula', nefrolitiase: 'calculo renal', litiase: 'calculo', esteatotico: 'esteatose', cisto: 'cistic', cistos: 'cistic', cistico: 'cistic', cistica: 'cistic', mioma: 'nodulo', miomas: 'nodulo', miomatose: 'nodulo miomat', nodulos: 'nodulo', nodulo: 'nodulo', espessada: 'espessadas', espessa: 'espessadas', grossa: 'espessadas' };
    this.GRAU = { 1: 'leve', 2: 'moderado', 3: 'grave', i: 'leve', ii: 'moderado', iii: 'grave' };
    this.ESTR_ALIAS = { 'Rins': ['rim', 'rins', 'renal', 'renais'], 'Fígado': ['figado', 'hepatico', 'hepatica'], 'Vesícula biliar': ['vesicula'],
      'Vias biliares': ['vias', 'coledoco', 'biliares'], 'Pâncreas': ['pancreas'], 'Baço': ['baco'], 'Bexiga': ['bexiga', 'vesical'],
      'Útero': ['utero', 'endometrio', 'miometrio'], 'Ovários': ['ovario', 'ovarios', 'anexo', 'anexos'], 'Tireoide': ['tireoide', 'tireoidiano', 'lobo', 'istmo'],
      'Próstata': ['prostata', 'prostatico'], 'Mamas': ['mama', 'mamas', 'mamaria'], 'Retroperitônio': ['retroperitonio', 'aorta'],
      'Obstétrica': ['feto', 'fetal', 'bebe', 'placenta', 'liquido'] };
    this.ESTRUTURAS = [...new Set([...Object.keys(frases), ...this.EXAMES.flatMap(e => modelos[e].flatMap(m => m[5].map(s => s[0])))])];
    this._idx();
  }
  // ---------- texto ----------
  norm(s) { return String(s || '').toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[–—\-:;!?()"“”/]/g, ' ').replace(/\s+/g, ' ').trim(); }
  numeroPorExtenso(t) {
    const U = { zero: 0, um: 1, uma: 1, dois: 2, duas: 2, tres: 3, quatro: 4, cinco: 5, seis: 6, sete: 7, oito: 8, nove: 9, dez: 10, onze: 11, doze: 12, treze: 13, quatorze: 14, catorze: 14, quinze: 15, dezesseis: 16, dezessete: 17, dezoito: 18, dezenove: 19, vinte: 20, trinta: 30, quarenta: 40, cinquenta: 50 };
    t = t.replace(/\b(vinte|trinta|quarenta|cinquenta) e (um|uma|dois|duas|tres|quatro|cinco|seis|sete|oito|nove)\b/g, (m, a, b) => String(U[a] + U[b]));
    t = t.replace(/\b(zero|um|uma|dois|duas|tres|quatro|cinco|seis|sete|oito|nove|dez|onze|doze|treze|quatorze|catorze|quinze|dezesseis|dezessete|dezoito|dezenove|vinte|trinta|quarenta|cinquenta)\b/g, m => String(U[m]));
    t = t.replace(/(\d+) (virgula|ponto) (\d+)/g, '$1,$3');
    t = t.replace(/(\d+) e meio\b/g, (m, a) => a + ',5');
    return t;
  }
  numeros(t) { return (t.match(/\d+(?:[.,]\d+)?/g) || []).map(n => n.replace('.', ',')); }
  raiz(w) { return w.length > 6 ? w.slice(0, 6) : w; }
  tokens(t) { return this.norm(t).replace(/\{c\d+\}/g, ' ').split(' ').filter(w => w && !this.STOP.has(w) && !/^\d/.test(w) && w.length > 1).flatMap(w => (this.SIN[w] || w).split(' ')).map(w => this.raiz(w)); }
  // Devolve as palavras como a Dra. falou (com acento), para nomes e texto livre
  original(trecho) { const C = { da: 1, das: 1, de: 1, do: 1, dos: 1, e: 1 };
    return trecho.split(' ').filter(Boolean).map(w => { const o = this._orig[w] || w; return C[w] ? w : o.charAt(0).toUpperCase() + o.slice(1); }).join(' '); }
  codigoDe(texto) { const m = this.norm(texto).match(/^([a-z]{1,2}\d{1,2})\b/); return m ? m[1] : null; }
  // ---------- índice das frases da médica ----------
  _idx() {
    this.FR = []; let id = 0;
    for (const [est, lista] of Object.entries(this.F)) for (const x of lista) {
      const chave = x[0] || '', texto = x[1];
      this.FR.push({ id: id++, estrutura: est, chave, texto, campos: x[2] || [], conc: x[3] || '', codigo: this.codigoDe(texto),
        t: new Set([...this.tokens(texto), ...this.tokens(chave), ...this.tokens(x[3] || ''), ...this.tokens(est)]) });
    }
    // linhas dos modelos também são frases conhecidas
    for (const ex of this.EXAMES) for (const mo of this.M[ex]) for (const [est, linhas] of mo[5]) for (const l of linhas) {
      if (this.FR.some(f => f.estrutura === est && f.texto === l[0])) continue;
      this.FR.push({ id: id++, estrutura: est, chave: '', texto: l[0], campos: l[1] || [], codigo: this.codigoDe(l[0]), t: new Set([...this.tokens(l[0]), ...this.tokens(est)]), doModelo: true });
    }
    this.CO = this.C.map((c, i) => ({ id: i, texto: c[0], campos: c[1] || [], exame: c[2] || '', t: new Set(this.tokens(c[0])) }));
    // vocabulário de cada estrutura: em quantas frases dela cada palavra aparece
    this.VOC = {};
    for (const f of this.FR) { const v = this.VOC[f.estrutura] || (this.VOC[f.estrutura] = { n: 0, w: {} }); v.n++; for (const w of f.t) v.w[w] = (v.w[w] || 0) + 1; }
    this.EST_EXAME = {}; for (const ex of this.EXAMES) for (const mo of this.M[ex]) for (const e of mo[5]) (this.EST_EXAME[e[0]] || (this.EST_EXAME[e[0]] = new Set())).add(ex);
  }
  // Associa um texto novo à estrutura mais provável: nome/apelido da estrutura, vocabulário das frases dela e exame aberto
  estruturaProvavel(texto, exame, laudo) {
    const tk = new Set(this.tokens(texto)); let best = null, bs = 0;
    for (const est of this.ESTRUTURAS) {
      const al = new Set([...this.tokens(est), ...(this.ESTR_ALIAS[est] || []).map(w => this.raiz(w))]);
      let s = 0; for (const w of tk) if (al.has(w)) s += 3;
      const v = this.VOC[est]; if (v) for (const w of tk) if (v.w[w]) s += Math.min(1, v.w[w] / Math.max(4, v.n * 0.15));
      if (exame && this.EST_EXAME[est]) s *= this.EST_EXAME[est].has(exame) ? 1.25 : 0.4;
      if (laudo && laudo.estruturas.some(e => e.nome === est)) s *= 1.15;
      if (s > bs) { bs = s; best = est; }
    }
    return { estrutura: best, confianca: bs };
  }
  // Frase nova da Dra.: números viram campos {cN}; palavra-chave sugerida com as palavras mais marcantes
  criarFrase(texto, estrutura) {
    let n = 0; const campos = [];
    let t = String(texto).trim().replace(/\s+/g, ' ');
    t = t.replace(/(\d+(?:[.,]\d+)?)(\s*(cm|mm|ml|cm³|cc|%))?/g, (m, num, esp, un) => { n++; campos.push({ tipo: 'numero', chave: 'c' + n, ...(un ? { unidade: un } : {}) }); return '{c' + n + '}' + (un ? ' ' + un : ''); });
    t = t.charAt(0).toUpperCase() + t.slice(1); if (!/[.!?]$/.test(t)) t += '.';
    const estT = new Set([...this.tokens(estrutura || ''), ...((this.ESTR_ALIAS[estrutura] || []).map(w => this.raiz(w)))]);
    const LADO = new Set(['direito', 'direita', 'esquerdo', 'esquerda', 'bilateral', 'presenca', 'observa', 'nota']);
    const palavras = this.norm(texto).split(' ').filter(w => w.length > 3 && !this.STOP.has(w) && !LADO.has(w) && !/^\d/.test(w) && !estT.has(this.raiz(w)));
    const mapa = {}; String(texto).split(/\s+/).forEach(w => { const k = this.norm(w).replace(/[.,;]$/, ''); if (k) mapa[k] = w.replace(/[.,;!?]$/, ''); });
    const orig = palavras.slice(0, 3).map(w => { const o = mapa[w] || w; return o.charAt(0).toUpperCase() + o.slice(1); });
    return { estrutura, item: [orig.join(' ') || 'Frase da Dra.', t, campos, null] };
  }
  adicionarFrase(estrutura, item) { (this.F[estrutura] || (this.F[estrutura] = [])).push(item); if (!this.ESTRUTURAS.includes(estrutura)) this.ESTRUTURAS.push(estrutura); this._idx(); return this.FR.find(f => f.estrutura === estrutura && f.texto === item[1]); }
  adicionarConclusao(texto, exame) { const c = this.criarFrase(texto, ''); this.C.push([c.item[1], c.item[2], exame || '']); this._idx(); return this.CO[this.CO.length - 1]; }
  conhecimento() {
    const ordem = {}; for (const ex of this.EXAMES) ordem[ex] = this.M[ex][0][5].map(s => s[0]);
    return { exames: this.EXAMES.length, modelos: this.EXAMES.reduce((t, e) => t + this.M[e].length, 0), estruturas: this.ESTRUTURAS.length,
      frases: this.FR.length, chaves: new Set(this.FR.filter(f => f.chave).map(f => f.estrutura + '|' + f.chave)).size,
      comCampos: this.FR.filter(f => f.campos.length).length, conclusoes: this.CO.length, ordem,
      aprendidos: Object.keys(this.A.aliases).length };
  }
  // ---------- laudo ----------
  novoLaudo(exame, modeloIdx) {
    const mo = this.M[exame][modeloIdx || 0];
    return { exame, modelo: mo[0], modeloIdx: modeloIdx || 0, titulo: mo[1], tecnica: mo[2],
      estruturas: mo[5].map(([nome, linhas]) => ({ nome, linhas: linhas.map(l => this.linha(l[0], l[1] || [], [])) })),
      conclusoes: mo[3] ? [this.linha(mo[3], [], [])] : [] };
  }
  linha(texto, campos, valores) { return { texto, campos, valores: campos.map((c, i) => valores[i] || '') }; }
  textoLinha(l) { return l.texto.replace(/\{c(\d+)\}/g, (m, n) => { const i = l.campos.findIndex(c => c.chave === 'c' + n); const v = i >= 0 ? l.valores[i] : ''; return v ? v : '____'; }); }
  sim(a, b) { if (!a.size || !b.size) return 0; let n = 0; for (const x of a) if (b.has(x)) n++; return n / Math.sqrt(a.size * b.size); }
  // Quanto do que a Dra. falou aparece no texto (pesa mais) e quanto do texto foi falado
  cobre(cmd, txt) { if (!cmd.size || !txt.size) return 0; let n = 0; for (const x of cmd) if (txt.has(x)) n++; return 0.75 * n / cmd.size + 0.25 * n / Math.sqrt(txt.size * cmd.size); }
  // ---------- entender ----------
  chaveAlias(t) { return [...new Set(this.tokens(t))].sort().join(' '); }
  acharEstrutura(cmdT, laudo) {
    const nomes = laudo ? [...new Set([...laudo.estruturas.map(e => e.nome), ...this.ESTRUTURAS])] : this.ESTRUTURAS;
    let best = null, bs = 0;
    for (const n of nomes) {
      const al = new Set([...this.tokens(n), ...(this.ESTR_ALIAS[n] || []).map(w => this.raiz(w))]);
      let s = 0; for (const w of cmdT) if (al.has(w)) s++;
      if (laudo && laudo.estruturas.some(e => e.nome === n)) s += s ? 0.5 : 0;
      if (s > bs) { bs = s; best = n; }
    }
    return best;
  }
  acharExame(t) {
    const n = this.norm(t); let best = null, bs = 0;
    for (const ex of this.EXAMES) { const et = this.tokens(ex); const ct = new Set(this.tokens(n)); let s = 0; for (const w of et) if (ct.has(w)) s++;
      const r = Math.max(s / et.length, ct.size ? 0.9 * s / ct.size : 0) + (n.includes(this.norm(ex)) ? 1 : 0); if (r > bs) { bs = r; best = ex; } }
    return bs >= 0.5 ? best : null;
  }
  // Ranking de frases para um comando
  ranquear(cmd, laudo, estrutura) {
    let t = this.norm(this.numeroPorExtenso(this.norm(cmd)));
    t = t.replace(/\bgrau (1|2|3|i|ii|iii)\b/g, (m, g) => this.GRAU[g]);
    const cmdT = new Set(this.tokens(t)), cod = (t.match(/\b([a-z]{1,2}\d{1,2})\b/) || [])[1];
    const est = estrutura || this.acharEstrutura(cmdT, laudo);
    const nums = this.numeros(cod ? t.replace(new RegExp('\\b' + cod + '\\b'), ' ') : t);
    this._unid = /\b(mm|milimetros?)\b/.test(t) ? 'mm' : /\b(cm|centimetros?)\b/.test(t) ? 'cm' : '';
    const noLaudo = new Set(laudo ? laudo.estruturas.map(e => e.nome) : []);
    // palavras de conteúdo: o que a Dra. falou além do nome da estrutura
    const estW = new Set(est ? [...this.tokens(est), ...(this.ESTR_ALIAS[est] || []).map(w => this.raiz(w))] : []);
    const cont = new Set([...cmdT].filter(w => !estW.has(w)));
    const alvoT = cont.size ? cont : cmdT, prim = [...alvoT][0];
    const r = this.FR.map(f => {
      let s = this.cobre(alvoT, f.t);
      if (prim && this.tokens(f.texto.slice(0, 45)).includes(prim)) s += 0.1;
      if (est && f.estrutura === est && this.tokens(f.texto.slice(0, 40)).some(w => estW.has(w))) s += 0.06;
      if (est && f.estrutura === est) s += 0.25; else if (est) s -= 0.15;
      if (noLaudo.has(f.estrutura)) s += 0.05;
      if (cod && f.codigo === cod) s += 1.5;
      if (f.chave) { const ck = this.tokens(f.chave).filter(w => !/\d/.test(w)); if (ck.length && ck.every(w => cmdT.has(w))) s += 0.2; }
      const nCampos = f.campos.filter(c => c.tipo === 'numero').length;
      const nTodos = f.campos.length;
      if (nums.length && (nCampos === nums.length || nTodos === nums.length)) s += 0.12; else if (nums.length && !nTodos) s -= 0.1;
      s += Math.min(0.1, (this.A.usos[f.estrutura + '|' + f.texto] || 0) * 0.02);
      { const pe = this.A.estilo && this.A.estilo.porExame && laudo && this.A.estilo.porExame[laudo.exame]; if (pe && pe[f.estrutura + '|' + f.texto]) s += Math.min(0.12, pe[f.estrutura + '|' + f.texto] * 0.03); }
      return { f, s };
    }).sort((a, b) => b.s - a.s);
    // rede da Marina (uma camada): reordena as melhores candidatas com o que aprendeu das escolhas da Doutora
    const rede = this.A.rede;
    if (rede && rede.n) { const top = r.slice(0, 12); for (const x of top) { x.base = x.s; x.s += this.saidaRede(this.caracteristicas(x.f, x.s, cmdT, est)); } r.splice(0, 12, ...top.sort((a, b) => b.s - a.s)); }
    return { lista: r, est, nums, t };
  }
  // características de uma frase candidata para a rede: semelhança, uso, palavra-chave, estrutura, tamanho
  caracteristicas(f, s, cmdT, est) {
    const ck = f.chave ? this.tokens(f.chave).filter(w => !/\d/.test(w)) : [];
    return [Math.min(1.5, s), Math.log1p(this.A.usos[f.estrutura + '|' + f.texto] || 0) / 3, ck.length && ck.some(w => cmdT.has(w)) ? 1 : 0, est && f.estrutura === est ? 1 : 0, Math.min(1, f.texto.length / 200), f.doModelo ? 1 : 0];
  }
  saidaRede(x) { const w = this.A.rede.w; let z = 0; for (let i = 0; i < x.length; i++) z += w[i] * x[i]; return Math.tanh(z) * 0.4; }
  // treino: a frase que a Doutora escolheu sobe, as que ela recusou descem (gradiente de uma regressão logística)
  treinar(cmd, laudo, idEscolhido, idsRecusados) {
    const rede = this.A.rede || (this.A.rede = { w: [0, 0, 0, 0, 0, 0], n: 0 });
    const t = this.norm(this.numeroPorExtenso(this.norm(cmd))), cmdT = new Set(this.tokens(t)), est = this.acharEstrutura(cmdT, laudo);
    const ex = (id, y) => { const f = this.FR[id]; if (!f) return; const x = this.caracteristicas(f, this.cobre(cmdT, f.t), cmdT, est);
      let z = 0; for (let i = 0; i < x.length; i++) z += rede.w[i] * x[i]; const p = 1 / (1 + Math.exp(-z)), g = (y - p) * 0.3;
      for (let i = 0; i < x.length; i++) rede.w[i] += g * x[i]; };
    ex(idEscolhido, 1); (idsRecusados || []).forEach(id => ex(id, 0)); rede.n++;
  }
  preencher(f, nums) {
    let k = 0; const vals = f.campos.map(c => c.tipo === 'numero' ? (nums[k++] || '') : '');
    // números que sobraram vão para campos de texto (ex.: "O cálculo mede {c1}" → "1,2 cm")
    f.campos.forEach((c, i) => { if (c.tipo !== 'numero' && !vals[i] && nums[k]) vals[i] = nums[k++] + (this._unid ? ' ' + this._unid : ''); });
    const faltam = f.campos.filter((c, i) => !vals[i]).length;
    return { valores: vals, faltam };
  }
  // Devolve { tipo, acoes, resposta, confianca, sugestoes, precisaConfirmar }
  interpretar(cmd, ctx) {
    this._orig = {}; String(cmd).split(/\s+/).forEach(w => { const k = this.norm(w).replace(/[.,]$/, ''); if (k) this._orig[k] = w.replace(/[.,;!?]$/, ''); });
    this._cmd = String(cmd).trim().replace(/^(ok |oi |olá |ola )?marina[,:]? ?/i, '');
    const raw = this.norm(cmd).replace(/^(ok |oi |ola )?marina,? ?/, '');
    if (!raw) return { tipo: 'nada', acoes: [], resposta: 'Não ouvi nada. Pode repetir?', confianca: 0 };
    const t = this.norm(this.numeroPorExtenso(raw));
    if (/^(desfaz|desfazer|volta|voltar|cancela isso|apaga isso)\b/.test(t)) return { tipo: 'desfazer', acoes: [{ tipo: 'desfazer' }], resposta: 'Desfeito.', confianca: 1 };
    if (/^(sim|confirma|confirmo|pode|isso|correto|certo)\b/.test(t)) return { tipo: 'sim', acoes: [{ tipo: 'sim' }], resposta: '', confianca: 1 };
    if (/^(nao|negativo|deixa|esquece)\b/.test(t)) return { tipo: 'nao', acoes: [{ tipo: 'nao' }], resposta: 'Tudo bem, não mudei nada.', confianca: 1 };
    const ehAgenda = ctx.modo === 'agenda' || /^(marca|marcar|agenda|agendar|encaixa|encaixar|desmarca|desmarcar|remarca|remarcar|confirma o|confirmar|quem|quantos|quantas|proximo|proxima|bloqueia|bloquear|libera|tenho)\b|\bchegou\b|\bagenda\b|\bhorario|\bagendamento\b|^(passa|muda|move|cancela|desmarca) (o |a )?(paciente |horario |exame )?(das|de) \d/.test(t);
    if (ehAgenda && ctx.appts) { const a = this.interpretarAgenda(t, ctx); if (a) return a; }
    return this.interpretarLaudo(t, ctx);
  }
  interpretarLaudo(t, ctx) {
    const laudo = ctx.laudo;
    // exame
    let m = t.match(/^(abre|abrir|abra|comeca|comecar|novo laudo|laudo de|laudo da|exame de|exame|vamos fazer|fazer)\s+(?:o |a |um |uma |de |do |da )?(.+)$/);
    if (m) { const ex = this.acharExame(m[2]); if (ex) {
      const mm = m[2].match(/modelo (.+)$/); let mi = 0;
      if (mm) { const alvo = new Set(this.tokens(mm[1])); let bs = 0; this.M[ex].forEach((mo, i) => { const s = this.sim(alvo, new Set(this.tokens(mo[0]))); if (s > bs) { bs = s; mi = i; } }); }
      return { tipo: 'exame', acoes: [{ tipo: 'exame', exame: ex, modelo: mi }], resposta: 'Abri ' + ex + ' (modelo ' + this.M[ex][mi][0] + ').', confianca: 0.95 }; } }
    m = t.match(/^(?:troca|trocar|muda|mudar|usa|usar) (?:para )?(?:o )?modelo (.+)$/);
    if (m && laudo) { const alvo = new Set(this.tokens(m[1])); let bs = 0, mi = -1; this.M[laudo.exame].forEach((mo, i) => { const s = this.sim(alvo, new Set(this.tokens(mo[0]))); if (s > bs) { bs = s; mi = i; } });
      if (mi >= 0) return { tipo: 'exame', acoes: [{ tipo: 'exame', exame: laudo.exame, modelo: mi }], resposta: 'Troquei para o modelo ' + this.M[laudo.exame][mi][0] + '.', confianca: 0.9 }; }
    if (!laudo) return { tipo: 'duvida', acoes: [], resposta: 'Primeiro diga qual exame: por exemplo "abrir abdome total".', confianca: 0 };
    // ler
    if (/^(le|ler|leia|como ficou|resumo)\b/.test(t)) return { tipo: 'ler', acoes: [{ tipo: 'ler' }], resposta: '', confianca: 1 };
    if (/^(pronto|terminei|finaliza|finalizar|laudo pronto)\b/.test(t)) return { tipo: 'pronto', acoes: [{ tipo: 'pronto' }], resposta: 'Laudo marcado como pronto para assinar.', confianca: 1 };
    // conclusão
    m = t.match(/^(?:(?:coloca|coloque|poe|bota|escreve|deixa|muda|troca)\s+(?:na |a |como )?)?(?:a )?conclus(?:ao|oes)\s*(?:e |:|para |pra |como )?\s*(.*)$/);
    if (m) return this.conclusao(m[1], laudo);
    // normal
    m = t.match(/^(.+?)\s+(normal|normais|sem alteracoes|sem alteracao)$/);
    if (m) { const est = this.acharEstrutura(new Set(this.tokens(m[1])), laudo);
      if (est) return { tipo: 'normal', acoes: [{ tipo: 'normal', estrutura: est }], resposta: est + ' voltou ao texto normal do modelo.', confianca: 0.9 }; }
    // apagar o último parágrafo de uma estrutura
    { const mu = t.match(/^(?:apaga|apagar|tira|tirar|remove|remover|exclui) (?:o |a )?(?:ultimo|ultima) (?:paragrafo|linha|frase)(?: da descricao)?(?: d[oa]s?| n[oa]s?)? (.+)$/);
      if (mu) { const est = this.acharEstrutura(new Set(this.tokens(mu[1])), laudo), e = est && laudo.estruturas.find(x => x.nome === est);
        if (!e || !e.linhas.length) return { tipo: 'duvida', acoes: [], confianca: 0, resposta: 'Doutora, não achei essa estrutura no laudo.' };
        const l = e.linhas[e.linhas.length - 1];
        return { tipo: 'remover', acoes: [{ tipo: 'remover_linha', estrutura: e.nome, texto: l.texto }], confianca: 1, resposta: 'Último parágrafo de ' + e.nome + ' removido.' }; } }
    // remover
    m = t.match(/^(tira|tirar|retira|retirar|remove|remover|apaga|apagar|exclui|excluir|sem)\s+(?:a |o |as |os |linha |frase )*(.+)$/);
    if (m) return this.remover(m[2], laudo);
    // exame todo normal
    if (/^(preenche|preencher|deixa|coloca|marca|faz)? ?(o |como |tudo |o exame |o laudo |todo )*(como )?(exame |laudo )?(todo )?normal$|^(exame|laudo|tudo) normal$/.test(t)) {
      const mo = this.M[laudo.exame] && this.M[laudo.exame][laudo.modeloIdx || 0]; if (!mo) return { tipo: 'duvida', acoes: [], confianca: 0, resposta: 'Doutora, não achei o modelo deste exame.' };
      const acoes = mo[5].filter(([est, linhas]) => { const e = laudo.estruturas.find(x => x.nome === est); return !e || e.linhas.length !== linhas.length || e.linhas.some((l, i) => l.texto !== linhas[i][0]); }).map(([est]) => ({ tipo: 'normal', estrutura: est }));
      acoes.push({ tipo: 'conclusao_normal', texto: mo[3] || 'Exame ultrassonográfico dentro dos limites da normalidade.' });
      return { tipo: 'normal_tudo', acoes, confianca: 1, resposta: 'Campos com o padrão normal e conclusão normal.' }; }
    // acrescentar texto livre
    m = t.match(/^(?:texto livre|escreve|escrever|anota|anotar|consideracao|considerar)\s*:?\s*(.+)$/);
    if (m) { let txt = this._cmd.replace(/^(texto livre|escreve|escrever|anota|anotar|considera[çc][ãa]o|considerar)\s*:?\s*/i, '').trim();
      let est = null;
      const mm = txt.match(/^(?:a[ií] |aqui )?(?:na descri[çc][ãa]o |no campo |na parte |no texto )?(?:d[oa]s?|n[oa]s?|em)\s+([^:,–-]+?)\s*[:,–-]\s*(.+)$/i);
      if (mm) { const e2 = this.acharEstrutura(new Set(this.tokens(mm[1])), laudo); if (e2) { est = e2; txt = mm[2].trim(); } }
      if (!est) est = this.acharEstrutura(new Set(this.tokens(m[1])), laudo) || (laudo.estruturas[laudo.estruturas.length - 1] || {}).nome;
      txt = txt.charAt(0).toUpperCase() + txt.slice(1);
      return { tipo: 'livre', acoes: [{ tipo: 'livre', estrutura: est, texto: txt.endsWith('.') ? txt : txt + '.' }], resposta: 'Anotei em ' + est + ' como texto livre (confira a escrita).', confianca: 0.7 }; }
    // ensinar: "quando eu disser X é Y"
    m = t.match(/^quando eu (?:disser|falar)\s+(.+?)\s+(?:e|use|usa|usar|significa|quer dizer|coloca|coloque)\s+(?:a frase |a |o )?(.+)$/);
    if (m) { const R2 = this.ranquear(m[2], laudo), top = R2.lista[0];
      if (!top || top.s < 0.3) return { tipo: 'duvida', acoes: [], confianca: 0, resposta: 'Não achei "' + m[2] + '" nas suas frases. Escolha qual é:', sugestoes: this.sugestoes(R2), ensinar: m[1] };
      const fo = (this._cmd.match(/quando eu (?:disser|falar)\s+(.+?)\s+(?:é|e|use|usa|usar|significa|quer dizer|coloca|coloque)\s/i) || [])[1] || m[1];
      return { tipo: 'ensinar', acoes: [{ tipo: 'ensinar', falou: fo, id: top.f.id }], confianca: 1, resposta: 'Quando a senhora disser “' + fo + '”, eu uso “' + top.f.texto.slice(0, 60) + (top.f.texto.length > 60 ? '…' : '') + '” (' + top.f.estrutura + ').' }; }
    // aprender frase ou conclusão nova
    m = t.match(/^(?:aprende|aprender|guarda|guardar|memoriza|memorizar|salva|salvar)\s+(?:essa |esta |a |uma )?(?:nova )?(conclusao|frase|palavra chave)?\s*:?\s*(.+)$/);
    if (m && m[2]) { const txt0 = this._cmd.replace(/^\S+\s+(?:essa |esta |a |uma )?(?:nova )?(conclus[ãa]o|frase|palavra[- ]chave)?\s*:?\s*/i, '').trim();
      if (m[1] === 'conclusao') return { tipo: 'aprender', acoes: [{ tipo: 'aprender_conclusao', texto: txt0 }], confianca: 1, resposta: 'Guardei a conclusão nova para ' + (laudo.exame || 'todos os exames') + '. Já posso usar: diga "conclusão …".' };
      const mEst = txt0.match(/\s+(?:no|na|em)\s+([^,]+)$/i); let texto = txt0, est = null;
      if (mEst) { const e2 = this.acharEstrutura(new Set(this.tokens(mEst[1])), laudo); const doExame = e2 && (laudo.estruturas.some(x => x.nome === e2) || !this.EST_EXAME[e2] || this.EST_EXAME[e2].has(laudo.exame)); if (doExame) { est = e2; texto = txt0.slice(0, mEst.index); } }
      if (!est) { const ep = this.estruturaProvavel(texto, laudo.exame, laudo);
        // só aprende o que é de laudo: se o texto não tem nada do vocabulário das estruturas, pergunta
        if (ep.confianca < 0.8) return { tipo: 'nao_laudo', acoes: [], confianca: 0, resposta: 'Doutora, eu só guardo textos de laudo, e não reconheci em qual estrutura essa frase entra. Pode repetir com a estrutura no final? Por exemplo: “aprende: … no fígado”.' };
        est = ep.estrutura; }
      const nf = this.criarFrase(texto, est);
      return { tipo: 'aprender', acoes: [{ tipo: 'aprender_frase', estrutura: est, item: nf.item }], confianca: 1,
        resposta: 'Guardei como frase da Dra. em ' + est + ' (palavra-chave "' + nf.item[0] + '"' + (nf.item[2].length ? ', ' + nf.item[2].length + (nf.item[2].length === 1 ? ' valor a preencher' : ' valores a preencher') : '') + '). Diga "' + nf.item[0].toLowerCase() + '" para usar.' }; }
    // corrigir valores: "corrige o rim direito para 11 por 5"
    m = t.match(/^(?:corrige|corrigir|muda|mudar|altera|alterar|ajusta|ajustar|o valor d[oa])\s+(?:o |a |os |as )?(.+?)\s+(?:para|pra)\s+(.+)$/);
    if (m && this.numeros(m[2]).length) { const alvo = new Set(this.tokens(m[1])), est = this.acharEstrutura(alvo, laudo), nums = this.numeros(m[2]);
      let best = null, bs = 0;
      laudo.estruturas.forEach(e => e.linhas.forEach(l => { if (!l.campos.some(c => c.tipo === 'numero')) return; let s = this.cobre(alvo, new Set([...this.tokens(l.texto), ...this.tokens(e.nome)])) + (e.nome === est ? 0.2 : 0) + (l.campos.filter(c => c.tipo === 'numero').length === nums.length ? 0.15 : 0); if (s > bs) { bs = s; best = { e, l }; } }));
      if (best && bs >= 0.35) { let k = 0; const vals = best.l.campos.map((c, i) => c.tipo === 'numero' ? (nums[k++] || best.l.valores[i] || '') : best.l.valores[i] || '');
        return { tipo: 'editar', acoes: [{ tipo: 'valores', estrutura: best.e.nome, texto: best.l.texto, valores: vals }], confianca: Math.min(1, bs), resposta: 'Corrigi os valores em ' + best.e.nome + '.' }; } }
    // trocar palavra: "troca homogênea por heterogênea no fígado"
    m = t.match(/^(?:troca|trocar|substitui|substituir|muda|mudar)\s+(?:a palavra |o |a )?(.+?)\s+(?:por|para|pra)\s+(.+?)(?:\s+(?:no|na|nos|nas|em)\s+(.+))?$/);
    if (m) { const de = m[1], para = m[2], estN = m[3] ? this.acharEstrutura(new Set(this.tokens(m[3])), laudo) : null;
      const rx = new RegExp('\\b' + de.replace(/[.*+?^${}()|[\]\\]/g, '') + '\\b');
      for (const e of laudo.estruturas) { if (estN && e.nome !== estN) continue;
        for (const l of e.linhas) { const nt = this.norm(l.texto); const mm = nt.match(rx);
          if (mm) { const ini = mm.index, oDe = l.texto.substr(ini, de.length), oPara = (this._orig[para.split(' ')[0]] ? para.split(' ').map(w => this._orig[w] || w).join(' ') : para);
            const novo = l.texto.slice(0, ini) + (oDe.charAt(0) === oDe.charAt(0).toUpperCase() && /[a-zà-ú]/i.test(oDe.charAt(0)) ? oPara.charAt(0).toUpperCase() + oPara.slice(1) : oPara) + l.texto.slice(ini + oDe.length);
            return { tipo: 'editar', acoes: [{ tipo: 'editar_texto', estrutura: e.nome, texto: l.texto, novo }], confianca: 0.9, resposta: 'Troquei "' + oDe + '" por "' + oPara + '" em ' + e.nome + '.' }; } } }
      // não achou a palavra: "troca a frase do baço por baço aumentado" → frase nova na estrutura citada
      const estDe = estN || this.acharEstrutura(new Set(this.tokens(de)), laudo);
      if (estDe) { const r2 = this.interpretarLaudo(this.norm(estDe + ' ' + para), ctx); if (r2.tipo === 'frase') { r2.resposta = r2.resposta.replace(/^Coloquei/, 'Troquei'); return r2; } }
    }
    // conclusão: acrescentar
    m = t.match(/^(?:acrescenta|adiciona|inclui)\s+(?:na |a |à )?conclus(?:ao|oes)\s*:?\s*(.+)$/);
    if (m) { const r = this.conclusao(m[1], laudo); r.acoes.forEach(a => a.modo = 'acrescentar'); return r; }
    // frase (padrão)
    const forcarNova = /^(acrescenta|acrescentar|adiciona|adicionar|inclui|incluir|mais)\b/.test(t);
    const alias = this.A.aliases[this.chaveAlias(t.replace(/\bgrau (1|2|3)\b/g, (x, g) => this.GRAU[g]))];
    const R = this.ranquear(t, laudo);
    let top = R.lista[0], seg = R.lista[1];
    if (alias) { const f = this.FR.find(x => x.estrutura === alias.estrutura && x.texto === alias.texto); if (f) { top = { f, s: 9 }; seg = { s: 0 }; } }
    if (!top || top.s < 0.3) return { tipo: 'duvida', acoes: [], resposta: 'Não achei esse texto nos seus modelos. Escolha uma opção ou diga de outro jeito.', confianca: Math.max(0, top ? top.s : 0), sugestoes: this.sugestoes(R) };
    const p = this.preencher(top.f, R.nums);
    const conf = alias ? 1 : Math.max(0, Math.min(1, top.s - (seg ? seg.s : 0) * 0.5));
    const acao = { tipo: 'frase', id: top.f.id, estrutura: top.f.estrutura, valores: p.valores, modo: forcarNova ? 'acrescentar' : 'auto', chaveFalada: this.chaveAlias(t) };
    let resp = (top.f.chave ? top.f.chave + ': ' : '') + 'coloquei em ' + top.f.estrutura + '.';
    if (p.faltam) resp += ' Falta ' + p.faltam + (p.faltam === 1 ? ' valor' : ' valores') + ' (em laranja).';
    return { tipo: 'frase', acoes: [acao], resposta: resp.charAt(0).toUpperCase() + resp.slice(1), confianca: conf, sugestoes: conf < 0.45 ? this.sugestoes(R) : [], porAlias: !!alias };
  }
  sugestoes(R) { const vist = new Set(); return R.lista.filter(x => { const k = x.f.estrutura + x.f.texto; if (vist.has(k)) return false; vist.add(k); return true; }).slice(0, 4)
    .map(x => ({ id: x.f.id, estrutura: x.f.estrutura, chave: x.f.chave, texto: x.f.texto, valores: this.preencher(x.f, R.nums).valores })); }
  conclusao(resto, laudo) {
    if (!resto || /^(normal|normais)$/.test(resto)) { const mo = this.M[laudo.exame][laudo.modeloIdx];
      return { tipo: 'conclusao', acoes: [{ tipo: 'conclusao_normal', texto: mo[3] }], resposta: 'Conclusão normal do modelo.', confianca: 0.9 }; }
    const t = resto.replace(/\bgrau (1|2|3)\b/g, (x, g) => this.GRAU[g]);
    const ct = new Set(this.tokens(t)), nums = this.numeros(t);
    const r = this.CO.map(c => ({ c, s: this.cobre(ct, c.t) })).sort((a, b) => b.s - a.s);
    if (!r[0] || r[0].s < 0.25) return { tipo: 'duvida', acoes: [], resposta: 'Não achei essa conclusão. Escolha uma ou diga de outro jeito.', confianca: 0,
      sugestoes: r.slice(0, 4).map(x => ({ conclusao: true, id: x.c.id, texto: x.c.texto, valores: [] })) };
    const c = r[0].c; let k = 0; const vals = c.campos.map(cp => cp.tipo === 'numero' ? (nums[k++] || '') : '');
    return { tipo: 'conclusao', acoes: [{ tipo: 'conclusao', id: c.id, valores: vals }], resposta: 'Conclusão: ' + c.texto.slice(0, 70) + (c.texto.length > 70 ? '…' : ''), confianca: Math.min(1, r[0].s),
      sugestoes: r[0].s < 0.45 ? r.slice(0, 4).map(x => ({ conclusao: true, id: x.c.id, texto: x.c.texto, valores: [] })) : [] };
  }
  remover(alvo, laudo) {
    const at = new Set(this.tokens(alvo));
    const est = laudo.estruturas.find(e => { const al = new Set([...this.tokens(e.nome), ...(this.ESTR_ALIAS[e.nome] || []).map(w => this.raiz(w))]); return [...at].every(w => al.has(w)) && at.size; });
    if (est && !/linha|frase/.test(alvo)) return { tipo: 'remover', acoes: [{ tipo: 'remover_estrutura', estrutura: est.nome }], resposta: 'Tirei ' + est.nome + ' do laudo.', confianca: 0.9 };
    if (/^(ultima|a ultima)/.test(alvo)) return { tipo: 'remover', acoes: [{ tipo: 'remover_ultima' }], resposta: 'Tirei a última linha que coloquei.', confianca: 0.9 };
    let best = null, bs = 0;
    laudo.estruturas.forEach((e, ei) => e.linhas.forEach((l, li) => { const s = this.sim(at, new Set([...this.tokens(l.texto), ...this.tokens(e.nome)])) + (l.origem && l.origem !== 'modelo' ? 0.15 : 0); if (s > bs) { bs = s; best = { ei, li, e, l }; } }));
    if (!best || bs < 0.3) return { tipo: 'duvida', acoes: [], resposta: 'Não achei o que tirar. Diga o nome da estrutura ou parte da frase.', confianca: 0 };
    return { tipo: 'remover', acoes: [{ tipo: 'remover_linha', estrutura: best.e.nome, texto: best.l.texto }], resposta: 'Tirei de ' + best.e.nome + ': "' + best.l.texto.slice(0, 60) + '…"', confianca: Math.min(1, bs) };
  }
  // Aplica uma ação de laudo (sem alterar o original). Devolve { laudo, marcado: {estrutura, idx} }
  aplicar(laudo, a) {
    const L = JSON.parse(JSON.stringify(laudo)); let marcado = null;
    const achaEst = nome => { let e = L.estruturas.find(x => x.nome === nome); if (!e) { e = { nome, linhas: [] }; L.estruturas.push(e); } return e; };
    if (a.tipo === 'frase') {
      const f = this.FR[a.id], e = achaEst(f.estrutura), nova = this.linha(f.texto, f.campos, a.valores || []);
      let idx = -1;
      if (a.modo !== 'acrescentar') { const ft = new Set(this.tokens(f.texto)); let bs = 0;
        e.linhas.forEach((l, i) => { const s = this.sim(ft, new Set(this.tokens(l.texto))) + (this.codigoDe(l.texto) && this.codigoDe(l.texto) === f.codigo ? 1 : 0); if (s > bs) { bs = s; idx = i; } });
        if (bs < 0.34) idx = -1; }
      if (idx >= 0) { e.linhas[idx] = nova; marcado = { estrutura: e.nome, idx, trocou: true }; }
      else { e.linhas.push(nova); marcado = { estrutura: e.nome, idx: e.linhas.length - 1, trocou: false }; }
    } else if (a.tipo === 'livre') { const e = achaEst(a.estrutura); e.linhas.push(this.linha(a.texto, [], [])); marcado = { estrutura: e.nome, idx: e.linhas.length - 1 }; }
    else if (a.tipo === 'normal') { const mo = this.M[L.exame][L.modeloIdx]; const s = mo[5].find(x => x[0] === a.estrutura);
      const e = achaEst(a.estrutura); e.linhas = s ? s[1].map(l => this.linha(l[0], l[1] || [], [])) : (this.F[a.estrutura] || []).filter(x => !x[0]).slice(0, 3).map(x => this.linha(x[1], x[2] || [], [])); marcado = { estrutura: e.nome, idx: 0 }; }
    else if (a.tipo === 'remover_estrutura') L.estruturas = L.estruturas.filter(e => e.nome !== a.estrutura);
    else if (a.tipo === 'remover_linha') { const e = L.estruturas.find(x => x.nome === a.estrutura); if (e) { const i = e.linhas.findIndex(l => l.texto === a.texto); if (i >= 0) e.linhas.splice(i, 1); } }
    else if (a.tipo === 'conclusao' || a.tipo === 'conclusao_normal') {
      const c = a.tipo === 'conclusao' ? this.CO[a.id] : { texto: a.texto, campos: [] };
      const nova = this.linha(c.texto, c.campos, a.valores || []);
      const normal = L.conclusoes.findIndex(x => /normal|limites da normalidade/i.test(x.texto));
      if (a.tipo === 'conclusao_normal') L.conclusoes = [nova];
      else if (normal >= 0) L.conclusoes[normal] = nova; else L.conclusoes.push(nova);
      marcado = { estrutura: '__conclusao', idx: L.conclusoes.indexOf(nova) };
    }
    return { laudo: L, marcado };
  }
  // ---------- propostas (como um branch: o laudo só muda quando a Dra. aprova) ----------
  linhaL(texto, campos, valores) { const v = {}; (campos || []).forEach((c, i) => { if (valores && valores[i]) v[c.chave] = String(valores[i]); }); return { t: texto, c: campos || [], v }; }
  propor(laudo, a, extra) {
    const base = { id: 'p' + Date.now().toString(36) + Math.random().toString(36).slice(2, 6), ...(extra || {}) };
    if (a.tipo === 'frase') {
      const f = this.FR[a.id], nova = this.linhaL(f.texto, f.campos, a.valores);
      const e = laudo.estruturas.find(x => x.nome === f.estrutura);
      if (!e) return [{ ...base, tipo: 'incluir', est: f.estrutura, estNova: true, nova, chave: f.chave }];
      let idx = -1;
      if (a.modo !== 'acrescentar') { const ft = new Set(this.tokens(f.texto)); let bs = 0;
        e.linhas.forEach((l, i) => { const s = this.sim(ft, new Set(this.tokens(l.texto))) + (this.codigoDe(l.texto) && this.codigoDe(l.texto) === f.codigo ? 1 : 0); if (s > bs) { bs = s; idx = i; } });
        if (bs < 0.34) idx = -1; }
      if (idx >= 0 && e.linhas[idx].texto === f.texto && !f.campos.length) return [];
      return idx >= 0 ? [{ ...base, tipo: 'trocar', est: e.nome, alvo: e.linhas[idx].texto, nova, chave: f.chave }] : [{ ...base, tipo: 'incluir', est: e.nome, nova, chave: f.chave }];
    }
    if (a.tipo === 'livre') return [{ ...base, tipo: 'incluir', est: a.estrutura, estNova: !laudo.estruturas.some(x => x.nome === a.estrutura), nova: this.linhaL(a.texto, [], []), novaDaDra: true }];
    if (a.tipo === 'normal') { const mo = this.M[laudo.exame] && this.M[laudo.exame][laudo.modeloIdx || 0]; const s = mo && mo[5].find(x => x[0] === a.estrutura);
      const linhas = s ? s[1].map(l => this.linhaL(l[0], l[1] || [], [])) : (this.F[a.estrutura] || []).filter(x => !x[0]).slice(0, 3).map(x => this.linhaL(x[1], x[2] || [], []));
      return [{ ...base, tipo: 'normal', est: a.estrutura, linhas, estNova: !laudo.estruturas.some(x => x.nome === a.estrutura) }]; }
    if (a.tipo === 'remover_estrutura') return [{ ...base, tipo: 'tirar_estrutura', est: a.estrutura }];
    if (a.tipo === 'remover_linha') return [{ ...base, tipo: 'tirar', est: a.estrutura, alvo: a.texto }];
    if (a.tipo === 'valores') { const e = laudo.estruturas.find(x => x.nome === a.estrutura), l = e && e.linhas.find(x => x.texto === a.texto);
      return l ? [{ ...base, tipo: 'trocar', est: a.estrutura, alvo: a.texto, nova: this.linhaL(l.texto, l.campos, a.valores) }] : []; }
    if (a.tipo === 'editar_texto') { const e = laudo.estruturas.find(x => x.nome === a.estrutura), l = e && e.linhas.find(x => x.texto === a.texto);
      return l ? [{ ...base, tipo: 'trocar', est: a.estrutura, alvo: a.texto, nova: this.linhaL(a.novo, l.campos.filter(c => a.novo.includes('{' + c.chave + '}')), l.valores) }] : []; }
    if (a.tipo === 'conclusao' || a.tipo === 'conclusao_normal') {
      const c = a.tipo === 'conclusao' ? this.CO[a.id] : { texto: a.texto, campos: [] };
      return [{ ...base, tipo: 'conclusao', modo: a.tipo === 'conclusao_normal' ? (a.modo || 'trocar') : (a.modo || 'auto'), nova: this.linhaL(c.texto, c.campos, a.valores) }];
    }
    return [];
  }
  aprender(chaveFalada, f, falou) { if (!chaveFalada) return; this.A.aliases[chaveFalada] = { estrutura: f.estrutura, texto: f.texto, chave: f.chave, falou: falou || chaveFalada }; }
  contarUso(f) { const k = f.estrutura + '|' + f.texto; this.A.usos[k] = (this.A.usos[k] || 0) + 1; }
  // ---------- agenda ----------
  acharPessoa(t, appts, dia) {
    const ct = new Set(this.norm(t).split(' ').filter(w => w.length > 2 && !this.STOP.has(w)));
    let best = null, bs = 0;
    for (const a of appts) { if (a.status === 'Cancelado') continue; const nt = this.norm(a.name).split(' ').filter(w => w.length > 2); let s = 0; for (const w of nt) if (ct.has(w)) s++;
      if (s && a.day === dia) s += 0.5; if (s > bs) { bs = s; best = a; } }
    return bs >= 1 ? best : null;
  }
  lerDia(t, hoje) {
    const D = ['segunda', 'terca', 'quarta', 'quinta', 'sexta', 'sabado', 'domingo'];
    if (/\bdepois de amanha\b/.test(t)) return hoje + 2; if (/\bamanha\b/.test(t)) return hoje + 1; if (/\bhoje\b/.test(t)) return hoje;
    for (let i = 0; i < 7; i++) if (new RegExp('\\b' + D[i]).test(t)) return i;
    const m = t.match(/\bdia (\d{1,2})\b/); if (m) return Number(m[1]) - 23; // semana do protótipo: 23/11 = segunda
    return null;
  }
  lerHora(t) {
    { const mm = t.match(/\b(\d{1,2})h(\d{2})\b/); if (mm) return String(mm[1]).padStart(2, '0') + ':' + mm[2]; }
    let m = t.match(/\b(?:as |a )?(\d{1,2})(?::| h | horas? e | e )(\d{2})\b/) || t.match(/\b(?:as )?(\d{1,2}):(\d{2})\b/);
    if (m) return String(m[1]).padStart(2, '0') + ':' + m[2];
    m = t.match(/\b(?:as |a )?(\d{1,2}) e meia\b/); if (m) return String(m[1]).padStart(2, '0') + ':30';
    m = t.match(/\bas (\d{1,2})\b/) || t.match(/\b(\d{1,2}) ?(?:h|hs|horas?)\b/); if (m) return String(m[1]).padStart(2, '0') + ':00';
    return null;
  }
  hFala(h) { const [a, b] = h.split(':').map(Number); return a + 'h' + (b ? String(b).padStart(2, '0') : ''); }
  minutos(h) { const [a, b] = h.split(':').map(Number); return a * 60 + b; }
  hhmm(n) { return String(Math.floor(n / 60)).padStart(2, '0') + ':' + String(n % 60).padStart(2, '0'); }
  interpretarAgenda(t, ctx) {
    const { appts, hoje, dias } = ctx, nomeDia = d => dias[d] || ('dia ' + (d + 23) + '/11');
    const quando = d => d === hoje ? 'Hoje' : d === hoje + 1 ? 'Amanhã' : nomeDia(d);
    const doDia = d => appts.filter(a => a.day === d && !['Cancelado', 'Faltou'].includes(a.status)).sort((a, b) => a.time.localeCompare(b.time));
    const curto = n => { const w = n.split(' '); const c = new Set(['da', 'das', 'de', 'do', 'dos']); const s = w.slice(1).find(x => !c.has(x.toLowerCase())); return w[0] + (s ? ' ' + s : ''); };
    const ex = a => a.exams.join(' e ').toLowerCase();
    const BLOQ = ctx.bloqueios || [];
    // como está a agenda
    if (/^(como (ta|esta|e que ta|anda) (a )?(minha )?agenda|(a )?minha agenda|agenda de (hoje|amanha)|como esta o dia|como ta o dia|quantos pacientes|quantas pacientes|quantos (tem|temos)|quem falta)/.test(t)) {
      const d = this.lerDia(t, hoje) ?? hoje, l = doDia(d), rest = l.filter(a => !['Finalizou'].includes(a.status)), prox = rest.find(a => a.status === 'Aguardando') || rest[0];
      if (!l.length) return { tipo: 'agenda_info', acoes: [], confianca: 1, resposta: quando(d) + ' a senhora não tem pacientes agendados, Doutora.' };
      return { tipo: 'agenda_info', acoes: [], confianca: 1, resposta: quando(d) + ' a senhora tem ' + l.length + (l.length === 1 ? ' paciente agendado' : ' pacientes agendados') + (d === hoje ? ', ' + (l.length - rest.length) + ' já ' + (l.length - rest.length === 1 ? 'finalizado' : 'finalizados') : '') + '.' + (prox ? ' O próximo é às ' + this.hFala(prox.time) + ' com ' + curto(prox.name) + ', ' + ex(prox) + (prox.status === 'Aguardando' ? '. Já está aguardando na recepção.' : '.') : ' Não falta mais ninguém.') }; }
    // primeiro horário
    if (/(primeiro horario|primeiro exame|primeiro paciente|primeira paciente|comeca a que horas|comeco que horas)/.test(t)) {
      const d = this.lerDia(t, hoje) ?? hoje, a = doDia(d)[0];
      return { tipo: 'agenda_info', acoes: [], confianca: 1, resposta: a ? quando(d) + ' o seu primeiro exame é às ' + this.hFala(a.time) + ': ' + curto(a.name) + ', ' + ex(a) + '.' : quando(d) + ' não tem ninguém agendado, Doutora.' }; }
    // horário livre
    if (/(horario livre|horarios livres|tem (alguma )?vaga|janela livre|tempo livre|algum buraco|algum horario vago|horario vago)/.test(t)) {
      const d = this.lerDia(t, hoje) ?? hoje, tarde = /tarde/.test(t), manha = /manha/.test(t);
      const turnos = tarde ? [[13 * 60, 18 * 60]] : manha ? [[8 * 60, 12 * 60]] : [[8 * 60, 12 * 60], [13 * 60, 18 * 60]];
      const ocup = doDia(d).map(a => [this.minutos(a.time), this.minutos(a.time) + 20 * Math.max(1, a.exams.length)]);
      BLOQ.filter(b => b.dia === d).forEach(b => ocup.push([this.minutos(b.de), this.minutos(b.ate)]));
      const livres = [];
      for (const [i0, f0] of turnos) { let c = i0; for (const [a, b] of ocup.filter(o => o[1] > i0 && o[0] < f0).sort((x, y) => x[0] - y[0])) { if (a - c >= 20) livres.push([c, a]); c = Math.max(c, b); } if (f0 - c >= 20) livres.push([c, f0]); }
      const txt = livres.slice(0, 3).map(([a, b]) => 'das ' + this.hFala(this.hhmm(a)) + ' às ' + this.hFala(this.hhmm(b)));
      return { tipo: 'agenda_info', acoes: [], confianca: 1, resposta: livres.length ? 'Sim, Doutora. ' + quando(d) + (tarde ? ' à tarde' : manha ? ' de manhã' : '') + ' a senhora tem ' + (livres.length === 1 ? 'uma janela livre ' : 'janelas livres ') + txt.join(', ') + '.' : 'Doutora, ' + quando(d).toLowerCase() + (tarde ? ' à tarde' : '') + ' está tudo ocupado.' }; }
    // bloquear agenda
    let mb = t.match(/^(?:bloqueia|bloquear|fecha|fechar|tranca) (?:a )?(?:minha )?agenda (?:de |da |do |na |no )?(.*?)\s*(?:a partir d[ao]s?|depois d[ao]s?|das|desde as)\s+(\S+(?: e meia)?)(?:\s+(?:ate|as) (?:as )?(\S+))?/);
    if (mb) { const d = this.lerDia(mb[1] || t, hoje) ?? hoje, de = this.lerHora('as ' + mb[2]) || '14:00', ate = mb[3] ? (this.lerHora('as ' + mb[3]) || '18:00') : '18:00';
      const conflito = doDia(d).filter(a => a.time >= de && a.time < ate);
      return { tipo: 'agenda', acoes: [{ tipo: 'agenda_bloquear', dia: d, de, ate }], confianca: 0.9, precisaConfirmar: true,
        resposta: 'Bloquear a agenda de ' + nomeDia(d) + ' das ' + this.hFala(de) + ' às ' + this.hFala(ate) + '?' + (conflito.length ? ' Atenção: ' + conflito.map(a => curto(a.name) + ' às ' + this.hFala(a.time)).join(', ') + (conflito.length === 1 ? ' está marcado' : ' estão marcados') + ' nesse período e ' + (conflito.length === 1 ? 'continua' : 'continuam') + ' na agenda.' : ' Não há pacientes nesse período.') + ' Diga "sim".' }; }
    // achar o agendamento pelo horário ("o paciente das 11h")
    const porHora = (txt, d) => { const h = this.lerHora(txt); if (!h) return null; const l = doDia(d).filter(a => a.time === h); return l.length ? l[0] : null; };
    let mh = t.match(/^(?:passa|muda|move|troca|remarca|joga) (?:o |a )?(?:paciente |horario |exame |agendamento )?(?:d[ao]s? |de )(\S+(?: e meia)?)(?: de (hoje|amanha))? (?:para|pra) (?:as )?(\S+(?: e meia)?)/);
    if (mh) { const d = mh[2] === 'amanha' ? hoje + 1 : hoje, a = porHora('as ' + mh[1], d), nh = this.lerHora('as ' + mh[3]);
      if (!a) return { tipo: 'agenda_info', acoes: [], confianca: 1, resposta: 'Doutora, não achei ninguém às ' + mh[1] + ' ' + (d === hoje ? 'hoje' : 'amanhã') + '.' };
      return { tipo: 'agenda', acoes: [{ tipo: 'agenda_mudar', code: a.code, dia: d, hora: nh }], confianca: 0.9, precisaConfirmar: true, resposta: 'Passar ' + curto(a.name) + ' das ' + this.hFala(a.time) + ' para as ' + this.hFala(nh) + '? Diga "sim".' }; }
    mh = t.match(/^(?:cancela|desmarca|libera) (?:o |a )?(?:horario|paciente|agendamento|exame)? ?(?:d[ao]s? |de )(\S+(?: e meia)?)(?: de (hoje|amanha))?/);
    if (mh && /\d/.test(mh[1])) { const d = mh[2] === 'amanha' ? hoje + 1 : hoje, a = porHora('as ' + mh[1], d);
      if (!a) return { tipo: 'agenda_info', acoes: [], confianca: 1, resposta: 'Doutora, não tem ninguém marcado às ' + mh[1] + '.' };
      return { tipo: 'agenda', acoes: [{ tipo: 'agenda_status', code: a.code, status: 'Cancelado', liberar: true }], confianca: 0.9, precisaConfirmar: true, resposta: 'Cancelar o horário das ' + this.hFala(a.time) + ' (' + curto(a.name) + ') e liberar na agenda? Diga "sim".' }; }
    mh = t.match(/^(?:adiciona|coloca|poe|anota|bota|acrescenta) (?:uma |1 )?(?:observacao|obs|nota|anotacao) (?:no|na|para o|pro) (?:agendamento|horario|paciente|exame)? ?(?:d[ao]s? |de )?(\S+(?: e meia)?) (?:dizendo que |dizendo |que |:)?(.+)$/);
    if (mh) { const a = porHora('as ' + mh[1], hoje) || this.acharPessoa(mh[1], appts, hoje);
      if (!a) return { tipo: 'agenda_info', acoes: [], confianca: 1, resposta: 'Doutora, não achei esse agendamento.' };
      let obs = (this._cmd.match(/(?:dizendo que|dizendo|que|:)\s*(.+)$/i) || [])[1] || mh[2]; obs = obs.charAt(0).toUpperCase() + obs.slice(1);
      return { tipo: 'agenda', acoes: [{ tipo: 'agenda_obs', code: a.code, obs }], confianca: 0.9, precisaConfirmar: false, resposta: 'Observação “' + obs + '” adicionada ao agendamento das ' + this.hFala(a.time) + ' (' + curto(a.name) + ').' }; }
    if (/^(quem e o proximo|proximo|proxima|quem e a proxima|quem vem agora)/.test(t)) {
      const prox = appts.filter(a => a.day === hoje && ['Aguardando', 'Confirmado', 'Agendado', 'Sem resposta'].includes(a.status)).sort((a, b) => (b.status === 'Aguardando') - (a.status === 'Aguardando') || a.time.localeCompare(b.time))[0];
      const cur = n => { const w = n.split(' '), c = new Set(['da', 'das', 'de', 'do', 'dos']), s2 = w.slice(1).find(x => !c.has(x.toLowerCase())); return w[0] + (s2 ? ' ' + s2 : ''); };
      return { tipo: 'agenda_info', acoes: [], confianca: 1, resposta: prox ? 'É ' + cur(prox.name) + ', para ' + prox.exams.join(' e ').toLowerCase() + ', às ' + this.hFala(prox.time) + '.' + (prox.status === 'Aguardando' ? ' Já está aguardando na recepção.' : ' Ainda não chegou.') : 'Não há mais ninguém hoje, Doutora.' };
    }
    if (/^(quantos|quantas|como esta a agenda|agenda de hoje|quem falta)/.test(t)) {
      const d = this.lerDia(t, hoje) ?? hoje, l = appts.filter(a => a.day === d && a.status !== 'Cancelado');
      const falta = l.filter(a => a.status !== 'Finalizou');
      return { tipo: 'agenda_info', acoes: [], confianca: 1, resposta: nomeDia(d) + ': ' + l.length + ' atendimentos, ' + falta.length + ' ainda não finalizaram' + (falta.length ? ' (' + falta.map(a => a.name.split(' ')[0] + ' ' + a.time).join(', ') + ').' : '.') };
    }
    let m = t.match(/^(?:marca|marcar|agenda|agendar|encaixa|encaixar)\s+(?:a |o |um |uma |para |pra )?(?:paciente |o paciente |a paciente )?(.+)$/);
    if (m) {
      const resto = m[1], dia = this.lerDia(resto, hoje) ?? hoje, hora = this.lerHora(resto);
      const exames = this.EXAMES.filter(ex => { const n = this.norm(ex); return resto.includes(n); });
      if (!exames.length) { const ex = this.acharExame(resto.split(/\b(?:para|pra|de|exame)\b/).slice(1).join(' ')); if (ex) exames.push(ex); }
      const nome = resto.split(/\b(hoje|amanha|depois|segunda|terca|quarta|quinta|sexta|sabado|domingo|dia \d|as \d|a \d|\d{1,2}h|\d{1,2}:\d|para|pra|exame|de urgencia|urgencia)\b/)[0].trim()
        ; const nomeBonito = this.original(nome);
      const urg = /urgencia/.test(t), encaixe = /^encaix/.test(t);
      if (!nome || !hora) return { tipo: 'duvida', acoes: [], confianca: 0.2, resposta: 'Para marcar preciso do nome e do horário. Ex.: "marcar Carla Souza amanhã às 9 abdome total".' };
      const pal = this.norm(nome).split(' ').filter(w => w.length > 2 && !['das', 'dos', 'com'].includes(w));
      const existente = appts.find(a => { const nw = this.norm(a.name).split(' '); return pal.length && pal.every(w => nw.includes(w)); }) || null;
      const a = { tipo: 'agenda_marcar', encaixe, nome: existente ? existente.name : nomeBonito, pcode: existente ? existente.pcode : null, dia, hora, exames: exames.length ? exames : ['(exame a definir)'], urg };
      return { tipo: 'agenda', acoes: [a], confianca: 0.85, precisaConfirmar: true,
        resposta: (encaixe ? 'Encaixar ' : 'Marcar ') + a.nome + (existente ? '' : ' (paciente novo)') + ' ' + (dia === hoje ? 'hoje' : dia === hoje + 1 ? 'amanhã' : 'em ' + nomeDia(dia)) + ' às ' + this.hFala(hora) + ', ' + a.exames.join(' e ').toLowerCase() + (urg ? ', como URGÊNCIA' : '') + '? Diga "sim" para confirmar.' };
    }
    m = t.match(/^(?:desmarca|desmarcar|cancela|cancelar)\s+(?:a |o )?(.+)$/);
    if (m) { const p = this.acharPessoa(m[1], appts, hoje); if (!p) return { tipo: 'duvida', acoes: [], confianca: 0, resposta: 'Não achei esse paciente na agenda.' };
      return { tipo: 'agenda', acoes: [{ tipo: 'agenda_status', code: p.code, status: 'Cancelado' }], confianca: 0.85, precisaConfirmar: true, resposta: 'Cancelar ' + p.name + ' (' + nomeDia(p.day) + ', ' + p.time + ')? Diga "sim" para confirmar.' }; }
    m = t.match(/^(?:remarca|remarcar|muda|mudar|passa|passar|troca|trocar)\s+(?:a |o )?(.+?)\s+(?:para|pra)\s+(.+)$/);
    if (m) { const p = this.acharPessoa(m[1], appts, hoje); if (!p) return { tipo: 'duvida', acoes: [], confianca: 0, resposta: 'Não achei esse paciente na agenda.' };
      const dia = this.lerDia(m[2], hoje) ?? p.day, hora = this.lerHora(m[2]) || p.time;
      return { tipo: 'agenda', acoes: [{ tipo: 'agenda_mudar', code: p.code, dia, hora }], confianca: 0.85, precisaConfirmar: true, resposta: 'Passar ' + p.name + ' de ' + nomeDia(p.day) + ' ' + p.time + ' para ' + nomeDia(dia) + ' ' + hora + '? Diga "sim" para confirmar.' }; }
    m = t.match(/^(?:confirma|confirmar)\s+(?:a |o )?(.+)$/) || t.match(/^(.+?)\s+confirmou\b/);
    if (m) { const p = this.acharPessoa(m[1], appts, hoje); if (p) return { tipo: 'agenda', acoes: [{ tipo: 'agenda_status', code: p.code, status: 'Confirmado' }], confianca: 0.9, precisaConfirmar: true, resposta: 'Marcar ' + p.name + ' como Confirmado? Diga "sim".' }; }
    m = t.match(/^(?:chegou\s+(?:a |o )?(.+)|(.+?)\s+chegou\b.*)$/);
    if (m) { const p = this.acharPessoa(m[1] || m[2], appts, hoje); if (p && p.status === 'Aguardando') return { tipo: 'agenda_info', acoes: [], confianca: 1, resposta: p.name + ' já está marcado(a) como Aguardando.' };
    if (p) return { tipo: 'agenda', acoes: [{ tipo: 'agenda_status', code: p.code, status: 'Aguardando' }], confianca: 0.9, precisaConfirmar: true, resposta: 'Marcar a chegada de ' + p.name + ' (Aguardando)? Diga "sim".' }; }
    return null;
  }
}
if (typeof module !== 'undefined') module.exports = MarinaMotor;
