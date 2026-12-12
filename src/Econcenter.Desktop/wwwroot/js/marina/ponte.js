// Econcenter — ponte da Marina com o C# (Parte 03). Carregado depois de motor.js e kit.js (cópias de docs/marina).
//
// O kit continua igual ao protótipo: lê e grava as chaves "econ.marina.*" de forma síncrona. Aqui elas ficam em memória
// (armazem) e cada mudança vira um pedido para o C# (MarinaPonte → PonteMarina → MarinaRepositorio), na ordem em que aconteceu:
//   sugestão nova → propor · texto da sugestão mudou → editar · saiu sem decidir → retirar
//   "confirmar"/"rejeitar" no histórico → decidir · botão da Doutora → aplicar (entra direto)
//   estrutura marcada/desmarcada como revisada → revisar · "conflito" → registrar
// O JS só pede: quem decide e grava é o C#. Se o banco recusar (mudou em outro aparelho), a resposta traz o estado do
// banco e a ponte acerta a memória e avisa a tela. Finalizar, reabrir e imprimir são da tela (ganchos do MarinaAssistente).
// As outras chaves (agenda de teste, preferências) continuam no localStorage do WebView2.
// Parte 07: "Marina ligada/desligada" (⏻, "Marina, desativar") é de cada usuário: a chave ganha o id de quem entrou (usuario()).
(function (raiz) {
  'use strict';
  const MARINA = ['econ.marina.propostas', 'econ.marina.historico', 'econ.marina.revisadas'];
  const POR_USUARIO = ['econ.marina.desligada'];   // preferência de cada pessoa (no WebView deste computador)
  const copia = v => (v === undefined || v === null ? null : JSON.parse(JSON.stringify(v)));
  const mesmo = (a, b) => JSON.stringify(a) === JSON.stringify(b);

  function criar(MZ, dotnet, local) {
    const cache = {};            // chave do armazém → valor (só as da Marina)
    const laudoDe = {};          // chave do kit ("código|exame") → id do laudo
    const keyDe = {};            // id do laudo → chave do kit
    const ids = {};              // id do laudo → { id do kit: [id no banco, versão vista] }
    const jsDe = {};             // id do laudo → { id no banco: id do kit }
    let fila = {};               // id do laudo → { ops: [], esperando: [], desfazerDoKit: false }
    let agendado = false, corrente = Promise.resolve();
    const ouvintes = [];
    let usuario = null;
    const local_ = k => (POR_USUARIO.includes(k) && usuario !== null ? k + '.u' + usuario : k);

    // ------------------------------------------------------------------ armazém (o que o kit usa)
    const armazem = {
      ler(k) {
        if (MARINA.includes(k)) return copia(cache[k]);
        try { const v = local && local.getItem(local_(k)); return v ? JSON.parse(v) : null; } catch (e) { return null; }
      },
      gravar(k, v) {
        if (!MARINA.includes(k)) { try { if (local) local.setItem(local_(k), JSON.stringify(v)); } catch (e) { /* sem espaço: segue */ } return; }
        const antes = cache[k] || {}; cache[k] = copia(v);
        observar(k, antes, cache[k] || {});
      },
    };

    function filaDe(laudo) { return fila[laudo] || (fila[laudo] = { ops: [], esperando: [], desfazerDoKit: false }); }
    function pedir(laudo, op) { filaDe(laudo).ops.push(op); agendar(); }

    // ------------------------------------------------------------------ o que mudou → pedidos
    function observar(k, antes, depois) {
      for (const key of new Set([...Object.keys(antes), ...Object.keys(depois)])) {
        const laudo = laudoDe[key]; if (laudo === undefined) continue;   // laudo que a ponte não conhece (ex.: página de teste)
        const a = antes[key], d = depois[key];
        if (k === 'econ.marina.propostas') {
          const la = a || [], ld = d || [];
          for (const p of ld) {
            const velha = la.find(x => x.id === p.id);
            if (!velha) pedir(laudo, { op: 'propor', js: p.id, prop: p, quem: { onde: p.origem || 'pc', origem: p.falou === '(botão)' ? 'clique' : 'texto' } });
            else if (!mesmo(velha.nova, p.nova)) pedir(laudo, { op: 'editar', js: p.id, nova: p.nova, quem: { onde: 'pc', origem: 'texto' } });
          }
          for (const p of la) if (!ld.some(x => x.id === p.id)) pedir(laudo, { op: 'retirar', js: p.id, quem: { onde: 'pc', origem: 'texto' } });
        } else if (k === 'econ.marina.historico') {
          const la = a || [], ld = d || [];
          // eventos novos: o que vem depois do último que já existia (o kit guarda só os 300 últimos)
          let i = la.length ? ld.length - 1 : -1;
          if (la.length) { const ult = JSON.stringify(la[la.length - 1]); while (i >= 0 && JSON.stringify(ld[i]) !== ult) i--; }
          for (const e of ld.slice(i + 1)) evento(laudo, e);
        } else if (k === 'econ.marina.revisadas') {
          const ra = a || {}, rd = d || {};
          for (const nome of Object.keys(rd)) if (!(nome in ra)) pedir(laudo, { op: 'revisar', est: nome, on: true, quem: { onde: 'pc', origem: 'texto' } });
          for (const nome of Object.keys(ra)) if (!(nome in rd)) pedir(laudo, { op: 'revisar', est: nome, on: false, quem: { onde: 'pc', origem: 'texto' } });
        }
      }
    }

    function evento(laudo, e) {
      const quem = { onde: e.onde || 'pc', origem: e.origem || 'texto' };
      const f = filaDe(laudo);
      if (e.acao === 'confirmar' || e.acao === 'rejeitar') pedir(laudo, { op: 'decidir', acao: e.acao, js: [e.id], quem });
      else if (e.acao === 'propor' || e.acao === 'editar') {
        // o histórico diz como a Doutora pediu (voz, texto, clique): vale para o pedido da sugestão
        const op = f.ops.slice().reverse().find(o => o.js === e.id && (o.op === 'propor' || o.op === 'editar'));
        if (op && op.quem.origem !== 'clique') op.quem = quem;
        if (e.desfeito) f.desfazerDoKit = true;
      } else if (e.acao === 'conflito') pedir(laudo, { op: 'registrar', acao: 'conflito', txt: e.txt || '', quem });
      else if (e.acao === 'desfazer' && e.alvo) f.desfazerDoKit = true;   // desfazer do próprio kit (sem o gancho da tela)
      // revisar: vem pelas revisadas; finalizar, reabrir, imprimir, fila de impressão: são da tela
    }

    // ------------------------------------------------------------------ arrumar e mandar o lote
    function arrumar(laudo, f) {
      // o kit desfez sozinho (sem o gancho): quem sabe desfazer é o banco; os passos que o kit fez para isso não vão
      if (f.desfazerDoKit) return [{ op: 'desfazer', quem: { onde: 'pc', origem: 'texto' } }];
      let ops = f.ops;
      const decididos = new Set(ops.filter(o => o.op === 'decidir').flatMap(o => o.js));
      const confirmou = ops.some(o => o.op === 'decidir' && o.acao === 'confirmar');
      const conhecidos = ids[laudo] || {};
      // botão da Doutora: sugestão nova confirmada no mesmo instante → "aplicar"
      const botao = new Set(ops.filter(o => o.op === 'propor' && o.prop.falou === '(botão)' && decididos.has(o.js)).map(o => o.js));
      const propostosAqui = new Set(ops.filter(o => o.op === 'propor').map(o => o.js));
      ops = ops.map(o => (o.op === 'propor' && botao.has(o.js) ? { ...o, op: 'aplicar' } : o))
        .map(o => (o.op === 'decidir' ? { ...o, js: o.js.filter(j => !botao.has(j)) } : o))
        .filter(o => !(o.op === 'decidir' && !o.js.length))
        // saiu da lista porque foi decidida (ou nunca chegou ao banco): não é "retirar"
        .filter(o => !(o.op === 'retirar' && (decididos.has(o.js) || (!conhecidos[o.js] && !propostosAqui.has(o.js)))))
        // confirmar já tira a marca de revisada no banco
        .filter(o => !(o.op === 'revisar' && !o.on && confirmou));
      // proposta e retirada no mesmo instante: nem vai
      const retirados = new Set(ops.filter(o => o.op === 'retirar' && propostosAqui.has(o.js) && !conhecidos[o.js]).map(o => o.js));
      ops = ops.filter(o => !((o.op === 'propor' || o.op === 'retirar' || o.op === 'editar') && retirados.has(o.js)));
      // decisões seguidas iguais viram uma só (tudo ou nada, como no protótipo)
      const juntas = [];
      for (const o of ops) {
        const u = juntas[juntas.length - 1];
        if (u && o.op === 'decidir' && u.op === 'decidir' && u.acao === o.acao) u.js = [...u.js, ...o.js];
        else juntas.push(o.op === 'decidir' ? { ...o, js: [...o.js] } : o);
      }
      return juntas;
    }

    function agendar() {
      if (agendado) return; agendado = true;
      Promise.resolve().then(() => {
        agendado = false; const lotes = fila; fila = {};
        for (const [laudo, f] of Object.entries(lotes)) corrente = corrente.then(() => enviar(+laudo, f));
      });
    }

    async function enviar(laudo, f) {
      const ops = arrumar(laudo, f);
      let r = { ids: {}, erro: null, disse: [] };
      if (ops.length) {
        try { r = JSON.parse(await dotnet.invokeMethodAsync('Executar', laudo, JSON.stringify({ ids: ids[laudo] || {}, ops }))); }
        catch (e) {
          r = { ids: {}, disse: [], erro: { conflito: false, msg: 'Não consegui falar com o banco agora. Nada do que ficou em amarelo se perdeu na tela; tente de novo.' } };
          try { r.estado = JSON.parse(await dotnet.invokeMethodAsync('Carregar', laudo)); } catch (e2) { /* sem banco: fica como está */ }
        }
        const m = ids[laudo] || (ids[laudo] = {}), inv = jsDe[laudo] || (jsDe[laudo] = {});
        for (const [js, par] of Object.entries(r.ids || {})) { m[js] = par; inv[par[0]] = js; }
        if (r.estado) usarEstado(laudo, r.estado);
        const aviso = { laudo, key: keyDe[laudo], ops, erro: r.erro || null, disse: r.disse || [] };
        for (const fn of ouvintes) { try { fn(aviso); } catch (e) { /* um ouvinte com problema não para os outros */ } }
      }
      for (const fim of f.esperando) fim(r);
      return r;
    }

    // ------------------------------------------------------------------ estado do banco → memória do kit
    function usarEstado(laudo, estado) {
      const key = keyDe[laudo]; if (key === undefined) return;
      const m = ids[laudo] = {}, inv = jsDe[laudo] || (jsDe[laudo] = {});
      const js = bd => inv[bd] || (inv[bd] = 'b' + bd);
      const props = (estado.propostas || []).map(p => { const id = js(p._bd); m[id] = [p._bd, p._bv]; const o = { ...p, id }; delete o._bd; delete o._bv; return o; });
      const hist = (estado.historico || []).map(e => { const o = { ...e }; if (e._bd !== undefined) o.id = js(e._bd); delete o._bd; return o; });
      // direto na memória: não é mudança da Doutora, não vira pedido
      const t = cache['econ.marina.propostas'] || (cache['econ.marina.propostas'] = {});
      if (props.length) t[key] = props; else delete t[key];
      (cache['econ.marina.historico'] || (cache['econ.marina.historico'] = {}))[key] = hist;
      (cache['econ.marina.revisadas'] || (cache['econ.marina.revisadas'] = {}))[key] = estado.revisadas || {};
    }

    // ------------------------------------------------------------------ o que a tela usa
    return {
      armazem,
      /** Quem está usando (id do usuário): as preferências da Marina (ligada/desligada) são de cada pessoa. */
      usuario(id) { usuario = id === undefined || id === null ? null : String(id); },
      /** Liga a chave do kit ("código|exame") ao laudo do banco e carrega sugestões, histórico e revisadas. */
      vincular(key, laudo) {
        laudoDe[key] = laudo; keyDe[laudo] = key;
        return (corrente = corrente.then(async () => { usarEstado(laudo, JSON.parse(await dotnet.invokeMethodAsync('Carregar', laudo))); }));
      },
      /** Espera os pedidos que já saíram (útil para a tela recarregar o laudo depois). */
      pronto() { return new Promise(fim => Promise.resolve().then(() => { corrente = corrente.then(() => fim()); })); },
      /** fn({ laudo, key, ops, erro, disse }) depois de cada lote: a tela recarrega o laudo e mostra o aviso. */
      aoMudar(fn) { ouvintes.push(fn); return () => { const i = ouvintes.indexOf(fn); if (i >= 0) ouvintes.splice(i, 1); }; },
      /** Ganchos para o MarinaAssistente da tela: decidir no laudo da tela (o banco confirma) e desfazer pelo banco. */
      ganchos(laudoAtual) {
        return {
          decidir(acao, idsKit, quem, vistos, revisar) {
            const key = laudoAtual().key, r = MZ.decidir(key, laudoAtual().L, acao, idsKit, quem, vistos);
            if (!r.conflito && revisar) MZ.marcarRevisada(key, revisar, true);
            return r;
          },
          desfazer(key, quem) {
            const laudo = laudoDe[key]; if (laudo === undefined) return Promise.resolve(null);
            const f = filaDe(laudo); f.ops.push({ op: 'desfazer', quem });
            const r = new Promise(fim => f.esperando.push(fim)); agendar();
            return r.then(x => (x.erro ? x.erro.msg : (x.disse || [])[0] || null));
          },
        };
      },
    };
  }

  const api = { criar, CHAVES: MARINA };
  raiz.EconMarinaPonte = api;
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof window !== 'undefined' ? window : globalThis);
