// CÓPIA de docs/marina/voz.js para o app (Parte 08) — não editar aqui: mude em docs/marina e copie de novo (o teste docs/marina/testes/voz.js confere).
// Econcenter — a voz da Marina: a Dora (Parte 08). Gratuita e sem terceiros: o modelo Kokoro-82M (Apache 2.0, voz pf_dora)
// roda no próprio aparelho (onnxruntime-web, MIT). Nada do que a Marina fala sai do aparelho.
//   PC (WebView2): os arquivos ficam na pasta do usuário (o app baixa uma vez e confere o SHA-256).
//   Celular: os arquivos vêm do serviço na nuvem da clínica (que baixa uma vez e confere o SHA-256).
// Texto → fonemas: o léxico (voz/lexico.json, gerado com o espeak-ng por gerar_lexico_voz.py) cobre o vocabulário dos laudos
// e da Marina; nomes e palavras novas passam pelas regras do português do Brasil abaixo.
// Uso: const voz = EconVoz.criar({ ort, arquivo, mjs }); await voz.pronta(); voz.falar('Pronto!', { fim });
(function (raiz) {
  'use strict';
  const TAXA = 24000;
  const VOCAB = {";":1,":":2,",":3,".":4,"!":5,"?":6,"—":9,"…":10,"\"":11,"(":12,")":13,"“":14,"”":15," ":16,"̃":17,"ʣ":18,"ʥ":19,"ʦ":20,"ʨ":21,"ᵝ":22,"ꭧ":23,"A":24,"I":25,"O":31,"Q":33,"S":35,"T":36,"W":39,"Y":41,"ᵊ":42,"a":43,"b":44,"c":45,"d":46,"e":47,"f":48,"h":50,"i":51,"j":52,"k":53,"l":54,"m":55,"n":56,"o":57,"p":58,"q":59,"r":60,"s":61,"t":62,"u":63,"v":64,"w":65,"x":66,"y":67,"z":68,"ɑ":69,"ɐ":70,"ɒ":71,"æ":72,"β":75,"ɔ":76,"ɕ":77,"ç":78,"ɖ":80,"ð":81,"ʤ":82,"ə":83,"ɚ":85,"ɛ":86,"ɜ":87,"ɟ":90,"ɡ":92,"ɥ":99,"ɨ":101,"ɪ":102,"ʝ":103,"ɯ":110,"ɰ":111,"ŋ":112,"ɳ":113,"ɲ":114,"ɴ":115,"ø":116,"ɸ":118,"θ":119,"œ":120,"ɹ":123,"ɾ":125,"ɻ":126,"ʁ":128,"ɽ":129,"ʂ":130,"ʃ":131,"ʈ":132,"ʧ":133,"ʊ":135,"ʋ":136,"ʌ":138,"ɣ":139,"ɤ":140,"χ":142,"ʎ":143,"ʒ":147,"ʔ":148,"ˈ":156,"ˌ":157,"ː":158,"ʰ":162,"ʲ":164,"↓":169,"→":171,"↗":172,"↘":173,"ᵻ":177};

  // ------------------------------------------------------------------ regras pt-BR (palavras fora do léxico)
const V = 'aeiouáéíóúâêôãõàü';
const vog = c => !!c && V.includes(c);
const ACENTO = { 'á': 'a', 'é': 'ɛ', 'í': 'i', 'ó': 'ɔ', 'ú': 'u', 'â': 'ɐ', 'ê': 'e', 'ô': 'o', 'à': 'a', 'ü': 'u' };
const NASAL = { a: 'ɐ̃', 'â': 'ɐ̃', 'á': 'ɐ̃', e: 'eɪ', 'ê': 'eɪ', 'é': 'eɪ', i: 'i', 'í': 'i', o: 'o', 'ô': 'o', 'ó': 'o', u: 'ũ', 'ú': 'ũ' };

function nucleosDe(w) {
  const n = []; let i = 0;
  while (i < w.length) {
    const c = w[i];
    if (!vog(c) || (c === 'u' && /[qg]/.test(w[i - 1] || '') && /[eiéíêa-o]/.test(w[i + 1] || '') && vog(w[i + 1]))) { i++; continue; }
    let j = i + 1;
    const p = w[j] || '';
    if (/[ãõ]/.test(c) && /[oe]/.test(p)) j++;
    else if (/[iu]/.test(p) && !/[iuíú]/.test(c) && !/[áéíóú]/.test(p) && !(/[mnrlz]/.test(w[j + 1] || '') && !vog(w[j + 2])) && w.slice(j + 1, j + 3) !== 'nh') j++;
    n.push([i, j]); i = j;
  }
  return n;
}
function tonica(w, nuc) {
  let k = nuc.findIndex(n => /[áéíóúâêô]/.test(w.slice(n[0], n[1])));
  if (k >= 0) return k;
  k = nuc.findIndex(n => /[ãõ]/.test(w.slice(n[0], n[1])));
  if (k >= 0) return k;
  if (nuc.length < 2) return 0;
  return /([aeo]s?|am|em|ens)$/.test(w) ? nuc.length - 2 : nuc.length - 1;
}
function palavra(w0) {
  const w = w0.toLowerCase().replace(/[^a-zà-ü]/g, '');
  if (!w) return '';
  const nuc = nucleosDe(w), t = tonica(w, nuc), ini = nuc[t] ? nuc[t][0] : -1, fimTon = nuc[t] ? nuc[t][1] : -1;
  const fim = w.length;
  let out = '', i = 0;
  while (i < fim) {
    const c = w[i], p = w[i + 1] || '', pp = w[i + 2] || '', a = w[i - 1] || '';
    if (i === ini) out += 'ˈ';
    if (vog(c)) {
      const naTonica = i >= ini && i < fimTon;
      if (c === 'u' && /[qg]/.test(a) && vog(p)) { if (!/[eiéíê]/.test(p)) out += 'w'; i++; continue; }
      if (c === 'ã' && p === 'o') { out += 'ɐ̃ʊ̃'; i += 2; continue; }
      if (c === 'ã' && p === 'e') { out += 'ɐ̃ɪ̃'; i += 2; continue; }
      if (c === 'õ' && p === 'e') { out += 'õɪ̃'; i += 2; continue; }
      if (c === 'ã') { out += 'ɐ̃'; i++; continue; }
      if (c === 'õ') { out += 'õ'; i++; continue; }
      // nasal: vogal + m/n antes de consoante (ou no fim)
      if (/[mn]/.test(p) && !vog(pp) && pp !== 'h' && NASAL[c]) {
        out += NASAL[c] + (/[pb]/.test(pp) ? 'm' : 'ŋ'); i += 2; continue;
      }
      // semivogal: segundo elemento do ditongo
      if (vog(a) && /[iu]/.test(c) && !/[iuíú]/.test(a) && !(i === ini)) { out += c === 'i' ? 'ɪ' : (a === 'o' ? 'w' : 'ʊ'); i++; continue; }
      if (ACENTO[c]) { out += ACENTO[c]; i++; continue; }
      const final = i === fim - 1 || (i === fim - 2 && p === 's');
      if (!naTonica && /[iu]/.test(c) && vog(p) && (i + 2 >= fim || (i + 3 === fim && pp === 's'))) { out += c === 'i' ? 'j' : 'w'; i++; continue; }
      if (!naTonica && final) { out += { a: 'æ', e: 'y', o: 'ʊ', i: 'i', u: 'u' }[c]; i++; continue; }
      out += c; i++; continue;
    }
    const ei = /[eiéíêy]/.test(p);
    switch (c) {
      case 'c': if (p === 'h') { out += 'ʃ'; i += 2; continue; } out += ei ? 's' : 'k'; break;
      case 'ç': out += 's'; break;
      case 'q': out += 'k'; break;
      case 'g': out += ei ? 'ʒ' : 'ɡ'; break;
      case 'j': out += 'ʒ'; break;
      case 'h': break;
      case 'l': if (p === 'h') { out += 'ʎ'; i += 2; continue; } out += vog(p) ? 'l' : 'ʊ'; break;
      case 'n': if (p === 'h') { out += 'ɲ'; i += 2; continue; } out += 'n'; break;
      case 'm': out += 'm'; break;
      case 'r':
        if (p === 'r') { out += 'x'; i += 2; continue; }
        if (i === 0 || /[nls]/.test(a)) out += 'x';
        else if (/[bcdfgkptv]/.test(a)) out += 'r';
        else if (!p) out += 'r';
        else if (!vog(p)) out += 'ɾə';
        else out += 'ɾ';
        break;
      case 's': if (p === 's') { out += 's'; i += 2; continue; } out += (vog(a) && vog(p)) ? 'z' : 's'; break;
      case 'x': out += i === 0 ? 'ʃ' : (i === 1 && a === 'e' && vog(p)) ? 'z' : (vog(a) && vog(p)) ? 'ks' : (!p ? 'ks' : 'ʃ'); break;
      case 'z': out += !p ? 's' : 'z'; break;
      case 't': case 'd': {
        const palatal = p === 'i' || p === 'í' || (p === 'e' && (i === fim - 2 || (pp === 's' && i === fim - 3)));
        out += c === 't' ? (palatal ? 'tʃ' : 't') : (palatal ? 'dʒ' : 'd'); break;
      }
      case 'y': out += 'i'; break;
      default: out += c;
    }
    i++;
  }
  return out;
}

  // ------------------------------------------------------------------ texto → palavras faladas
  const UN = ['zero', 'um', 'dois', 'três', 'quatro', 'cinco', 'seis', 'sete', 'oito', 'nove', 'dez', 'onze', 'doze', 'treze', 'quatorze', 'quinze', 'dezesseis', 'dezessete', 'dezoito', 'dezenove'];
  const DZ = ['', '', 'vinte', 'trinta', 'quarenta', 'cinquenta', 'sessenta', 'setenta', 'oitenta', 'noventa'];
  const CT = ['', 'cento', 'duzentos', 'trezentos', 'quatrocentos', 'quinhentos', 'seiscentos', 'setecentos', 'oitocentos', 'novecentos'];
  function porExtenso(n) {
    n = Math.floor(n); if (n < 20) return UN[n];
    if (n < 100) return DZ[Math.floor(n / 10)] + (n % 10 ? ' e ' + UN[n % 10] : '');
    if (n === 100) return 'cem';
    if (n < 1000) return CT[Math.floor(n / 100)] + (n % 100 ? ' e ' + porExtenso(n % 100) : '');
    if (n < 1e6) { const m = Math.floor(n / 1000), r = n % 1000; return (m === 1 ? 'mil' : porExtenso(m) + ' mil') + (r ? (r < 100 || r % 100 === 0 ? ' e ' : ' ') + porExtenso(r) : ''); }
    return String(n).split('').map(d => UN[+d]).join(' ');
  }
  const UNIDADES = { cm: 'centímetros', mm: 'milímetros', ml: 'mililitros', kg: 'quilos', g: 'gramas', 'cm³': 'centímetros cúbicos', 'cm3': 'centímetros cúbicos', '%': 'por cento', 'mhz': 'megahertz' };
  function normalizar(t) {
    return String(t)
      .replace(/\bDra\.?(?=\s|$)/g, 'Doutora').replace(/\bDr\.?(?=\s|$)/g, 'Doutor')
      .replace(/\b([A-Z]{2,3})-0*(\d+)(?:-(\d+))?\b/g, '')   // códigos (AT-000123): não lê
      .replace(/(\d+)º/g, (_, n) => (['', 'primeiro', 'segundo', 'terceiro', 'quarto', 'quinto', 'sexto', 'sétimo', 'oitavo', 'nono', 'décimo'][+n] || n))
      .replace(/(\d+)ª/g, (_, n) => (['', 'primeira', 'segunda', 'terceira', 'quarta', 'quinta', 'sexta', 'sétima', 'oitava', 'nona', 'décima'][+n] || n))
      .replace(/\b(\d{1,2}):(\d{2})\b/g, (_, h, m) => porExtenso(+h) + (+m ? ' e ' + porExtenso(+m) : ' horas'))
      .replace(/(\d+)\s*[x×]\s*(?=\d)/g, '$1 por ')
      .replace(/(\d+),(\d+)/g, (_, a, b) => porExtenso(+a) + ' vírgula ' + (b.length > 1 && b[0] === '0' ? b.split('').map(d => UN[+d]).join(' ') : porExtenso(+b)))
      .replace(/\d+/g, n => porExtenso(+n))
      .replace(/(\S)\s*(cm³|cm3|cm|mm|ml|kg|mhz|%)(?![a-zà-ü])/gi, (_, a, u) => a + ' ' + UNIDADES[u.toLowerCase()])
      .replace(/[–—]/g, ', ').replace(/[“”"«»]/g, '').replace(/\s+/g, ' ').trim();
  }

  /** Texto → fonemas do Kokoro. lexico: { palavra: fonemas }. */
  function fonemas(texto, lexico) {
    const partes = normalizar(texto).match(/[A-Za-zÀ-ÖØ-öø-ÿ]+|[.,!?;:…]/g) || [];
    let s = '';
    for (const p of partes) {
      if (/^[.,!?;:…]$/.test(p)) { s = s.replace(/ $/, '') + p + ' '; continue; }
      const w = p.toLowerCase();
      s += ((lexico && lexico[w]) || palavra(w)) + ' ';
    }
    return [...s.trim()].filter(c => c in VOCAB).join('');
  }
  const tokens = f => [...f].map(c => VOCAB[c]).filter(x => x !== undefined);

  /** Em pedaços que cabem no modelo (até ~400 fonemas), cortando nas frases. */
  function pedacos(f) {
    const frases = f.match(/[^.!?;]+[.!?;]?/g) || [f], out = []; let atual = '';
    for (const fr of frases) { if ((atual + fr).length > 400 && atual) { out.push(atual.trim()); atual = ''; } atual += fr; }
    if (atual.trim()) out.push(atual.trim());
    return out.flatMap(p => (p.length <= 480 ? [p] : p.match(/.{1,480}(\s|$)/g)));
  }

  // ------------------------------------------------------------------ o modelo e o som
  /**
   * o = { ort, arquivo(nome) → Promise<ArrayBuffer>, mjs: endereço de ort-wasm-simd-threaded.mjs }
   * Arquivos: kokoro-v1.0.int8.onnx, ort-wasm-simd-threaded.wasm, pf_dora.bin, lexico.json.
   */
  function criar(o) {
    const { ort } = o;
    let sessao = null, voz = null, lexico = null, carregando = null, ctx = null, tocando = null, fila = Promise.resolve(), geracao = 0;
    const cache = new Map();
    function pronta() {
      return carregando || (carregando = (async () => {
        const [m, w, v, l] = await Promise.all(['kokoro-v1.0.int8.onnx', 'ort-wasm-simd-threaded.wasm', 'pf_dora.bin', 'lexico.json'].map(n => o.arquivo(n)));
        ort.env.wasm.numThreads = 1; ort.env.wasm.wasmBinary = w; if (o.mjs) ort.env.wasm.wasmPaths = { mjs: o.mjs };
        voz = new Float32Array(v); lexico = JSON.parse(new TextDecoder().decode(l));
        sessao = await ort.InferenceSession.create(new Uint8Array(m), { executionProviders: ['wasm'] });
        return true;
      })().catch(e => { carregando = null; throw e; }));
    }
    async function gerar(texto, ritmo) {
      const chave = (ritmo || 1) + '|' + texto;
      if (cache.has(chave)) return cache.get(chave);
      await pronta();
      const partes = [];
      for (const p of pedacos(fonemas(texto, lexico))) {
        const ids = tokens(p).slice(0, 508); if (!ids.length) continue;
        const n = Math.min(ids.length, voz.length / 256) - 1;
        const r = await sessao.run({
          [sessao.inputNames[0]]: new ort.Tensor('int64', BigInt64Array.from([0, ...ids, 0].map(BigInt)), [1, ids.length + 2]),
          style: new ort.Tensor('float32', voz.slice(n * 256, n * 256 + 256), [1, 256]),
          speed: new ort.Tensor('float32', Float32Array.from([ritmo || 1]), [1]),
        });
        partes.push(r[sessao.outputNames[0]].data);
      }
      const total = partes.reduce((s, a) => s + a.length, 0), som = new Float32Array(total); let k = 0;
      for (const a of partes) { som.set(a, k); k += a.length; }
      if (cache.size > 150) cache.delete(cache.keys().next().value);
      cache.set(chave, som);
      return som;
    }
    const fontes = new Set();
    function parar() { geracao++; for (const f of fontes) { try { f.stop(); } catch (e) { /* já parou */ } } fontes.clear(); tocando = null; }
    /**
     * Fala (a anterior para). Frase por frase: a primeira já toca enquanto as outras são geradas.
     * op: { ritmo, volume, comecou(ms estimados), fim(), erro(e) }
     */
    function falar(texto, op) {
      op = op || {}; parar(); const minha = geracao;
      const frases = (String(texto).match(/[^.!?]+[.!?]*/g) || [String(texto)]).map(x => x.trim()).filter(Boolean);
      fila = fila.then(async () => {
        try {
          ctx = ctx || new (raiz.AudioContext || raiz.webkitAudioContext)({ sampleRate: TAXA });
          if (ctx.state === 'suspended') await ctx.resume();
          let quando = 0, ultimo = null, total = 0;
          for (let i = 0; i < frases.length; i++) {
            const som = await gerar(frases[i], op.ritmo);
            if (minha !== geracao) return;
            if (!som.length) continue;
            const b = ctx.createBuffer(1, som.length, TAXA); b.copyToChannel(som, 0);
            const src = ctx.createBufferSource(); src.buffer = b;
            const g = ctx.createGain(); g.gain.value = op.volume || 1; src.connect(g); g.connect(ctx.destination);
            quando = Math.max(quando, ctx.currentTime + 0.02); src.start(quando); quando += b.duration + 0.08;
            fontes.add(src); tocando = src; ultimo = src; total += b.duration;
            src.onended = () => { fontes.delete(src); if (src === ultimo && i === frases.length - 1) { tocando = null; if (minha === geracao && op.fim) op.fim(); } };
            if (i === 0 && op.comecou) op.comecou(1000 * (b.duration + (frases.length - 1) * 1.5));
          }
          if (!ultimo && op.fim) op.fim();
        } catch (e) { if (op.erro) op.erro(e); if (op.fim) op.fim(); }
      });
      return fila;
    }
    /** Gera antes (sem tocar) as falas mais comuns: na hora sai na hora. */
    async function aquecer(lista) { for (const t of lista) { try { await gerar(t); } catch (e) { return; } } }
    return { pronta, gerar, falar, parar, aquecer, falando: () => fontes.size > 0, fonemas: t => fonemas(t, lexico) };
  }

  /** Falas curtas que a Marina mais usa (aquecer ao carregar). */
  const COMUNS = ['Pronto!', 'Prontinho!', 'Feito!', 'Pronto, Doutora.', 'Ficou em amarelo.', 'Confirmado!', 'Laudo confirmado, Doutora!', 'Pode falar.', 'Não entendi, Doutora. Pode repetir?', 'Tudo bem, não mudei nada.', 'Parei. Não mudei nada.', 'Primeiro confirme o laudo, Doutora.', 'Nenhuma sugestão esperando.'];
  const api = { criar, fonemas, normalizar, palavra, porExtenso, TAXA, COMUNS };
  raiz.EconVoz = api;
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof window !== 'undefined' ? window : globalThis);
