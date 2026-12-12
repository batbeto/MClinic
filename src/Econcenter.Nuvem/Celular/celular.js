// Econcenter — a Marina no celular da Dra. (Parte 10). Vai embutido na página /c do serviço na nuvem (build_celular_app.py),
// depois de motor.js, kit.js, ponte.js, tela.js e mini-dc.js — os MESMOS do PC — e do modelo da tela do celular (protótipo aprovado).
//
// O celular não guarda nem aplica nada: pede ao PC da clínica, que grava com os mesmos repositórios (AgenteCelular).
// Tudo vai cifrado de ponta a ponta (AES-256-GCM, chave do QR code): a nuvem só repassa envelopes que não consegue ler.
//   QR code: {nuvem}/c#{token}.{chave}  — o que vem depois do "#" nunca sai do celular (fica no armazenamento da página).
//   O celular se identifica pelo token (X-Econ-Celular); a nuvem só conhece o hash dele, que a clínica registrou.
// Para a ponte e a tela, o PC aqui é um "dotnet" de mentira: Carregar/Executar/Focar/Comecar/Finalizar/Mudou viram pedidos.
(function (raiz) {
  'use strict';
  const GUARDA = 'econ.celular.acesso';
  const ESPERA_RESPOSTA = 45000;

  // ------------------------------------------------------------------ cifra (igual à CifraCelular do PC)
  const b64 = bytes => { let s = ''; const u = new Uint8Array(bytes); for (let i = 0; i < u.length; i++) s += String.fromCharCode(u[i]); return btoa(s).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, ''); };
  const deB64 = s => { const t = atob(s.replace(/-/g, '+').replace(/_/g, '/') + '==='.slice((s.length + 3) % 4)); const u = new Uint8Array(t.length); for (let i = 0; i < t.length; i++) u[i] = t.charCodeAt(i); return u; };

  async function cifra(chaveB64, sutil) {
    const s = sutil || raiz.crypto.subtle;
    const k = await s.importKey('raw', deB64(chaveB64), 'AES-GCM', false, ['encrypt', 'decrypt']);
    return {
      async fechar(texto) {
        const iv = raiz.crypto.getRandomValues(new Uint8Array(12));
        const c = new Uint8Array(await s.encrypt({ name: 'AES-GCM', iv }, k, new TextEncoder().encode(texto)));
        const out = new Uint8Array(12 + c.length); out.set(iv); out.set(c, 12); return b64(out);
      },
      async abrir(env) {
        const b = deB64(env); if (b.length < 28) throw new Error('envelope');
        return new TextDecoder().decode(await s.decrypt({ name: 'AES-GCM', iv: b.slice(0, 12) }, k, b.slice(12)));
      },
    };
  }

  /** "#token.chave" do QR code → { token, chave } (ou o que ficou guardado da primeira vez). */
  function acesso(loc, guarda) {
    const m = /^#([A-Za-z0-9_-]{40,100})\.([A-Za-z0-9_-]{43})$/.exec(loc.hash || '');
    if (m) { const a = { token: m[1], chave: m[2] }; try { guarda.setItem(GUARDA, JSON.stringify(a)); } catch (e) { /* aba anônima */ } return { ...a, doLink: true }; }
    try { const a = JSON.parse(guarda.getItem(GUARDA) || 'null'); if (a && a.token && a.chave) return a; } catch (e) { /* nada guardado */ }
    return null;
  }

  // ------------------------------------------------------------------ correio (pedidos e respostas pela nuvem)
  function correio(ac, c, fetch_, aoMudar, aoEstado, op) {
    const tentar401 = (op && op.tentar401) || 40, espera401 = (op && op.espera401) || 3000;
    const pend = {}; let cursor = -1, parar = false, pronto, negado = 0;
    const cab = { 'X-Econ-Celular': ac.token, 'Content-Type': 'application/json' };
    const comecou = new Promise(ok => { pronto = ok; });
    const estado = (e, clinica) => { try { aoEstado(e, clinica); } catch (x) { /* desenha na próxima */ } };

    async function laco() {
      while (!parar) {
        let r;
        try { r = await fetch_('c/api/respostas?depois=' + cursor + '&esperar=' + (cursor < 0 ? 0 : 20), { headers: cab, cache: 'no-store' }); }
        catch (e) { estado('rede'); await new Promise(f => setTimeout(f, 4000)); continue; }
        // 401: o computador pode ainda não ter registrado este celular (acabou de autorizar ou de abrir): só desiste depois de ~2 minutos
        if (r.status === 401) { if (++negado < tentar401) { estado('rede'); await new Promise(f => setTimeout(f, espera401)); continue; } parar = true; estado('sem-acesso'); for (const k in pend) pend[k].nao('sem-acesso'); return; }
        negado = 0;
        if (!r.ok) { estado('rede'); await new Promise(f => setTimeout(f, 4000)); continue; }
        const j = await r.json();
        if (cursor < 0) { cursor = j.ultimo; pronto(); estado('ok', j.clinica); continue; }
        estado('ok', j.clinica);
        for (const it of j.itens || []) {
          cursor = Math.max(cursor, it.seq);
          let m; try { m = JSON.parse(await c.abrir(it.blob)); } catch (e) { continue; }   // não é para este celular
          if (m.t === 'mudou') { try { aoMudar(); } catch (e) { /* segue */ } continue; }
          const p = pend[m.id]; if (p) { delete pend[m.id]; clearTimeout(p.timer); p.sim(m); }
        }
      }
    }

    /** Manda um pedido e espera a resposta do PC: { ok, erro?, ... }. */
    async function pedir(obj) {
      await comecou;
      const id = Math.random().toString(36).slice(2) + Date.now().toString(36);
      const resposta = new Promise((sim, nao) => {
        pend[id] = { sim, nao, timer: setTimeout(() => { delete pend[id]; sim({ ok: false, erro: 'O PC da clínica não respondeu. Ele está ligado?' }); }, ESPERA_RESPOSTA) };
      });
      try {
        const r = await fetch_('c/api/pedido', { method: 'POST', headers: cab, body: JSON.stringify({ blob: await c.fechar(JSON.stringify({ ...obj, id })) }) });
        if (r.status === 401) throw new Error('sem-acesso');
        if (!r.ok) throw new Error('rede');
      } catch (e) {
        const p = pend[id]; if (p) { delete pend[id]; clearTimeout(p.timer); }
        return { ok: false, erro: 'Sem conexão agora. Tente de novo.' };
      }
      return resposta;
    }

    laco();
    return { pedir, parar() { parar = true; } };
  }

  // ------------------------------------------------------------------ o PC, visto pela ponte e pela tela
  function iniciar(o) {
    const { MZ, MarinaAssistente, EconMarinaPonte, EconMarinaTela, MiniDC, modelo, el, avisoEl } = o;
    const doc = el.ownerDocument, win = doc.defaultView;
    const ac = acesso(win.location, win.localStorage);
    let tela = null, pedir = null, atual = null, avisoFixo = null, clinica = true, desenho = null, recarga = null;

    function aviso(txt, link) {
      avisoEl.textContent = ''; avisoEl.hidden = !txt && !link;
      if (txt) avisoEl.appendChild(doc.createTextNode(txt));
      if (link && link.acao) { const b = doc.createElement('button'); b.type = 'button'; b.className = 'cel-botao'; b.textContent = link.texto; b.onclick = () => { aviso(''); link.acao(); }; avisoEl.appendChild(b); }
      else if (link) { const a = doc.createElement('a'); a.href = link.href; a.target = '_blank'; a.rel = 'noopener'; if (link.nome) a.download = link.nome; a.textContent = link.texto; a.className = 'cel-botao'; avisoEl.appendChild(a); }
    }
    function semAcesso() {
      try { win.localStorage.removeItem(GUARDA); } catch (e) { /* nada */ }
      if (tela) tela.desmontar();
      el.textContent = ''; avisoFixo = 'Este celular não está autorizado. No PC da clínica, em Integrações → Celular da Dra., gere o QR code e leia com a câmera.';
      aviso(avisoFixo, raiz.EconAndroid ? { texto: 'Ler o QR code', acao: () => raiz.EconAndroid.lerQr() } : null);   // no app Android
    }
    if (!ac) return semAcesso();
    if (ac.doLink) try { win.history.replaceState(null, '', win.location.pathname); } catch (e) { /* fica no endereço */ }

    // Wi-Fi da clínica (sem nuvem): se este computador fechou, muda para outro PC aberto (a lista vem do próprio PC)
    let falhas = 0, avisoRede = false;
    function outroPC() {
      let l = []; try { l = JSON.parse(win.localStorage.getItem('econ.celular.outros') || '[]'); } catch (e) { /* nada */ }
      const aqui = win.location.origin, outros = l.filter(u => { try { return new URL(u).origin !== aqui; } catch (e) { return false; } });
      if (!outros.length) return false;
      const i = l.findIndex(u => { try { return new URL(u).origin === aqui; } catch (e) { return false; } });
      const prox = l.slice(i + 1).concat(l.slice(0, i + 1)).find(u => outros.includes(u));
      win.location.replace(prox.replace(/\/$/, '') + '/c#' + ac.token + '.' + ac.chave);
      return true;
    }
    const estadoRede = (e, online) => {
      if (e === 'sem-acesso') return semAcesso();
      falhas = e === 'rede' ? falhas + 1 : 0;
      if (falhas >= 3 && outroPC()) return;
      if (avisoFixo) return;
      clinica = online !== false;
      const msg = e === 'rede' ? 'Sem conexão agora. Tentando de novo…' : !clinica ? 'O computador da clínica está desligado ou sem internet.' : '';
      if (msg) { avisoRede = true; aviso(msg); } else if (avisoRede) { avisoRede = false; aviso(''); }   // não apaga outros avisos (PDF, voz)
    };

    // o PC avisou que algo mudou (aqui ou em outro computador): atualiza a fila e o laudo aberto
    function mudou() {
      clearTimeout(recarga);
      recarga = setTimeout(async () => {
        const f = await pedir({ t: 'fila' }); if (f.ok && tela) tela.pacientes(f.fila);
        if (atual) await abrir(atual.code, atual.exame, true);
      }, 300);
    }

    async function abrir(code, exame, quieto) {
      const r = await pedir({ t: 'abrir', code, exame });
      if (!r.ok) { if (!quieto) tela.avisar(r.erro); return; }
      if (r.comecar) return;
      atual = { code, exame: r.ctx.exame, laudo: r.laudo };
      await ponte.vincular(r.ctx.key, r.laudo);
      tela.contexto(r.ctx);
    }

    const dotnet = {
      async invokeMethodAsync(metodo, ...a) {
        switch (metodo) {
          case 'Carregar': {
            const r = await pedir({ t: 'carregar', laudo: a[0] });
            if (!r.ok) throw new Error(r.erro || 'carregar');
            return JSON.stringify(r.estado);
          }
          case 'Executar': {
            const r = await pedir({ t: 'lote', laudo: a[0], lote: JSON.parse(a[1]) });
            return JSON.stringify(r.ok ? r.res : { ids: {}, disse: [], erro: { conflito: false, msg: r.erro } });
          }
          case 'Focar': return abrir(a[0], a[1]);
          case 'Comecar': {
            const r = await pedir({ t: 'comecar', code: a[0] });
            if (!r.ok) return tela.avisar(r.erro);
            const f = await pedir({ t: 'fila' }); if (f.ok) tela.pacientes(f.fila);
            if (r.laudo !== undefined) { atual = { code: a[0], exame: r.ctx.exame, laudo: r.laudo }; await ponte.vincular(r.ctx.key, r.laudo); tela.contexto(r.ctx); }
            return null;
          }
          case 'Finalizar': {
            if (!atual) return null;
            const r = await pedir({ t: 'finalizar', laudo: atual.laudo, forma: a[1] === 'texto' ? 'texto' : a[1] === 'manual' ? 'clique' : 'voz' });
            if (!r.ok) tela.avisar(r.erro);
            return mudou();
          }
          case 'Mudou': return mudou();
          default: return null;   // Imprimir: só no PC
        }
      },
    };

    // "Imprimir no celular" / "PDF": o MESMO PDF do PC (PdfLaudo), pedido ao PC; abrir precisa de um toque (o navegador exige)
    async function saidaCelular(c, modo) {
      if (!atual) return;
      tela.avisar('Gerando o PDF…');
      const r = await pedir({ t: 'pdf', laudo: atual.laudo, modo });
      if (!r.ok) return tela.avisar(r.erro);
      if (raiz.EconAndroid) {   // no app Android: o app guarda o PDF e abre no leitor do celular (de lá dá para imprimir)
        const nome = r.nome || 'laudo.pdf';
        aviso('', { texto: modo === 'pdf' ? '📄 Abrir o PDF do laudo' : '🖨 Abrir para imprimir', acao: () => raiz.EconAndroid.abrirPdf(nome, r.pdf) });
        return tela.avisar(modo === 'pdf' ? 'PDF pronto. Toque em “Abrir o PDF”.' : 'Pronto! Toque em “Abrir para imprimir”.');
      }
      const bytes = deB64(r.pdf.replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, ''));
      const url = win.URL.createObjectURL(new win.Blob([bytes], { type: 'application/pdf' }));
      aviso('', { href: url, nome: modo === 'pdf' ? r.nome : null, texto: modo === 'pdf' ? '📄 Abrir o PDF do laudo' : '🖨 Abrir para imprimir' });
      tela.avisar(modo === 'pdf' ? 'PDF pronto. Toque em “Abrir o PDF”.' : 'Pronto! Toque em “Abrir para imprimir”.');
    }
    async function filaPC() {
      if (!atual) return;
      const r = await pedir({ t: 'fila_pc', laudo: atual.laudo });
      tela.avisar(r.ok ? r.aviso : r.erro);
      if (r.ok) mudou();
    }

    async function reordenar(codes) {
      const r = await pedir({ t: 'ordem', codes });
      if (!r.ok) tela.avisar(r.erro);
      mudou();
    }

    // A voz da Dora (Parte 08): o modelo (~100 MB) vem do serviço da clínica uma vez e fica guardado no celular.
    // No Wi-Fi (ou se a Doutora já ativou) baixa sozinho; no 4G pergunta antes. Até lá, fala com a voz do aparelho.
    async function iniciarVoz() {
      if (!raiz.EconVoz || !raiz.ort || !raiz.caches || MZ.voz) return;
      const canal = Array.from(new Uint8Array(await raiz.crypto.subtle.digest('SHA-256', new TextEncoder().encode(ac.token)))).map(b => b.toString(16).padStart(2, '0')).join('');
      const url = n => new URL('c/voz/' + n + '?c=' + canal, win.location.href).href;
      const arquivo = async nome => {
        const cx = await raiz.caches.open('econ-voz-1'), chave = new URL('c/voz/' + nome, win.location.href).href;
        let r = await cx.match(chave);
        if (!r) { r = await win.fetch(url(nome)); if (!r.ok) throw new Error('voz ' + r.status); await cx.put(chave, r.clone()); }
        return r.arrayBuffer();
      };
      const voz = raiz.EconVoz.criar({ ort: raiz.ort, arquivo, mjs: url('ort-wasm-simd-threaded.mjs') });
      try {
        await voz.pronta();
        MZ.voz = { falar: voz.falar, parar: voz.parar, falando: voz.falando };
        try { win.localStorage.setItem('econ.celular.voz', 'sim'); } catch (e) { /* aba anônima */ }
        voz.aquecer(raiz.EconVoz.COMUNS);
      } catch (e) { setTimeout(iniciarVoz, 120000); }   // o serviço ainda está baixando: tenta depois
    }
    function oferecerVoz() {
      if (!raiz.EconVoz || !raiz.caches) return;
      let ja = false; try { ja = win.localStorage.getItem('econ.celular.voz') === 'sim'; } catch (e) { /* nada */ }
      const conexao = win.navigator.connection, wifi = conexao && /wifi|ethernet/.test(conexao.type || '');
      if (ja || wifi) return iniciarVoz();
      if (!avisoFixo && avisoEl.hidden) aviso('', { texto: '🔊 Ativar a voz da Dora (baixa ~100 MB uma vez; melhor no Wi-Fi)', acao: iniciarVoz });
    }

    let ponte;
    const exemplos = ['abre a Maria', 'fígado com esteatose leve', 'próximo exame', 'procura frases de vesícula', 'quem é o próximo', 'obrigada, Marina'];
    return cifra(ac.chave).then(async c => {
      pedir = correio(ac, c, (u, i) => win.fetch(u, i), () => mudou(), estadoRede).pedir;
      const d = await pedir({ t: 'dados' });
      if (!d.ok) { avisoFixo = null; aviso(d.erro); return null; }
      ponte = EconMarinaPonte.criar(MZ, dotnet, win.localStorage);
      MZ.usarArmazem(ponte.armazem);
      if (modelo.css && !doc.getElementById('econ-marina-css')) { const st = doc.createElement('style'); st.id = 'econ-marina-css'; st.textContent = modelo.css; doc.head.appendChild(st); }
      tela = EconMarinaTela.criar(MZ, MarinaAssistente, ponte, dotnet, {
        dados: d.dados, onde: 'celular', semLaudo: 'Diga o nome do paciente.', ganchos: { saidaCelular, filaPC, reordenar },
      }, () => desenho && desenho.agendar());
      if (tela.host.state.mz) tela.host.state.mz.palco = true;   // no celular a Marina é a primeira tela, sempre
      desenho = MiniDC.montar(el, modelo.html, () => {
        const v = tela.A.vals(exemplos);
        return { ...v, semPacs: !v.mzTemPacs, semMud: !v.mzTemMud, escutaCor: v.mzOuvindo ? 'background:#1E9E5A;box-shadow:0 0 0 4px rgba(30,158,90,0.2)' : 'background:#B9CCCB' };
      });
      tela.desmontar = () => { tela.parar(); try { tela.A.parar = true; tela.A.desligarMic(); win.speechSynthesis.cancel(); } catch (e) { /* já parada */ } el.textContent = ''; };
      desenho.desenhar();
      const f = await pedir({ t: 'fila' }); if (f.ok) tela.pacientes(f.fila);
      pedir({ t: 'enderecos' }).then(e => { if (e.ok && e.enderecos) try { win.localStorage.setItem('econ.celular.outros', JSON.stringify(e.enderecos)); } catch (x) { /* nada */ } });
      oferecerVoz();
      return tela;
    });
  }

  const api = { iniciar, cifra, acesso, correio, b64, deB64 };
  raiz.EconCelular = api;
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof window !== 'undefined' ? window : globalThis);
