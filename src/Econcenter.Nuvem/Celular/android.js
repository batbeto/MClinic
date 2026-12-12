// Econcenter — a página do celular dentro do app Android (src/Econcenter.Celular). Fora do app não faz nada.
// O app se anuncia no navegador ("EconcenterApp/1" no user agent) e conversa com a página por prompt("econ-app:{…}"),
// sem nenhum pacote extra; o app só responde a páginas dos computadores da clínica (certificado da clínica conferido).
// O WebView do Android não tem o reconhecimento de voz nem a voz do Chrome: aqui eles vêm do próprio Android,
// com a mesma cara que o kit da Marina já usa (SpeechRecognition e speechSynthesis), sem mudar o kit.
(function (raiz) {
  'use strict';
  const nav = raiz.navigator || {};
  if (!/\bEconcenterApp\/\d/.test(nav.userAgent || '')) return;

  function chamar(m, a) {
    let r = null;
    try { r = raiz.prompt('econ-app:' + JSON.stringify({ m, a: a || {} }), ''); } catch (e) { return null; }
    try { return JSON.parse(r || 'null'); } catch (e) { return null; }
  }

  // ------------------------------------------------------------------ ouvir (SpeechRecognizer do Android)
  let atual = null;
  class Reconhecimento {
    constructor() { this.lang = 'pt-BR'; this.interimResults = false; this.continuous = false; this.maxAlternatives = 1; this.onstart = this.onresult = this.onerror = this.onend = null; }
    start() {
      if (atual && atual !== this) { const a = atual; atual = null; a._fim('aborted'); }
      atual = this;
      // a Marina não está falando? então o app tira o "bip" do Android ao ligar o microfone
      let falando = false; try { falando = typeof MZ !== 'undefined' && MZ.falando(); } catch (e) { /* sem kit */ }
      const r = chamar('ouvir', { lang: this.lang || 'pt-BR', parcial: !!this.interimResults, semBip: !falando });
      if (r && r.erro) { const eu = this; setTimeout(() => { if (atual === eu) { atual = null; eu._fim(r.erro); } }, 0); }
    }
    stop() { if (atual === this) chamar('ouvirParar'); }
    abort() { if (atual !== this) return; atual = null; chamar('ouvirCancelar'); const eu = this; setTimeout(() => eu._fim('aborted'), 0); }
    _fim(erro) {
      if (erro) try { this.onerror && this.onerror({ error: erro }); } catch (e) { /* segue */ }
      try { this.onend && this.onend({}); } catch (e) { /* segue */ }
    }
  }
  const resultado = (t, fim) => { const r = [{ transcript: t, confidence: 1 }]; r.isFinal = fim; return { resultIndex: 0, results: [r] }; };

  // ------------------------------------------------------------------ falar (TextToSpeech do Android, enquanto a Dora não chegou)
  const falas = {}; let seq = 0;
  const vozAndroid = { name: 'Voz do Android', lang: 'pt-BR', localService: true, default: true, voiceURI: 'android' };
  class Fala {
    constructor(t) { this.text = t || ''; this.lang = 'pt-BR'; this.rate = 1; this.pitch = 1; this.volume = 1; this.voice = null; this.onstart = this.onend = this.onerror = null; }
  }
  const sintese = {
    speaking: false, pending: false, paused: false, onvoiceschanged: null,
    getVoices: () => [vozAndroid],
    speak(u) {
      const id = 'f' + (++seq); falas[id] = u; sintese.speaking = true;
      const r = chamar('falar', { id, texto: String(u.text || ''), ritmo: +u.rate || 1, tom: +u.pitch || 1 });
      if (!r || r.erro) setTimeout(() => terminou(id, true), 0);
    },
    cancel() { chamar('calar'); for (const id of Object.keys(falas)) terminou(id, false); sintese.speaking = false; },
    pause() {}, resume() {}, addEventListener() {}, removeEventListener() {},
  };
  function terminou(id, erro) {
    const u = falas[id]; if (!u) return; delete falas[id];
    if (!Object.keys(falas).length) sintese.speaking = false;
    try { if (erro && u.onerror) u.onerror({ error: 'synthesis-failed' }); else if (u.onend) u.onend({}); } catch (e) { /* segue */ }
  }

  // ------------------------------------------------------------------ nível da voz (o kit anima as ondas e sabe que o microfone funciona)
  // O microfone fica só com o reconhecimento do Android; o kit recebe um "som" que sobe e desce com o volume da Doutora.
  let ganho = null, ctxNivel = null;
  const md = nav.mediaDevices;
  if (md && md.getUserMedia) {
    const original = md.getUserMedia.bind(md);
    md.getUserMedia = c => {
      if (!(c && c.audio && !c.video)) return original(c);
      try {
        const AC = raiz.AudioContext || raiz.webkitAudioContext;
        if (!ctxNivel) {
          ctxNivel = new AC(); const o = ctxNivel.createOscillator(); ganho = ctxNivel.createGain(); ganho.gain.value = 0;
          o.frequency.value = 180; const d = ctxNivel.createMediaStreamDestination(); o.connect(ganho); ganho.connect(d); o.start(); ctxNivel._d = d;
        }
        return Promise.resolve(ctxNivel._d.stream);
      } catch (e) { return Promise.reject(e); }
    };
  }

  // ------------------------------------------------------------------ o app chama a página por aqui
  raiz.__econAndroid = function (m) {
    if (!m || typeof m !== 'object') return;
    if (m.e === 'ouvir') {
      const r = atual; if (!r) return;
      if (m.f === 'inicio') { try { r.onstart && r.onstart({}); } catch (e) { /* segue */ } }
      else if (m.f === 'parcial') { if (r.interimResults && m.t) try { r.onresult && r.onresult(resultado(m.t, false)); } catch (e) { /* segue */ } }
      else if (m.f === 'final') { if (m.t) try { r.onresult && r.onresult(resultado(m.t, true)); } catch (e) { /* segue */ } }
      else if (m.f === 'fim') { atual = null; r._fim(m.erro || null); }
    } else if (m.e === 'nivel') {
      if (ganho && ctxNivel) try { ganho.gain.setTargetAtTime(Math.max(0, Math.min(1, +m.v || 0)) * 0.3, ctxNivel.currentTime, 0.05); } catch (e) { /* segue */ }
    } else if (m.e === 'falar') {
      if (m.f === 'inicio') { const u = falas[m.id]; if (u && u.onstart) try { u.onstart({}); } catch (e) { /* segue */ } }
      else terminou(m.id, m.f === 'erro');
    }
  };

  const def = (nome, valor) => { try { Object.defineProperty(raiz, nome, { value: valor, configurable: true, writable: true }); } catch (e) { raiz[nome] = valor; } };
  def('SpeechRecognition', Reconhecimento); def('webkitSpeechRecognition', Reconhecimento);
  def('speechSynthesis', sintese); def('SpeechSynthesisUtterance', Fala);

  // o que a página do celular usa direto (celular.js)
  raiz.EconAndroid = {
    lerQr: () => chamar('lerQr'),
    /** PDF do laudo: o app guarda em Downloads e abre no leitor de PDF do celular (de lá dá para imprimir). */
    abrirPdf: (nome, base64) => chamar('abrirPdf', { nome: String(nome || 'laudo.pdf'), dados: base64 }),
  };
})(typeof window !== 'undefined' ? window : globalThis);
