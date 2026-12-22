// Econcenter — a Marina no canto da tela Laudos (Parte 07). Carregado depois de motor.js, kit.js, ponte.js, mini-dc.js e canto.js.
//
// O canto (rosto, estado, última fala, ⋯ com texto/histórico/desfazer, ⏻) é o MESMO do protótipo aprovado (docs/marina, build2.py):
// canto.js traz o modelo e o CSS gerados por docs/marina/build_app.py e o mini-dc desenha. Quem entende a fala é o kit (MarinaAssistente).
// A tela Laudos (Blazor) é a dona do laudo: manda para cá o contexto (laudo aberto no formato do kit) e a fila de pacientes;
// o que a Marina sugere vai pela ponte (ponte.js) para o banco, e a tela recarrega. Os ganchos abaixo pedem à tela o que é dela:
//   abrir paciente/exame (Focar) · começar atendimento (Comecar) · confirmar o exame (Finalizar) · imprimir (Imprimir) · recarregar (Mudou)
// Abrir outro laudo leva um instante: o que a Doutora disser nesse meio-tempo espera o laudo novo chegar (nunca cai no laudo anterior).
(function (raiz) {
  'use strict';
  const STATUS = { aguardando: 'Aguardando', atendendo: 'Atendendo', laudo: 'Laudo', finalizado: 'Finalizou' };
  const ABERTO = ['Atendendo', 'Laudo'];
  const ESPERA_MAX = 8000;

  /**
   * Monta a Marina sem desenhar (o node testa assim). aoDesenhar() é chamado quando algo na tela da Marina muda.
   * ini = { dados: { MOD, LIB, CONC }, usuario, impressoras: [nomes sem IP] }
   *   no celular da Dra. (Parte 10): onde: 'celular', semLaudo e ganchos extras do kit (saidaCelular, filaPC)
   */
  function criar(MZ, MarinaAssistente, ponte, dotnet, ini, aoDesenhar) {
    const est = { ctx: null, pacientes: [], esperando: null, fila: [], timer: null };
    const redesenhar = () => { try { if (aoDesenhar) aoDesenhar(); } catch (e) { /* desenhar de novo na próxima */ } };
    const host = { state: {}, setState(o) { Object.assign(this.state, o); redesenhar(); } };
    const chamar = (metodo, ...args) => { try { return Promise.resolve(dotnet.invokeMethodAsync(metodo, ...args)).catch(() => null); } catch (e) { return Promise.resolve(null); } };
    if (ini.usuario !== undefined) ponte.usuario(ini.usuario);
    if (ini.impressoras && ini.impressoras.length) MZ.IMPRESSORAS = ini.impressoras.slice();
    const g = ponte.ganchos(() => est.ctx);
    let A = null;
    const onde = ini.onde || 'pc';
    const quem = () => ({ onde, origem: (A && A.origemAtual) || 'voz' });

    // abrir outro laudo: segura o que vier depois até a tela mandar o laudo novo
    function esperar(key) {
      est.esperando = key; clearTimeout(est.timer);
      est.timer = setTimeout(() => {
        if (est.esperando !== key) return;
        est.esperando = null; const perdeu = est.fila.length; est.fila = [];
        if (perdeu && A) A.diz('O laudo demorou a abrir. Pode repetir?');
      }, ESPERA_MAX);
    }
    function soltar() {
      est.esperando = null; clearTimeout(est.timer);
      const f = est.fila; est.fila = [];
      for (const [cmd, origem] of f) A.processar(cmd, origem);
    }

    A = new MarinaAssistente(host, {
      onde, cantoPadrao: onde === 'pc', sempre: onde === 'celular' || !!MZ.ler('econ.marina.maosLivres'),
      dados: ini.dados, seed: [], hoje: 0, dias: [],
      semLaudo: ini.semLaudo || 'Qual paciente?',
      contexto: () => est.ctx,
      pacientes: () => est.pacientes,
      focar(code, ex) {
        const p = est.pacientes.find(x => x.code === code); if (!p) return false;
        const exame = ex && p.exames.includes(ex) ? ex : p.exames[0], key = code + '|' + exame, aberto = ABERTO.includes(p.status);
        if (!est.ctx || est.ctx.key !== key) { if (aberto) esperar(key); chamar('Focar', code, exame); }
        return aberto ? 'ok' : 'comecar';
      },
      comecar(code) { const p = est.pacientes.find(x => x.code === code); if (p) esperar(code + '|' + p.exames[0]); chamar('Comecar', code); },
      mudou: redesenhar, onAgenda: redesenhar,
      decidir: g.decidir, desfazer: g.desfazer,
      aprovarTudo() {
        const c = est.ctx; if (!c) return A.diz('Nenhum laudo aberto, Doutora.');
        const todas = MZ.propostasDe(c.key); if (!todas.length) return A.diz('Nenhuma sugestão esperando.');
        const sensivel = p => /\d|direit|esquerd|bilatera|amb[oa]s/i.test([p.est, p.alvoTxt, MZ.textoProp(p)].join(' '));
        const ps = todas.length > 1 ? todas.filter(p => !sensivel(p)) : todas;
        if (!ps.length) return A.diz('Têm número ou lado, Doutora. Confirme uma por uma.');
        const vistos = {}; for (const p of ps) vistos[p.id] = MZ.assinatura(p);
        const r = g.decidir('confirmar', ps.map(p => p.id), quem(), vistos);
        if (r && r.conflito) return A.diz('Esta sugestão foi alterada em outro computador. Não mexi.');
        redesenhar();
        return A.encosta(ps.length === 1 ? 'Confirmado!' : 'Confirmei as ' + ps.length + '.');
      },
      finalizarExame(key, q) { chamar('Finalizar', key, (q && q.origem) || 'voz'); },
      imprimir(key, i) { chamar('Imprimir', key, i || 0); },
      ...(ini.ganchos || {}),
    });

    // o que a Doutora disser enquanto o laudo novo abre espera por ele
    const processar = A.processar.bind(A);
    A.processar = (cmd, origem) => (est.esperando ? void est.fila.push([cmd, origem]) : processar(cmd, origem));

    // cada lote gravado: a tela recarrega o laudo (e o banco pode ter recusado: a Marina conta)
    const sair = ponte.aoMudar(a => {
      if (!est.ctx || a.key !== est.ctx.key) return;
      if (a.erro && a.erro.msg) A.encosta(a.erro.msg);
      chamar('Mudou', a.erro ? a.erro.msg : null);
    });

    return {
      A, host, est, g,
      /** Para de ouvir a ponte e solta o que esperava (a tela Laudos fechou). */
      parar() { sair(); clearTimeout(est.timer); est.fila = []; est.esperando = null; },
      /** A tela mandou o laudo aberto ({ key, L, exame, rotulo, exames } no formato do kit) ou null (nenhum laudo / só leitura). */
      contexto(json) {
        est.ctx = json ? (typeof json === 'string' ? JSON.parse(json) : json) : null;
        if (est.esperando && est.ctx && est.ctx.key === est.esperando) soltar();
        redesenhar();
      },
      /** Fila "A laudar hoje": [{ code, nome, exames: [nomes], status: 'aguardando'|'atendendo'|'laudo' }]. */
      pacientes(json) {
        const l = typeof json === 'string' ? JSON.parse(json) : json || [];
        est.pacientes = l.map(p => ({ code: p.code, nome: p.nome, exames: p.exames || [], status: STATUS[p.status] || p.status, log: [] }));
        redesenhar();
      },
      /** Impressoras da clínica, na ordem da tela (só o nome, nunca IP). O índice volta no gancho imprimir. */
      impressoras(nomes) { if (nomes && nomes.length) MZ.IMPRESSORAS = nomes.slice(); redesenhar(); },
      /** A tela conta algo à Doutora pela Marina (ex.: "Documento enviado à impressora"). */
      avisar(texto) { if (texto) A.encosta(texto); },
      /** Valores do canto para o mini-dc (o "📋 Laudo" fica escondido: o laudo já está na tela). */
      valores() {
        const v = A.vals([]), tog = v.mzTogMaos;
        if (typeof tog === 'function') v.mzTogMaos = () => { tog(); MZ.gravar('econ.marina.maosLivres', !!A.s.maosLivres); };
        return v;
      },
    };
  }

  /** Desenha o canto em el (um div fixo da página). canto = { html, css } (canto.js). */
  function montar(el, MZ, MarinaAssistente, ponte, dotnet, ini, canto, MiniDC) {
    if (canto.css && !document.getElementById('econ-marina-css')) {
      const st = document.createElement('style'); st.id = 'econ-marina-css'; st.textContent = canto.css; document.head.appendChild(st);
    }
    let desenho = null;
    const t = criar(MZ, MarinaAssistente, ponte, dotnet, ini, () => desenho && desenho.agendar());
    desenho = MiniDC.montar(el, canto.html, () => t.valores());
    desenho.desenhar();
    t.desmontar = () => { t.parar(); try { t.A.parar = true; t.A.desligarMic(); window.speechSynthesis.cancel(); } catch (e) { /* já parada */ } el.textContent = ''; };
    return t;
  }

  const api = { criar, montar, STATUS };
  raiz.EconMarinaTela = api;
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof window !== 'undefined' ? window : globalThis);
