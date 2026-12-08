// Econcenter — teste de fumaça da Marina no app (Parte 03). Usado só pela página "Marina (teste)" do build de desenvolvimento.
// Roda os casos principais de docs/marina/testes/especificacao.js contra o banco, num laudo de teste novo:
// sugestão pendente, confirmar (laudo muda e o histórico grava), rejeitar, revisada, botão direto, desfazer e conflito.
// tela = DotNetObjectReference da página: LerLaudo(id) → laudo no formato do kit; MudarEmOutroAparelho(id) → edita a sugestão.
(function (raiz) {
  'use strict';
  async function rodar(MZ, ponte, chamarCs, tela, laudo) {
    const key = 'TESTE-' + laudo + '|Marina', res = [];
    let L = JSON.parse(await tela.invokeMethodAsync('LerLaudo', laudo));
    const g = ponte.ganchos(() => ({ key, L }));
    const banco = async () => JSON.parse(await chamarCs('Carregar', laudo));
    const relerLaudo = async () => { L = JSON.parse(await tela.invokeMethodAsync('LerLaudo', laudo)); return L; };
    const confere = (titulo, cond) => { let ok = false, erro = ''; try { ok = !!cond(); } catch (e) { erro = ' (' + e.message + ')'; } res.push({ ok, titulo: titulo + erro }); };
    const avisos = []; const parar = ponte.aoMudar(a => avisos.push(a));
    const voz = { onde: 'pc', origem: 'voz' };
    const propor = p => { MZ.gravarPropostas(key, [...MZ.propostasDe(key), p]);
      MZ.registrar(key, { acao: 'propor', id: p.id, est: p.est || 'Conclusão', tipo: p.tipo, txt: MZ.textoProp(p), ...voz }); };
    try {
      await ponte.vincular(key, laudo);
      const e1 = L.ests[0], e2 = L.ests[1], alvo = e1.linhas[1].t;

      propor({ id: 't1', tipo: 'trocar', est: e1.nome, alvo, nova: { t: 'Esteatose hepática leve.', c: [], v: {} }, origem: 'pc', falou: 'teste' });
      await ponte.pronto();
      let b = await banco(); await relerLaudo();
      confere('Sugestão criada pelo JS aparece em marina_propostas (amarelo)', () => b.propostas.length === 1 && b.propostas[0].alvo === alvo);
      confere('O laudo ainda não mudou (só muda quando a Doutora confirmar)', () => L.ests[0].linhas[1].t === alvo);

      g.decidir('confirmar', ['t1'], voz, null); await ponte.pronto();
      b = await banco(); await relerLaudo();
      confere('Confirmar grava marina_historico (propor → confirmar)', () => b.historico.map(h => h.acao).join() === 'propor,confirmar');
      confere('E o texto entrou no laudo, na mesma linha', () => L.ests[0].linhas[1].t === 'Esteatose hepática leve.');

      propor({ id: 't2', tipo: 'tirar_estrutura', est: e2.nome, origem: 'pc', falou: 'teste' }); await ponte.pronto();
      g.decidir('rejeitar', ['t2'], voz, null); await ponte.pronto();
      b = await banco(); await relerLaudo();
      confere('Rejeitar: sem amarelo e a estrutura continua', () => !b.propostas.length && L.ests.some(e => e.nome === e2.nome));

      MZ.marcarRevisada(key, e1.nome, true); await ponte.pronto();
      b = await banco();
      confere('Marcar como revisada grava no banco', () => e1.nome in b.revisadas);

      const linha = L.ests[1].linhas[0].t;
      propor({ id: 't3', tipo: 'mover', est: e2.nome, alvo: linha, modo: 'fim', origem: 'pc', falou: '(botão)' });
      g.decidir('confirmar', ['t3'], { onde: 'pc', origem: 'manual' }, null); await ponte.pronto();
      await relerLaudo();
      confere('Botão da Doutora entra direto (sem amarelo)', () => L.ests[1].linhas[L.ests[1].linhas.length - 1].t === linha && !MZ.propostasDe(key).length);

      let disse = await g.desfazer(key, voz); await relerLaudo();
      confere('Desfazer volta o botão: ' + disse, () => L.ests[1].linhas[0].t === linha);
      disse = await g.desfazer(key, voz); b = await banco();
      confere('Desfazer de novo: a rejeição volta ao amarelo — ' + disse, () => b.propostas.length === 1 && MZ.propostasDe(key).length === 1);

      await tela.invokeMethodAsync('MudarEmOutroAparelho', laudo);
      const id = MZ.propostasDe(key)[0].id;
      g.decidir('confirmar', [id], voz, null); await ponte.pronto();
      b = await banco(); await relerLaudo();
      const ult = avisos[avisos.length - 1];
      confere('Mudou em outro aparelho: o banco recusa e nada muda', () => ult.erro && ult.erro.conflito && L.ests.some(e => e.nome === e2.nome) && b.propostas.length === 1);
      confere('A Marina fica com a sugestão como está no banco', () => MZ.propostasDe(key).length === 1 && /outro aparelho/.test(MZ.propostasDe(key)[0].nova ? MZ.propostasDe(key)[0].nova.t : ''));

      g.decidir('rejeitar', [MZ.propostasDe(key)[0].id], voz, null); await ponte.pronto();
      b = await banco();
      confere('Rejeitar a que mudou: laudo limpo, sem amarelo', () => !b.propostas.length);
    } catch (e) {
      res.push({ ok: false, titulo: 'Parou no meio: ' + (e && e.message ? e.message : e) });
    } finally { parar(); }
    return res;
  }
  const api = { rodar };
  raiz.EconMarinaTeste = api;
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof window !== 'undefined' ? window : globalThis);
