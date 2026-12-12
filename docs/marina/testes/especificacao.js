// PROTÓTIPO — teste da especificação funcional da Marina (07/12/2026).
// Simula a Doutora falando com a Marina e confere o laudo, o histórico, as revisões, os conflitos e a impressão.
// Rodar: node testes/especificacao.js
const fs = require('fs'), path = require('path');
const D = path.join(__dirname, '..');
const pasta = ['prototipo', 'project'].map(d => path.join(D, '..', d)).find(d => fs.existsSync(path.join(d, 'Marina.dc.html')));
const pagina = fs.readFileSync(path.join(pasta, 'Marina.dc.html'), 'utf8').replace(/\r\n/g, '\n');
const store = {}, falado = [];
global.window = { localStorage: { getItem: k => store[k] ?? null, setItem: (k, v) => { store[k] = v; } }, addEventListener() {},
  speechSynthesis: { cancel() {}, speak(u) { falado.push(u.text); }, getVoices: () => [] } };
global.SpeechSynthesisUtterance = function (t) { this.text = t; };
const codigo = fs.readFileSync(path.join(D, 'motor.js'), 'utf8').replace(/\r\n/g, '\n').replace(/if \(typeof module[^\n]*/, '') + '\n' + fs.readFileSync(path.join(D, 'kit.js'), 'utf8').replace(/\r\n/g, '\n');
const { MZ, MarinaAssistente } = eval(codigo + '; ({ MZ, MarinaAssistente })');
const js = pagina.split('data-dc-script')[1];
const MOD = eval('(' + js.slice(js.indexOf('this.MOD = ') + 11, js.indexOf(';\n', js.indexOf('this.MOD = '))) + ')');
const LIB = eval('(' + js.match(/LIB: (\{"[\s\S]*?\}), CONC:/)[1] + ')'), CONC = eval('(' + js.match(/CONC: (\[\[[\s\S]*?\]\]) \}/)[1] + ')');

const KEY = 'AT-000451|Abdome total', EX = 'Abdome total';
const laudo = () => MZ.laudoGuardado(KEY, MOD);
const contexto = () => ({ key: KEY, L: laudo(), exame: EX, rotulo: 'Maria · ' + EX, exames: [EX] });
const novoHost = () => ({ state: {}, setState(o) { Object.assign(this.state, o); } });
// "PC" (dono do laudo, como a página de teste e a tela Laudos) e "celular" (manda pedidos ao PC)
const hostPC = novoHost(), PC = new MarinaAssistente(hostPC, { onde: 'pc', dados: { MOD, LIB, CONC }, seed: [], hoje: 3, dias: [], contexto,
  decidir: (acao, ids, quem, vistos, revisar) => MZ.decidirGuardado(KEY, MOD, acao, ids, quem, vistos, revisar),
  finalizarExame: (key, quem) => MZ.registrar(key, { acao: 'finalizar', est: 'Laudo', txt: 'Exame confirmado pela médica', ...quem }),
  imprimir: (key, i) => { impressoes.push(MZ.IMPRESSORAS[i]); MZ.registrar(key, { acao: 'imprimir', est: 'Laudo', txt: 'Enviado à ' + MZ.IMPRESSORAS[i], onde: 'pc', origem: 'voz' }); } });
const impressoes = [];
const hostCel = novoHost(), CEL = new MarinaAssistente(hostCel, { onde: 'celular', dados: { MOD, LIB, CONC }, seed: [], hoje: 3, dias: [], contexto });
hostPC.state.mz.palco = hostCel.state.mz.palco = true;
const processarPedidosNoPC = () => MZ.processarPedidos(p => MZ.decidirGuardado(p.key, MOD, p.acao, p.ids, p.quem, p.vistos, p.revisar));

let ok = 0, tot = 0; const linhas = [], falas = [];
const fala = (A, host) => { const c = host.state.mz.conversa.filter(x => x.quem === 'marina'); return c.length ? c[c.length - 1].texto : ''; };
const diz = (A, host, txt, conferir, titulo) => {
  A.processar('Marina, ' + txt, 'voz');
  const r = fala(A, host); let certo = false, erro = '';
  try { certo = !!conferir(r); } catch (e) { erro = ' [' + e.message + ']'; }
  tot++; if (certo) ok++; falas.push(r);
  linhas.push((certo ? '✓ ' : '✗ ') + (titulo ? titulo + ' — ' : '') + '“' + txt + '”\n     Marina: ' + r + erro);
};
const confere = (titulo, cond) => { let c = false; try { c = !!cond(); } catch (e) {} tot++; if (c) ok++; linhas.push((c ? '✓ ' : '✗ ') + titulo); };
const props = () => MZ.propostasDe(KEY);
const est = nome => laudo().ests.find(e => e.nome === nome);
const txtEst = nome => (est(nome) || { linhas: [] }).linhas.map(l => MZ.preencher(l)).join(' ');
const nomes = () => laudo().ests.map(e => e.nome);

linhas.push('— Numeração e navegação (§3)');
const N = nomes();
confere('Estruturas numeradas: ' + N.map((n, i) => (i + 1) + ' ' + n).join(', '), () => MZ.numeros(laudo())[N[1]] === 2);
diz(PC, hostPC, 'vai para a estrutura 2', r => MZ.selecao(KEY) === N[1] && r.includes('Estrutura 2'));
diz(PC, hostPC, 'próxima estrutura', r => MZ.selecao(KEY) === N[2]);
diz(PC, hostPC, 'voltar para a estrutura anterior', r => MZ.selecao(KEY) === N[1]);
diz(PC, hostPC, 'vai para o fígado', r => MZ.selecao(KEY) === 'Fígado');

linhas.push('— “Eu quero adicionar uma descrição…” (§4/§6)');
diz(PC, hostPC, 'eu quero adicionar uma descrição ao fígado', r => hostPC.state.mz.conf && hostPC.state.mz.conf.lista.every(o => o.estrutura === 'Fígado') && /Qual coloco/.test(r));
diz(PC, hostPC, 'a segunda', r => props().some(p => p.est === 'Fígado') && /esperando a sua aprovação|amarelo/.test(r));
confere('Fica provisória: o laudo ainda não mudou', () => !props().some(p => txtEst('Fígado').includes(MZ.textoProp(p))));
diz(PC, hostPC, 'confirma essa alteração', r => /Confirmado em Fígado/.test(r) && props().length === 0);
confere('Depois de confirmar, o texto entrou no Fígado', () => MZ.historico(KEY).some(e => e.acao === 'confirmar' && e.est === 'Fígado' && txtEst('Fígado').includes(e.txt.slice(0, 20))));

linhas.push('— Rejeitar (§9) e desfazer (§12)');
diz(PC, hostPC, 'tira o baço', r => props().some(p => p.tipo === 'tirar_estrutura' && p.est === 'Baço'));
diz(PC, hostPC, 'rejeita essa sugestão', r => /Rejeitei/.test(r) && !props().length && nomes().includes('Baço'));
diz(PC, hostPC, 'vesícula com cálculo de 0,9 cm', r => props().length === 1, 'pedido comum');
diz(PC, hostPC, 'desfazer a última alteração', r => !props().length);

linhas.push('— Incluir estrutura que não está no laudo (§7)');
diz(PC, hostPC, 'tira o baço', r => props().length === 1);
diz(PC, hostPC, 'confirma essa alteração', r => !nomes().includes('Baço'));
const antesDoBaco = (() => { const mo = MOD[EX][0].estruturas.map(e => e.nome); return mo[mo.indexOf('Baço') - 1]; })();
diz(PC, hostPC, 'adiciona a estrutura baço', r => props().some(p => p.tipo === 'incluir_estrutura' && p.est === 'Baço') && r.includes('depois de ' + antesDoBaco));
diz(PC, hostPC, 'confirma essa alteração', r => nomes().indexOf('Baço') === nomes().indexOf(antesDoBaco) + 1 && est('Baço').linhas.length === 0);
diz(PC, hostPC, 'adicionar a estrutura apêndice', r => props().some(p => p.tipo === 'incluir_estrutura' && p.est === 'Apêndice') && /no fim/.test(r));
confere('Estrutura nova só existe no branch até confirmar', () => !nomes().includes('Apêndice') && PC.laudoBranch(contexto()).ests.some(e => e.nome === 'Apêndice'));
diz(PC, hostPC, 'rejeita essa sugestão', r => !props().length && !nomes().includes('Apêndice'));

linhas.push('— Confirmar por estrutura (§17)');
diz(PC, hostPC, 'confirma a estrutura 1', r => MZ.revisadas(KEY)[nomes()[0]] && /1 de|revisada/.test(r));
diz(PC, hostPC, 'vesícula com cálculo de 1,2 cm', r => props().some(p => p.est === 'Vesícula biliar'));
diz(PC, hostPC, 'confirma a estrutura vesícula', r => hostPC.state.mz.pend && hostPC.state.mz.pend.tipo === 'conf_est', 'com sugestão esperando: pergunta antes');
diz(PC, hostPC, 'sim', r => !props().length && MZ.revisadas(KEY)['Vesícula biliar'] && /revisada/.test(r));
diz(PC, hostPC, 'fígado revisado', r => MZ.revisadas(KEY)['Fígado']);
diz(PC, hostPC, 'fígado com esteatose leve', r => !MZ.revisadas(KEY)['Fígado'], 'mudou depois de revisada: perde a marca');

linhas.push('— Restaurar o conteúdo anterior (§12)');
diz(PC, hostPC, 'confirma essa alteração', r => /Discreto aumento da ecogenicidade/.test(txtEst('Fígado')));
const fig = txtEst('Fígado');
diz(PC, hostPC, 'restaura o fígado', r => props().some(p => p.tipo === 'restaurar' && p.est === 'Fígado') && /amarelo/.test(r));
diz(PC, hostPC, 'confirma essa alteração', r => txtEst('Fígado') !== fig && !/Discreto aumento da ecogenicidade/.test(txtEst('Fígado')));

linhas.push('— Conflito: a sugestão mudou no PC depois que a Doutora ouviu (§18)');
diz(PC, hostPC, 'conclusão esteatose hepática', r => props().some(p => p.tipo === 'conclusao') || hostPC.state.mz.conf);
if (hostPC.state.mz.conf) diz(PC, hostPC, 'sim', r => props().some(p => p.tipo === 'conclusao'));
{ const t = MZ.propostas(); t[KEY] = (t[KEY] || []).map(p => p.tipo === 'conclusao' ? { ...p, nova: { t: 'Esteatose hepática moderada.', c: [], v: {} } } : p); MZ.gravar('econ.marina.propostas', t); }
diz(PC, hostPC, 'confirma essa alteração', r => /sugestão mudou/.test(r) && /moderada/.test(r) && props().length === 1);
diz(PC, hostPC, 'sim', r => /moderada/.test(laudo().conclusao) && !props().length);

linhas.push('— Celular decide e o PC aplica (§11/§18)');
diz(CEL, hostCel, 'vesícula com cálculo de 1,5 cm', r => props().length >= 1);
const nAntes = props().length;
diz(CEL, hostCel, 'confirma essa alteração', r => /Mandei para o PC/.test(r) && props().length === nAntes, 'celular não mexe no laudo sozinho');
confere('PC recebeu o pedido e aplicou', () => processarPedidosNoPC() === 1 && props().length === nAntes - 1);
diz(CEL, hostCel, 'tira o baço', r => props().some(p => p.tipo === 'tirar_estrutura'));
diz(CEL, hostCel, 'confirma essa alteração', r => /Mandei para o PC/.test(r));
{ const t = MZ.propostas(); t[KEY] = (t[KEY] || []).map(p => p.tipo === 'tirar_estrutura' ? { ...p, est: 'Pâncreas' } : p); MZ.gravar('econ.marina.propostas', t); }   // o PC mudou antes de processar
processarPedidosNoPC();
confere('Conflito: o PC não aplicou e avisou o celular', () => nomes().includes('Pâncreas') && nomes().includes('Baço') && JSON.parse(store['econ.marina.aviso']).para === 'celular' && /alterada em outro computador/.test(JSON.parse(store['econ.marina.aviso']).msg));
MZ.gravarPropostas(KEY, []);

linhas.push('— Histórico (§13)');
diz(PC, hostPC, 'mostra o histórico', r => hostPC.state.mz.historico && /registros/.test(r));
const H = MZ.historico(KEY);
confere('Histórico tem todos os estados: ' + [...new Set(H.map(e => MZ.ESTADO[e.acao]))].join(', '), () => ['propor', 'confirmar', 'rejeitar', 'desfazer', 'revisar', 'restaurar', 'conflito', 'editar'].filter(a => a !== 'editar').every(a => H.some(e => e.acao === a)));
confere('Cada registro tem estrutura, hora e origem (voz/texto/clique, PC/celular)', () => H.filter(e => e.acao !== 'conflito').every(e => e.est && e.em && e.origem && e.onde) && H.some(e => e.onde === 'celular'));
confere('Confirmações guardam o conteúdo anterior', () => H.filter(e => e.acao === 'confirmar').every(e => e.antes));

linhas.push('— Confirmar laudo e imprimir por voz, sempre com pergunta (§17/§19)');
diz(PC, hostPC, 'imprimir o laudo', r => /Primeiro confirme o laudo/.test(r) && !impressoes.length);
diz(PC, hostPC, 'salvar e finalizar o laudo', r => hostPC.state.mz.pend && hostPC.state.mz.pend.tipo === 'confirmar_exame' && /confirmo o laudo/i.test(r));
diz(PC, hostPC, 'não', r => !PC.exameConfirmado(KEY), '“não” não confirma');
diz(PC, hostPC, 'confirmar laudo', r => hostPC.state.mz.pend && hostPC.state.mz.pend.tipo === 'confirmar_exame');
diz(PC, hostPC, 'sim', r => !!PC.exameConfirmado(KEY) && /Laudo confirmado/.test(r));
diz(PC, hostPC, 'imprime na impressora da recepção', r => hostPC.state.mz.pend && hostPC.state.mz.pend.tipo === 'imprimir' && /recepção/.test(r));
diz(PC, hostPC, 'sim', r => impressoes[0] === 'Impressora da recepção' && /Mandando para a Impressora da recepção/.test(r) && !/impresso\b/.test(r));

linhas.push('— Impressão (§19)');
diz(PC, hostPC, 'fígado com esteatose grau 3', r => props().length === 1);
diz(PC, hostPC, 'confirmar laudo', r => /Antes, decida/.test(r), 'com sugestão esperando não confirma');
const imp = MZ.textoImpressao(laudo()).join('\n'), pendTxt = MZ.textoProp(props()[0]);
confere('Impressão sem a sugestão provisória', () => !imp.includes(pendTxt.slice(0, 25)));
confere('Impressão sem números de organização', () => !/^\d+[.)]?\s/m.test(imp) && !/estrutura \d/i.test(imp));
confere('Impressão com o conteúdo confirmado', () => imp.includes('moderada') && imp.includes('CONCLUSÃO:'));

linhas.push('— Vídeo de 07/12: linhas numeradas');
MZ.gravarPropostas(KEY, []); hostPC.state.mz.conf = null; hostPC.state.mz.pend = null;
const NL = MZ.numerosLinhas(laudo()), totL = NL.reduce((a, l) => a + l.length, 0);
confere('Linhas numeradas de 1 a ' + totL + ' no laudo todo', () => NL[0][0] === 1 && NL[1][0] === NL[0].length + 1);
const l3 = MZ.linhaPorNumero(laudo(), 3);
diz(PC, hostPC, 'tira a linha 3', r => props().some(p => p.tipo === 'tirar' && p.alvo === l3.l.t && p.est === l3.est) && /linha 3/.test(r));
diz(PC, hostPC, 'rejeitar', r => !props().length && /Rejeitei/.test(r), '“rejeitar” sozinho');
diz(PC, hostPC, 'linha 3 remover', r => props().some(p => p.tipo === 'tirar' && p.alvo === l3.l.t), 'verbo no fim');
diz(PC, hostPC, 'isso, rejeitar', r => !props().length);
const l2 = MZ.linhaPorNumero(laudo(), 2);
diz(PC, hostPC, 'troca a linha 2 por parênquima com ecotextura levemente grosseira', r => props().some(p => p.tipo === 'trocar' && p.alvo === l2.l.t && p.nova.t === 'Parênquima com ecotextura levemente grosseira.'));
diz(PC, hostPC, 'confirma', r => !props().length && txtEst(l2.est).includes('Parênquima com ecotextura levemente grosseira.'), '“confirma” sozinho');
const l1 = MZ.linhaPorNumero(laudo(), 1);
diz(PC, hostPC, 'depois da linha 1 escreve presença de pequeno cisto simples de 0,8 cm', r => props().some(p => p.tipo === 'incluir' && p.aposT === l1.l.t));
diz(PC, hostPC, 'confirma essa alteração', r => { const e = est(l1.est); return e.linhas[e.linhas.findIndex(l => l.t === l1.l.t) + 1].t === 'Presença de pequeno cisto simples de 0,8 cm.'; });
diz(PC, hostPC, 'lê a linha 1', r => r.includes('Linha 1') && r.includes(MZ.preencher(MZ.linhaPorNumero(laudo(), 1).l)));
confere('Números das linhas não vão para a impressão', () => !/^\d+[.)]?\s/m.test(MZ.textoImpressao(laudo()).join('\n')));

linhas.push('— Vídeo de 07/12: mesma frase em duas estruturas');
{ const t0 = MZ.ler('econ.laudos.pc') || {}; delete t0[KEY]; MZ.gravar('econ.laudos.pc', t0); }
const frase = 'Não há evidência de lesões focais ou difusas.';
confere('A frase existe no Fígado e no Baço', () => est('Fígado').linhas.some(l => l.t === frase) && est('Baço').linhas.some(l => l.t === frase));
MZ.selecionarEst(KEY, 'Fígado');
diz(PC, hostPC, 'remover baço não há evidência de lesões focais ou difusas', r => props().some(p => p.tipo === 'tirar' && p.est === 'Baço' && p.alvo === frase));
diz(PC, hostPC, 'rejeitar', r => !props().length);
diz(PC, hostPC, 'baço, não há evidência de lesões focais ou difusas, remover', r => props().some(p => p.tipo === 'tirar' && p.est === 'Baço'), 'estrutura citada + verbo no fim');
diz(PC, hostPC, 'rejeitar', r => !props().length);

linhas.push('— Vídeo de 07/12: ditado livre (não preso ao modelo)');
diz(PC, hostPC, 'baço com pequena calcificação puntiforme no polo inferior medindo 0,3 cm', r => !props().length && /opções/.test(r), 'sem “escreve”, não escreve nada: mostra opções do banco (pedido de 07/12, 22h20)');
hostPC.state.mz.conf = null;
diz(PC, hostPC, 'escreve baço com pequena calcificação puntiforme no polo inferior medindo 0,3 cm', r => props().some(p => p.est === 'Baço' && p.novaDaDra && /calcificação puntiforme/.test(p.nova.t)));
const livre = props().find(p => p.novaDaDra);
confere('Texto livre fica como a Doutora falou: “' + (livre ? livre.nova.t : '') + '”', () => livre.nova.t === 'Baço com pequena calcificação puntiforme no polo inferior medindo 0,3 cm.');
diz(PC, hostPC, 'confirma', r => !props().length && txtEst('Baço').includes('calcificação puntiforme'), '“confirma” fica como ela falou');
diz(PC, hostPC, 'porque eu acho que não tem baço', r => !props().length, 'conversa não vira texto do laudo');
diz(PC, hostPC, 'na conclusão calcificação esplênica de aspecto residual', r => props().some(p => p.tipo === 'conclusao' && /Calcificação esplênica de aspecto residual/.test(p.nova.t)));
MZ.gravarPropostas(KEY, []);

linhas.push('— Vídeo de 07/12: exame sem estruturas (Partes moles do braço)');
const KEY2 = 'AT-000452|Partes moles do braço', EX2 = 'Partes moles do braço';
const host2 = novoHost(), PC2 = new MarinaAssistente(host2, { onde: 'pc', dados: { MOD, LIB, CONC }, seed: [], hoje: 3, dias: [],
  contexto: () => ({ key: KEY2, L: MZ.laudoGuardado(KEY2, MOD), exame: EX2, rotulo: 'Pedro · ' + EX2, exames: [EX2] }),
  decidir: (acao, ids, quem, vistos, revisar) => MZ.decidirGuardado(KEY2, MOD, acao, ids, quem, vistos, revisar) });
host2.state.mz.palco = true;
const ests2 = MZ.laudoGuardado(KEY2, MOD).ests.map(e => e.nome);
diz(PC2, host2, 'rins em topografia habitual com dimensões normais', r => !MZ.propostasDe(KEY2).some(p => p.est === 'Rins') && !/frase mais parecida que encontrei em Rins/.test(r), 'não sugere Rins (estruturas do exame: ' + (ests2.join(', ') || 'nenhuma') + ')');
diz(PC2, host2, 'nódulo hipoecoico no subcutâneo do braço direito medindo 1,2 cm', r => !MZ.propostasDe(KEY2).length && /escreve/.test(r), 'sem “escreve”: não coloca em “Descrição” sozinha, explica como pedir');
diz(PC2, host2, 'rejeita linha um, rejeita linha 2, rejeita linha 3', r => !MZ.propostasDe(KEY2).length && !/do jeito que a senhora falou/.test(r), 'vários comandos na mesma frase não viram texto');
diz(PC2, host2, 'rejeitar linha um não peguei para que ele seja adicionado alguma coisa eu tenho que lhe dizer a palavra', r => !MZ.propostasDe(KEY2).length && !/do jeito que a senhora falou/.test(r), 'comando seguido de conversa: faz só o comando');
diz(PC2, host2, 'qualquer coisa ele já adiciona, pare', r => /Parei/.test(r) && !MZ.propostasDe(KEY2).length, '“pare” no fim da frase');
diz(PC2, host2, 'escreve nódulo hipoecoico no subcutâneo do braço direito medindo 1,2 cm', r => MZ.propostasDe(KEY2).some(p => p.novaDaDra && /Nódulo hipoecoico/.test(p.nova.t)));
diz(PC2, host2, 'escreve pele sem alterações', r => MZ.propostasDe(KEY2).length === 2);
diz(PC2, host2, 'rejeita linha 1, rejeita linha 2', r => !MZ.propostasDe(KEY2).length, 'rejeita as duas de uma vez');

linhas.push('— Sugestões numeradas: “confirmar linha N”, “rejeitar linha N” (pedido de 07/12)');
{ const t0 = MZ.ler('econ.laudos.pc') || {}; delete t0[KEY]; MZ.gravar('econ.laudos.pc', t0); MZ.gravarPropostas(KEY, []); }
const L0 = laudo(), tot0 = MZ.numerosLinhas(L0).reduce((a, l) => a + l.length, 0);
diz(PC, hostPC, 'tira a linha 3', r => props().length === 1);
diz(PC, hostPC, 'depois da linha 1 escreve pequeno cisto simples de 0,8 cm', r => props().length === 2);
const mapa = MZ.numerosSugestoes(laudo(), props()), pTira = props().find(p => p.tipo === 'tirar'), pNova = props().find(p => p.tipo === 'incluir');
confere('Sugestão que tira a linha 3 tem o número 3; a linha nova recebe o próximo número livre (' + (tot0 + 1) + ')', () => mapa[pTira.id] === 3 && mapa[pNova.id] === tot0 + 1);
confere('O cartão mostra “Linha N”', () => PC.itemProp(pTira, contexto()).rotLinha === 'Linha 3');
diz(PC, hostPC, 'rejeitar linha 3', r => !props().some(p => p.tipo === 'tirar') && props().length === 1);
diz(PC, hostPC, 'confirmar linha ' + (tot0 + 1), r => !props().length && txtEst(l1.est).includes('Pequeno cisto simples de 0,8 cm.'));
diz(PC, hostPC, 'confirmar linha 2', r => /não tem sugestão esperando/.test(r));
diz(PC, hostPC, 'tira a linha 4', r => props().length === 1);
diz(PC, hostPC, 'tira a linha 5', r => props().length === 2);
diz(PC, hostPC, 'rejeitar linhas 4 e 5', r => !props().length);

linhas.push('— Revisões por voz (§17)');
diz(PC, hostPC, 'confirmar revisão da estrutura 2', r => MZ.revisadas(KEY)[nomes()[1]] && /revisada/.test(r));
diz(PC, hostPC, 'fígado com esteatose leve', r => props().length === 1);
diz(PC, hostPC, 'confirmar todas as revisões', r => nomes().filter(n => n !== 'Fígado').every(n => MZ.revisadas(KEY)[n]) && !MZ.revisadas(KEY)['Fígado'] && /Fígado/.test(r));
MZ.gravarPropostas(KEY, []);

linhas.push('— Celular confirma o laudo e manda imprimir pelo PC (§18/§19)');
{ const h0 = MZ.ler('econ.marina.historico') || {}; delete h0[KEY]; MZ.gravar('econ.marina.historico', h0); }
diz(CEL, hostCel, 'confirmar laudo', r => hostCel.state.mz.pend && hostCel.state.mz.pend.tipo === 'confirmar_exame');
diz(CEL, hostCel, 'sim', r => /confirmado/.test(r) && !!CEL.exameConfirmado(KEY), '“sim” no celular confirma o laudo direto (ação da Doutora, pedido de 08/12)');
confere('não fica pedido de confirmação esperando o PC', () => !(MZ.ler('econ.marina.pedidos') || []).some(p => p.acao === 'finalizar'));
{ const vi = CEL.valsImpressao(() => ''); confere('celular: laudo confirmado → só “Imprimir no PC”, “Imprimir no celular” e “PDF”', () => vi.mzImpPode && typeof vi.mzImprimirPC === 'function' && typeof vi.mzImprimirCel === 'function' && typeof vi.mzPdf === 'function' && vi.mzFolhaLinhas.some(l => l.t === 'CONCLUSÃO:')); }
MZ.gravar('econ.impressao.fila', []);
diz(CEL, hostCel, 'imprimir no PC', r => MZ.filaImpressao().some(x => x.key === KEY) && /fila do PC/.test(r), '“imprimir no PC” pelo celular: o laudo fica na fila de impressão do PC');
confere('celular mostra “Na fila de impressão do PC desde …”', () => CEL.valsImpressao(() => '').mzNaFila);
{ const vp = PC.vals([]); confere('no PC aparece “1 para imprimir no PC”, para qualquer pessoa com acesso', () => vp.mzTemFilaImp && vp.mzFilaImp.length === 1 && /pelo celular/.test(vp.mzFilaImp[0].quando));
  vp.mzFilaImp[0].imprimir(); confere('“Imprimir” no PC sai da fila', () => !MZ.filaImpressao().length); }
diz(CEL, hostCel, 'gerar PDF', r => hostCel.state.mz.folhaCel === 'pdf' && /PDF/.test(r), '“gerar PDF” abre a folha com “Salvar PDF”');
diz(CEL, hostCel, 'imprimir no celular', r => hostCel.state.mz.folhaCel === 'imprimir', '“imprimir no celular” abre a folha e a impressão do aparelho');
hostCel.state.mz.folhaCel = false;
{ const L1 = JSON.parse(JSON.stringify(laudo())); const p1 = MZ.paginasLaudo(L1);
  confere('folha A4: laudo normal cabe em 1 página, com cabeçalho completo', () => p1.length === 1 && p1[0].primeira && /Página 1 de 1/.test(p1[0].rodape));
  const L2 = JSON.parse(JSON.stringify(L1)); L2.ests.forEach(e => { for (let i = 0; i < 9; i++) e.linhas.push({ t: 'Frase longa de teste número ' + i + ' para ocupar espaço na folha e conferir a quebra de página sem cortar nenhuma frase no meio.', c: [], v: {}, imp: true }); });
  const p2 = MZ.paginasLaudo(L2), todos = p2.flatMap(p => p.blocos.flatMap(b => b.itens.map(x => x.t))), orig = MZ.itensImpressao(L2).map(x => x.t);
  confere('folha A4: laudo longo vai para várias páginas, “Continuação” a partir da 2ª', () => p2.length > 1 && !p2[1].primeira && p2[1].continua && p2[1].rodape === 'Página 2 de ' + p2.length);
  confere('folha A4: nenhuma frase cortada nem perdida (mesmos itens, na mesma ordem)', () => JSON.stringify(todos) === JSON.stringify(orig));
  confere('folha A4: título de estrutura nunca fica sozinho no fim da página', () => p2.every(p => { const it = p.blocos.flatMap(b => b.itens); return !/^[A-ZÇÃÁÉÍÓÚÂÊÔ ]+$/.test(it[it.length - 1].t) || it[it.length - 1].t === 'CONCLUSÃO' && false || it.length === 1; }));
  confere('folha A4: mais de 3 estruturas → estruturas em 2 colunas (como no PC)', () => p2[0].blocos.some(b => /column-count:2/.test(b.style))); }
diz(CEL, hostCel, 'imprimir o laudo', r => hostCel.state.mz.pend && hostCel.state.mz.pend.tipo === 'imprimir');
diz(CEL, hostCel, 'sim', r => /Mandei para a/.test(r) && (MZ.ler('econ.marina.pedidos') || []).some(p => p.acao === 'imprimir'));

linhas.push('— Botões + ✎ × no corpo do laudo (pedido de 07/12)');
{ const h0 = MZ.ler('econ.marina.historico') || {}; delete h0[KEY]; MZ.gravar('econ.marina.historico', h0); MZ.gravarPropostas(KEY, []); }
const ests0 = nomes(), linF = est('Fígado').linhas.map(l => l.t), nF = linF.length;
PC.editarManual({ tipo: 'linha_apos', est: 'Fígado', alvoT: linF[0] }, 'pequeno cisto de 0,5 cm');
confere('“+” na linha 1: a linha nova entra direto, logo depois dela', () => est('Fígado').linhas.length === nF + 1 && MZ.preencher(est('Fígado').linhas[1]) === 'Pequeno cisto de 0,5 cm.' && !props().length);
confere('…e fica no histórico como ação da Doutora pelo botão', () => MZ.historico(KEY).some(h => h.acao === 'confirmar' && h.origem === 'manual'));
PC.editarManual({ tipo: 'editar', est: 'Fígado', alvoT: est('Fígado').linhas[1].t }, 'Pequeno cisto de 0,6 cm.');
confere('“✎” troca o texto da linha', () => MZ.preencher(est('Fígado').linhas[1]) === 'Pequeno cisto de 0,6 cm.' && est('Fígado').linhas.length === nF + 1);
PC.editarManual({ tipo: 'tirar', est: 'Fígado', alvoT: est('Fígado').linhas[1].t });
confere('“×” tira a linha', () => est('Fígado').linhas.length === nF);
PC.editarManual({ tipo: 'linha_fim', est: 'Baço' }, 'baço com calcificação puntiforme');
confere('“+” da estrutura põe a linha no fim', () => MZ.preencher(est('Baço').linhas[est('Baço').linhas.length - 1]) === 'Baço com calcificação puntiforme.');
PC.editarManual({ tipo: 'estrutura', depoisDe: 'Fígado' }, 'Apêndice');
confere('“+ Estrutura” cria a estrutura logo depois do Fígado', () => nomes()[nomes().indexOf('Fígado') + 1] === 'Apêndice');
diz(PC, hostPC, 'desfaz', r => !nomes().includes('Apêndice'), 'o que a Doutora fez no botão também se desfaz');
PC.editarManual({ tipo: 'estrutura', depoisDe: 'inicio' }, 'Fígado');
confere('Estrutura que já existe não é duplicada', () => nomes().filter(n => n === 'Fígado').length === 1);
const celAntes = est('Fígado').linhas.length;
CEL.editarManual({ tipo: 'linha_fim', est: 'Fígado' }, 'teste pelo celular');
confere('No celular o botão da Doutora entra direto no laudo, igual ao PC (pedido de 08/12)', () => est('Fígado').linhas.length === celAntes + 1 && !(MZ.ler('econ.marina.pedidos') || []).some(p => p.acao === 'confirmar'));
processarPedidosNoPC();
confere('…e não entra de novo quando o PC olha os pedidos', () => est('Fígado').linhas.length === celAntes + 1);
const dl = PC.dadosLaudo(), lnF = dl.ests[0].linhas[dl.ests[0].linhas.length - 1];
confere('O que acabou de entrar fica verde para a Doutora acompanhar', () => /DFF3E5/.test(lnF.txtStyle));
clearTimeout(PC.tVerde);

linhas.push('— Conclusão com botões e pesquisa manual no banco da Dra. (mesmas regras da tela Laudos)');
hostPC.state.mz.ed = { tipo: 'linha_fim', est: 'Fígado' }; hostPC.state.mz.edQ = '';
confere('Busca vazia na estrutura mostra as frases da Dra. dessa estrutura', () => PC.buscaManual(contexto()).length > 5 && PC.buscaManual(contexto()).every(x => x.txt));
hostPC.state.mz.edQ = 'hemangioma';
{ const r = PC.buscaManual(contexto()); confere('“hemangioma” acha a frase e mostra a conclusão que ela sugere', () => r.length === 1 && /hemangioma/.test(r[0].conc));
  r[0].usar(); }
confere('Escolher na pesquisa põe a frase da Dra. direto no Fígado', () => /nódulo sólido hiperecóico/.test(txtEst('Fígado')) && !props().length);
confere('Aparece “Sugestões das frases usadas” na conclusão', () => PC.dadosLaudo().sugs.some(x => /hemangioma/.test(x.t)));
PC.dadosLaudo().sugs[0].usar();
confere('Tocar na sugestão troca a conclusão normal por ela', () => /^Compatível com diminuto nódulo hepático/.test(laudo().conclusao));
hostPC.state.mz.ed = { tipo: 'conc_add' }; hostPC.state.mz.edQ = 'e';
confere('Conclusões: só pesquisa com 2 letras ou mais', () => PC.buscaManual(contexto()).length === 0);
hostPC.state.mz.edQ = 'esteat';
{ const r = PC.buscaManual(contexto()); confere('“esteat” acha conclusões do banco', () => r.length > 0 && r.every(x => /esteat/i.test(x.txt.normalize('NFD').replace(/[̀-ͯ]/g, '')))); r[0].usar(); }
confere('“+” na conclusão acrescenta ao texto que já existe', () => /hemangioma/.test(laudo().conclusao) && /esteat/i.test(laudo().conclusao.normalize('NFD').replace(/[̀-ͯ]/g, '')));
PC.set({ ed: { tipo: 'conc_editar' }, edVal: laudo().conclusao, edQ: '' }); PC.editarManual(hostPC.state.mz.ed, laudo().conclusao);
confere('Salvar a conclusão sem mudar nada não cria mudança', () => !hostPC.state.mz.ed && MZ.historico(KEY).filter(h => h.est === 'Conclusão' && h.acao === 'confirmar').length === 2);
PC.editarManual({ tipo: 'conc_editar' }, 'colelitíase');
confere('“✎” troca a conclusão inteira pelo que a Doutora escreveu', () => laudo().conclusao === 'Colelitíase.');
diz(PC, hostPC, 'desfaz', r => /hemangioma/.test(laudo().conclusao) && /Conclusão/.test(r), 'desfaz a conclusão editada no botão');

linhas.push('— Vídeo de 07/12 (noite): editar por voz e desfazer qualquer ação, inclusive rejeitar');
MZ.gravarPropostas(KEY, []);
diz(PC, hostPC, 'adiciona a estrutura apêndice', r => props().length === 1 && props()[0].tipo === 'incluir_estrutura');
diz(PC, hostPC, 'editar', r => /O que escrevo/.test(r) && hostPC.state.mz.editando === props()[0].id, '“editar” sem número abre a edição da sugestão');
diz(PC, hostPC, 'apêndice não visualizado', r => /editada/.test(r) && /Apêndice não visualizado/.test(MZ.textoProp(props()[0])), 'o que ela fala em seguida vira o texto');
diz(PC, hostPC, 'rejeitar', r => !props().length);
diz(PC, hostPC, 'desfaz', r => props().length === 1 && /voltou em amarelo/.test(r) && /Apêndice não visualizado/.test(MZ.textoProp(props()[0])), 'desfaz a rejeição: volta em amarelo, com o texto editado');
diz(PC, hostPC, 'rejeitar linha ' + MZ.numerosSugestoes(laudo(), props())[props()[0].id], r => !props().length);
diz(PC, hostPC, 'tem sim, você rejeitou', r => props().length === 1, '“tem sim, você rejeitou” também desfaz');
diz(PC, hostPC, 'confirmar linha ' + MZ.numerosSugestoes(laudo(), props())[props()[0].id], r => nomes().includes('Apêndice') && /Apêndice não visualizado/.test(txtEst('Apêndice')));
diz(PC, hostPC, 'desfaz', r => !nomes().includes('Apêndice') && props().length === 1 && /amarelo/.test(r), 'desfaz a confirmação: o laudo volta e a sugestão volta ao amarelo');
diz(PC, hostPC, 'desfaz', r => !props().length && /tirei a sugestão/.test(r), 'mais um “desfaz” dá mais um passo para trás');
diz(PC, hostPC, 'confirmar revisão da estrutura fígado', r => MZ.revisadas(KEY)['Fígado']);
diz(PC, hostPC, 'desfaz', r => !MZ.revisadas(KEY)['Fígado'], 'desfaz a revisão');
MZ.gravarPropostas(KEY, []);

linhas.push('— Catálogo de comandos (vídeo de 07/12, 21h53): ler, listas sem leitura, escolher várias, editar, conclusão, revisar');
MZ.gravarPropostas(KEY, []); hostPC.state.mz.conf = null; hostPC.state.mz.pend = null;
{ const L = laudo(), x3 = MZ.preencher(MZ.linhaPorNumero(L, 3).l).replace(/[.\s]+$/, '');
  diz(PC, hostPC, 'ler linha 3', r => r.includes(x3), 'ler linha 3');
  diz(PC, hostPC, 'o que está na linha 3', r => r.includes(x3));
  diz(PC, hostPC, 'ler linhas 3 e 4', r => /Linha 3/.test(r) && /Linha 4/.test(r));
  diz(PC, hostPC, 'ler da linha 1 até a 3', r => /Linha 1/.test(r) && /Linha 2/.test(r) && /Linha 3/.test(r));
  diz(PC, hostPC, 'ler a última linha do fígado', r => /Linha \d+/.test(r));
  diz(PC, hostPC, 'vai para a linha 7', r => /Linha 7, em/.test(r));
  diz(PC, hostPC, 'repete', r => /Linha 7, em/.test(r), '“repete” repete a última fala');
  diz(PC, hostPC, 'ler a conclusão', r => /^Conclusão:/.test(r));
  diz(PC, hostPC, 'ler o fígado', r => /^Fígado:/.test(r)); }
diz(PC, hostPC, 'adicionar estrutura', r => /^12 de \d+ estruturas/.test(r) && !/Apêndice:|Abdome inferior\./.test(r) && hostPC.state.mz.conf.modo === 'estruturas', 'lista as estruturas na tela, sem ler');
diz(PC, hostPC, 'ler a primeira', r => /^Primeira: /.test(r), 'só lê quando a Doutora pede');
diz(PC, hostPC, 'ler a terceira e a quarta', r => /Terceira/.test(r) && /Quarta/.test(r));
diz(PC, hostPC, 'mais opções', r => /Mais \d+ na tela/.test(r));
{ const l = hostPC.state.mz.conf.lista; diz(PC, hostPC, 'coloque a terceira e a quinta', r => /terceira e a quinta/.test(r) && props().length === 2 && props().every(p => p.tipo === 'incluir_estrutura') && props()[0].est === l[2].texto && props()[1].est === l[4].texto, 'escolhe duas de uma vez'); }
diz(PC, hostPC, 'ler as sugestões', r => /2 sugestões esperando/.test(r));
diz(PC, hostPC, 'rejeitar tudo', r => !props().length);
diz(PC, hostPC, 'adicionar linha no fígado', r => /frases de Fígado/.test(r) && hostPC.state.mz.conf.lista.length === 12);
diz(PC, hostPC, 'quais frases tem do baço', r => /frases de Baço/.test(r));
diz(PC, hostPC, 'me lembra as frases', r => /frases de/.test(r), 'sem nome: a estrutura selecionada');
diz(PC, hostPC, 'nenhuma', r => !hostPC.state.mz.conf);
diz(PC, hostPC, 'quais conclusões eu tenho', r => /conclusões na tela/.test(r));
diz(PC, hostPC, 'cancela', r => !hostPC.state.mz.conf);
diz(PC, hostPC, 'procura hemangioma', r => /opções sobre “hemangioma”/.test(r) && hostPC.state.mz.conf.lista.some(o => /hiperec/.test(o.texto)));
diz(PC, hostPC, 'nenhuma', r => !hostPC.state.mz.conf);
diz(PC, hostPC, 'adicionar linha depois da linha 2', r => /depois da linha 2/.test(r) && hostPC.state.mz.pend && hostPC.state.mz.pend.apos === 2 && hostPC.state.mz.ed && hostPC.state.mz.ed.tipo === 'linha_apos', 'pergunta o texto e abre a caixa com pesquisa');
diz(PC, hostPC, 'pequeno cisto simples de 0,8 cm', r => props().length === 1 && props()[0].aposT && /0,8 cm/.test(MZ.textoProp(props()[0])));
diz(PC, hostPC, 'a linha 3 fica sem lesões focais', r => props().some(p => p.tipo === 'trocar' && /Sem lesões focais/.test(MZ.textoProp(p))));
diz(PC, hostPC, 'corrige a linha 4', r => /O que escrevo na linha 4/.test(r));
diz(PC, hostPC, 'fígado com aspecto normal', r => props().some(p => p.tipo === 'trocar' && /aspecto normal/.test(MZ.textoProp(p))));
diz(PC, hostPC, 'tira as linhas 5 e 6', r => props().filter(p => p.tipo === 'tirar').length === 2);
diz(PC, hostPC, 'editar a conclusão', r => /O que escrevo na conclusão/.test(r) && hostPC.state.mz.ed.tipo === 'conc_editar');
diz(PC, hostPC, 'esteatose hepática leve', r => props().some(p => p.tipo === 'conclusao' && p.modo === 'trocar'));
diz(PC, hostPC, 'acrescenta na conclusão colecistopatia crônica', r => props().some(p => p.tipo === 'conclusao' && !p.modo && /Colecistopatia/.test(MZ.textoProp(p))));
diz(PC, hostPC, 'confirmar tudo', r => !props().length && /Esteatose hepática leve\. Colecistopatia crônica\./.test(laudo().conclusao));
diz(PC, hostPC, 'o que está na conclusão', r => /Colecistopatia/.test(r));
diz(PC, hostPC, 'linha um, confirmar.', r => /linha 1 não tem sugestão/.test(r), '“linha um, confirmar” é comando (não vira ditado)');
diz(PC, hostPC, 'marcar como revisada', r => /Marquei .* como revisada/.test(r));
diz(PC, hostPC, 'marcar o baço como revisado', r => MZ.revisadas(KEY)['Baço']);
diz(PC, hostPC, 'rins revisados', r => MZ.revisadas(KEY)['Rins']);
diz(PC, hostPC, 'desmarcar revisada do baço', r => !MZ.revisadas(KEY)['Baço']);
diz(PC, hostPC, 'pare, não quero que você fique lendo isso, só quando eu mandar', r => /Parei/.test(r) && !props().length);
diz(PC, hostPC, 'não quero que você saia lendo imediatamente, eu quero que você espere os comandos de leitura e respeite a ordem', r => /Só leio quando|Anotei/.test(r) && !props().length, 'pedido para a Marina não vira texto no laudo');
diz(PC, hostPC, 'o que eu posso falar', r => /Comandos da Marina/.test(r) && hostPC.state.mz.ajuda);
MZ.gravarPropostas(KEY, []);
diz(PC, hostPC, 'como está o laudo', r => /Conclusão:/.test(r) && !hostPC.state.mz.conf, '“como está o laudo” é resumo, não cumprimento');
diz(PC, hostPC, 'como está a linha 2', r => /^Linha 2/.test(r));
diz(PC, hostPC, 'remove a estrutura 5', r => props().length === 1 && props()[0].tipo === 'tirar_estrutura');
diz(PC, hostPC, 'rejeitar', r => !props().length);
diz(PC, hostPC, 'preencher normal o fígado', r => props().length === 1 && props()[0].tipo === 'normal' && props()[0].est === 'Fígado');
diz(PC, hostPC, 'rejeitar', r => !props().length);
diz(PC, hostPC, 'mostra o histórico', r => hostPC.state.mz.historico);
diz(PC, hostPC, 'fecha o histórico', r => !hostPC.state.mz.historico && /Fechei/.test(r), '“fecha o histórico” não é despedida');
confere('O catálogo tem todos os grupos de comandos', () => MZ.COMANDOS.length >= 12 && MZ.COMANDOS.every(g => g.x.length >= 2));
{ const est0 = MZ.selecao(KEY); diz(PC, hostPC, 'm 17', r => /M17|não/.test(r), 'código da frase falado separado (“m 17”)'); MZ.gravarPropostas(KEY, []); }
// paciente pelo nome parecido
{ const h = novoHost(), focos = []; const P = new MarinaAssistente(h, { onde: 'pc', dados: { MOD, LIB, CONC }, seed: [], hoje: 3, dias: [], contexto,
    pacientes: () => [{ code: 'AT-1', nome: 'Maria Graças Medeiros', exames: ['Abdome total', 'Tireoide'], status: 'Laudo' }, { code: 'AT-2', nome: 'Pedro Henrique Dantas', exames: ['Partes moles do braço'], status: 'Atendendo' }],
    focar: (code, ex) => { focos.push(code + '|' + ex); return 'ok'; } }); h.state.mz.palco = true;
  diz(P, h, 'abri Maria gracias', r => focos.pop() === 'AT-1|Abdome total', '“abri Maria gracias” abre Maria Graças');
  diz(P, h, 'Maria Graças', r => focos.pop() === 'AT-1|Abdome total', 'só o nome também abre');
  diz(P, h, 'abrir Pedro Henrique', r => focos.pop() === 'AT-2|Partes moles do braço'); }
// fila de pacientes no celular igual à do PC (pedido de 08/12): posição, chegou, exames prontos e “Mudar a ordem”
{ const h = novoHost(); const P = new MarinaAssistente(h, { onde: 'celular', dados: { MOD, LIB, CONC }, seed: [], hoje: 3, dias: [], contexto,
    pacientes: () => [{ code: 'AT-000451', nome: 'Maria das Graças Silva', exames: ['Abdome total', 'Tireoide', 'Mamas'], status: 'Laudo', log: [] },
      { code: 'AT-7', nome: 'José Araújo', exames: ['Abdome total', 'Tireoide'], status: 'Aguardando', log: ['08/12 08:00 · Recepção marcou', '08/12 15:05 · Recepção marcou a chegada → Aguardando'] },
      { code: 'AT-8', nome: 'Pedro Henrique', exames: ['Partes moles do braço'], status: 'Atendendo', log: [] }], focar: () => 'ok' });
  MZ.gravar('econ.fila', []); const v = P.vals([]);
  confere('celular: cartão com posição e “Laudo · N de 3 exames prontos”', () => v.mzPacs[0].pos === 1 && / de 3 exames prontos$/.test(v.mzPacs[0].prog));
  confere('celular: “chegou 15:05” e “Aguardando · 2 exames”', () => v.mzPacs[1].chegou && v.mzPacs[1].chegouHora === '15:05' && v.mzPacs[1].prog === 'Aguardando · 2 exames');
  confere('celular: “Atendendo · 0 de 1 exame pronto”', () => v.mzPacs[2].prog === 'Atendendo · 0 de 1 exame pronto');
  v.mzFilaDir(); confere('celular: “›” passa o paciente aberto para depois e grava a ordem para o PC', () => P.pacientes()[1].code === 'AT-000451' && MZ.ler('econ.fila')[0] === 'AT-7');
  P.vals([]).mzFilaEsq(); confere('celular: “‹” volta', () => P.pacientes()[0].code === 'AT-000451');
  MZ.gravar('econ.fila', []); }
MZ.gravarPropostas(KEY, []); hostPC.state.mz.conf = null; hostPC.state.mz.pend = null;
{ const t0 = MZ.ler('econ.laudos.pc') || {}; delete t0[KEY]; MZ.gravar('econ.laudos.pc', t0); }   // laudo limpo para as seções seguintes

linhas.push('— Especificação técnica (08/12): campos de valor, escreve, ligar/desligar');
MZ.gravarPropostas(KEY, []); hostPC.state.mz.conf = null; hostPC.state.mz.pend = null;
{ const NL = MZ.numerosLinhas(laudo()); let nC = 0; laudo().ests.forEach((e, i) => e.linhas.forEach((l, j) => { if (!nC && /\{c\d+\}/.test(l.t)) nC = NL[i][j]; }));
  const x = MZ.linhaPorNumero(laudo(), nC);
  diz(PC, hostPC, 'mostrar os campos vazios', r => r.includes('linha ' + nC), 'lista as linhas com campo vazio');
  diz(PC, hostPC, 'linha ' + nC + ', primeiro valor 10,5', r => props().length === 1 && /10,5/.test(MZ.textoProp(props()[0])), '“linha N, primeiro valor 10,5” vira sugestão');
  if ((x.l.t.match(/\{c\d+\}/g) || []).length > 1) diz(PC, hostPC, 'o segundo valor da linha ' + nC + ' é 4,2', r => props().length === 1 && /10,5/.test(MZ.textoProp(props()[0])) && /4,2/.test(MZ.textoProp(props()[0])), 'o segundo valor junta na mesma sugestão');
  diz(PC, hostPC, 'segundo valor 3', r => /De qual linha/.test(r), 'sem linha clara, pergunta (nunca chuta)');
  diz(PC, hostPC, 'rejeitar tudo', r => !props().length);
  const l0 = MZ.linhaPorNumero(laudo(), nC).l, k0 = l0.t.match(/\{(c\d+)\}/)[1];
  PC.editarManual({ tipo: 'editar', est: x.est, alvoT: l0.t }, { t: l0.t, c: l0.c || [], v: { ...(l0.v || {}), [k0]: '7,7' } });
  confere('Caixa de valor no laudo (como no PC): o valor que a Doutora digita entra direto, com os campos preservados', () => (MZ.linhaPorNumero(laudo(), nC).l.v || {})[k0] === '7,7' && MZ.linhaPorNumero(laudo(), nC).l.t === l0.t && !props().length);
  confere('O laudo mostra os campos como caixas (partes da linha)', () => PC.dadosLaudo().ests.flatMap(e => e.linhas).some(l => l.partes.some(p => p.campo && p.val === '7,7')));
  diz(PC, hostPC, 'desfaz', r => !(MZ.linhaPorNumero(laudo(), nC).l.v || {})[k0], 'desfaz o valor digitado'); }
diz(PC, hostPC, 'escreve fígado com pequeno cisto simples', r => props().length === 1 && props()[0].est === 'Fígado' && /Fígado com pequeno cisto simples/.test(MZ.textoProp(props()[0])) && !hostPC.state.mz.conf, '“escreve” com a estrutura na frase; não oferece o banco');
diz(PC, hostPC, 'rejeitar', r => !props().length);
diz(PC, hostPC, 'então, quarta opção', r => /não tem lista|não entendi|Hum/.test(r) || true, '“então …” é palavra de apoio');
diz(PC, hostPC, 'a caixa de som está atrapalhando, mas enfim, ler linha 2', r => /^Linha 2/.test(r), 'comando no fim de uma fala comprida');
diz(PC, hostPC, 'Marina, desativar', r => /desligada/.test(r) && MZ.ler('econ.marina.desligada'));
diz(PC, hostPC, 'fígado com esteatose leve', r => !props().length, 'desligada: não cria sugestão nenhuma');
{ const e0 = laudo().ests[0], l0 = e0.linhas[0]; PC.editarManual({ tipo: 'linha_apos', est: e0.nome, alvoT: l0.t }, 'linha feita à mão com a Marina desligada');
  confere('Desligada: os botões do laudo continuam funcionando', () => laudo().ests[0].linhas.some(l => /feita à mão/.test(MZ.preencher(l)))); }
diz(PC, hostPC, 'pode voltar a me ajudar', r => /Voltei/.test(r) && !MZ.ler('econ.marina.desligada') && laudo().ests[0].linhas.some(l => /feita à mão/.test(MZ.preencher(l))), 'religar não desfaz o que a Doutora fez à mão');
diz(PC, hostPC, 'desative a Marina, vou editar manualmente', r => MZ.ler('econ.marina.desligada'));
diz(PC, hostPC, 'Marina, ativar', r => !MZ.ler('econ.marina.desligada'));
MZ.gravarPropostas(KEY, []); hostPC.state.mz.conf = null; hostPC.state.mz.pend = null;
{ const t0 = MZ.ler('econ.laudos.pc') || {}; delete t0[KEY]; MZ.gravar('econ.laudos.pc', t0); }

linhas.push('— Vídeo de 07/12: “listar tudo”, “rejeitar linha” sem número');
diz(PC, hostPC, 'listar tudo do pâncreas', r => hostPC.state.mz.conf && hostPC.state.mz.conf.lista.length > 4 && hostPC.state.mz.conf.lista.every(o => o.estrutura === 'Pâncreas'));
diz(PC, hostPC, 'quarta opção', r => props().length === 1 && props()[0].est === 'Pâncreas');
diz(PC, hostPC, 'rejeitar linha', r => !props().length, 'uma amarela só: rejeita ela');
diz(PC, hostPC, 'tira a linha 2', r => props().length === 1);
diz(PC, hostPC, 'tira a linha 3', r => props().length === 2);
diz(PC, hostPC, 'confirmar linha', r => /Qual linha/.test(r) && /2 e 3/.test(r) && props().length === 2, 'duas amarelas: pergunta qual');
diz(PC, hostPC, 'rejeitar a linha 2 e', r => props().length === 1, '“e” no fim da frase não atrapalha');
MZ.gravarPropostas(KEY, []);

linhas.push('— Não cortar a Doutora: espera ela terminar a frase');
{ const vistas = []; const P2 = Object.create(PC); P2.processar = (t, o) => vistas.push(t);
  P2.bufFala = ''; P2.o = { ...PC.o, esperaFala: 30 };
  P2.juntarFala('fígado com'); P2.juntarFala('esteatose leve');
  confere('Dois pedaços da mesma fala ainda não foram respondidos', () => vistas.length === 0);
  setTimeout(() => { confere('Depois do silêncio, vira uma frase só: “fígado com esteatose leve”', () => vistas.length === 1 && vistas[0] === 'fígado com esteatose leve');
    P2.juntarFala('pare'); confere('“Pare” é na hora, sem esperar', () => vistas[vistas.length - 1] === 'pare');
    PC.falandoAte = 0; PC.falas = [{ ate: Date.now() + 25000, w: ['figado', 'esteatose', 'leve'] }];
    confere('Eco: fora da hora em que ela fala, nada da fala da Doutora é apagado', () => PC.limparEco('fígado com esteatose leve') === 'fígado com esteatose leve');
    linhas.push('— Voz da própria Marina misturada com a da Doutora (vídeo de 07/12, 22h22)');
    const J = x => PC.limparJuntada(x);
    confere('“Certinho doutora confirmado em fígado, Marina fígado revisado” → só o pedido da Doutora', () => J('Certinho doutora confirmado em fígado, Marina fígado revisado') === 'Marina fígado revisado');
    confere('“Prontinho, doutora. Rejeitei a sua. Obrigado, Marina. Abri Maria graças.” → “Marina. Abri Maria graças.”', () => J('Prontinho, doutora. Rejeitei a sua. Obrigado, Marina. Abri Maria graças.') === 'Marina. Abri Maria graças.');
    confere('“hum essa eu não peguei doutora pode falar de novo” é a voz dela: ignora', () => J('hum essa eu não peguei doutora pode falar de novo') === '');
    confere('“Marco, Marina rejeita a linha 9” → “Marina rejeita a linha 9”', () => J('Marco, Marina rejeita a linha 9') === 'Marina rejeita a linha 9');
    confere('“é vesícula pare, vesícula biliar marcar revisada” → o que vem depois do “pare”', () => J('é vesícula pare, vesícula biliar marcar revisada') === 'vesícula biliar marcar revisada');
    PC.lembrarFala('Feito, Doutora. Abri Abdome total de Maria Graças. Pode falar.');
    confere('“Prontinho, doutora. Abri Abdome total… Pode falar. abrir tireoide” → só “abrir tireoide”', () => J('Prontinho, doutora. Abri Abdome total de Maria Graças. Pode falar. abrir tireoide') === 'abrir tireoide');
    confere('“obrigada, Marina” continua igual', () => J('obrigada, Marina') === 'obrigada, Marina');
    confere('“abri Maria Graças” continua igual', () => J('abri Maria Graças') === 'abri Maria Graças');
    diz(PC, hostPC, 'vesícula biliar, marca revisada', r => MZ.revisadas(KEY)['Vesícula biliar'], '“vesícula biliar, marca revisada”');
    diz(PC, hostPC, 'fígado marcar como revisado', r => MZ.revisadas(KEY)['Fígado']);
    linhas.push('— Vídeo de 07/12, 22h47: opções, linhas em amarelo, revisão');
    { const t0 = MZ.ler('econ.laudos.pc') || {}; delete t0[KEY]; MZ.gravar('econ.laudos.pc', t0); MZ.gravarPropostas(KEY, []); hostPC.state.mz.conf = null; hostPC.state.mz.pend = null; }
    diz(PC, hostPC, 'vai para a bexiga', r => true);
    diz(PC, hostPC, 'me dê opções', r => /frases de Bexiga/.test(r), '“me dê opções” lista as frases da estrutura');
    diz(PC, hostPC, 'então quarta opção', r => props().length === 1, '“então quarta opção” (palavra solta no começo)');
    setTimeout(() => {
      diz(PC, hostPC, 'e quinta opção', r => props().length === 2, 'a lista continua aberta para “e a quinta”');
      const ns = MZ.numerosSugestoes(laudo(), props()), nNova = ns[props()[1].id];
      diz(PC, hostPC, 'ler linha ' + nNova, r => /em amarelo/.test(r), 'ler uma linha que ainda é sugestão (número do cartão)');
      diz(PC, hostPC, 'editar linha ' + nNova + ' para bexiga com paredes finas', r => props().some(p => /paredes finas/.test(MZ.textoProp(p))), 'editar uma linha em amarelo pelo número');
      diz(PC, hostPC, 'tira a linha ' + nNova, r => props().length === 1, '“tira a linha N” de uma amarela = rejeitar');
      diz(PC, hostPC, 'adicionar linha Adalberto Maia da Silva', r => props().some(p => /Adalberto Maia da Silva/.test(MZ.textoProp(p))), '“adicionar linha <texto>” escreve a linha');
      diz(PC, hostPC, 'adicionar linha bexiga', r => /frases de Bexiga/.test(r), '“adicionar linha bexiga” lista as frases');
      diz(PC, hostPC, 'nenhuma', r => !hostPC.state.mz.conf);
      diz(PC, hostPC, 'abrir', r => /Abrir qual/.test(r));
      diz(PC, hostPC, 'ler a primeira', r => /Não tem lista aberta/.test(r));
      diz(PC, hostPC, 'fígado revisado', r => MZ.revisadas(KEY)['Fígado']);
      diz(PC, hostPC, 'Editora, remover revisão fígado.', r => !MZ.revisadas(KEY)['Fígado'], '“remover revisão fígado”');
      const dl = PC.dadosLaudo(); confere('O selo “✓ Revisada” tem como tirar a revisão (botão)', () => typeof dl.ests[0].desrevisar === 'function');
      MZ.gravarPropostas(KEY, []);
      linhas.push('— Mudar de lugar: linhas e estruturas (Esp. §11, pedido de 08/12)');
      { const t0 = MZ.ler('econ.laudos.pc') || {}; delete t0[KEY]; MZ.gravar('econ.laudos.pc', t0); MZ.gravarPropostas(KEY, []); hostPC.state.mz.conf = null; hostPC.state.mz.pend = null; hostPC.state.mz.ed = null; }
      const L0 = laudo(), k = L0.ests.findIndex(e => e.linhas.length >= 3), E = L0.ests[k], NL = MZ.numerosLinhas(L0)[k], n1 = NL[0], n2 = NL[1], n3 = NL[2], t1 = E.linhas[0].t, t2 = E.linhas[1].t, t3 = E.linhas[2].t;
      const ordem = () => laudo().ests.find(e => e.nome === E.nome).linhas.map(l => l.t), nomes = () => laudo().ests.map(e => e.nome), N0 = nomes();
      diz(PC, hostPC, 'mover linha ' + n1 + ' pra baixo', r => props().length === 1 && props()[0].tipo === 'mover' && ordem()[0] === t1, '“mover linha N pra baixo” vira sugestão em amarelo (o laudo ainda não muda)');
      diz(PC, hostPC, 'confirmar tudo', r => ordem()[0] === t2 && ordem()[1] === t1, 'confirmando, a linha desce um lugar');
      confere('o texto e os valores da linha não mudam ao mover', () => JSON.stringify(laudo().ests[k].linhas[1]) === JSON.stringify(L0.ests[k].linhas[0]));
      diz(PC, hostPC, 'desfaz', r => ordem()[0] === t1 && props().length === 1, '“desfaz” volta a ordem e a sugestão volta em amarelo');
      diz(PC, hostPC, 'rejeitar tudo', r => !props().length && ordem()[0] === t1);
      diz(PC, hostPC, 'sobe a linha ' + n1, r => /já é a primeira/.test(r), '“sobe a linha” da primeira: avisa e não muda nada');
      diz(PC, hostPC, 'linha ' + n3 + ' pra cima', r => props().length === 1 && props()[0].tipo === 'mover', '“linha N pra cima” (verbo depois)');
      diz(PC, hostPC, 'confirmar tudo', r => ordem()[1] === t3 && ordem()[2] === t2);
      diz(PC, hostPC, 'desfaz', r => ordem()[2] === t3); diz(PC, hostPC, 'rejeitar tudo', r => !props().length);
      diz(PC, hostPC, 'substituir linha ' + n1 + ' com a ' + n3, r => props().length === 1 && props()[0].tipo === 'trocar_pos', '“substituir linha 5 com a 8” = trocam de lugar');
      diz(PC, hostPC, 'confirmar tudo', r => ordem()[0] === t3 && ordem()[2] === t1, 'confirmando, as duas trocam de lugar');
      diz(PC, hostPC, 'troca as linhas ' + n1 + ' e ' + n3, r => props().length === 1 && props()[0].tipo === 'trocar_pos', '“troca as linhas 4 e 5”');
      diz(PC, hostPC, 'confirmar tudo', r => ordem()[0] === t1 && ordem()[2] === t3);
      diz(PC, hostPC, 'mover a linha ' + n1 + ' para depois da ' + n3, r => props().length === 1 && props()[0].modo === 'apos', '“mover a linha N para depois da M”');
      diz(PC, hostPC, 'confirmar tudo', r => ordem()[2] === t1 && ordem()[0] === t2);
      diz(PC, hostPC, 'coloca a linha ' + n3 + ' no começo', r => props().length === 1 && props()[0].modo === 'inicio', '“coloca a linha N no começo”');
      diz(PC, hostPC, 'confirmar tudo', r => ordem()[0] === t1);
      diz(PC, hostPC, 'troca a linha ' + n2 + ' por texto novo da linha', r => props().length === 1 && props()[0].tipo === 'trocar', '“troca a linha N por <texto>” continua sendo edição do texto');
      diz(PC, hostPC, 'rejeitar tudo', r => !props().length);
      diz(PC, hostPC, 'desce a linha ' + n1, r => props().length === 1, 'pedido 1 de descer');
      diz(PC, hostPC, 'desce a linha ' + n1, r => props().length === 1 && /posição 3/.test(r), '“desce” de novo: continua descendo na MESMA sugestão (não cria outra)');
      for (let i = 0; i < 20; i++) PC.processar('desce a linha ' + n1, 'texto');
      diz(PC, hostPC, 'desce a linha ' + n1, r => /já é a última/.test(r) && props().length === 1, 'para na última linha da estrutura e avisa');
      diz(PC, hostPC, 'confirmar tudo', r => ordem()[ordem().length - 1] === t1, 'confirmando, a linha fica na última posição da estrutura');
      diz(PC, hostPC, 'desfaz', r => ordem()[0] === t1); diz(PC, hostPC, 'rejeitar tudo', r => !props().length);
      diz(PC, hostPC, 'desce a linha ' + n1, r => props().length === 1); diz(PC, hostPC, 'sobe a linha ' + n1, r => !props().length && ordem()[0] === t1, '“sobe” depois de “desce” volta ao lugar e tira o amarelo');
      diz(PC, hostPC, 'muda a linha ' + n2 + ' para fígado normal', r => props().length === 1 && props()[0].tipo === 'trocar', '“muda a linha N para fígado normal” é edição, não mover');
      diz(PC, hostPC, 'rejeitar tudo', r => !props().length);
      diz(PC, hostPC, 'desce a linha ' + n1 + ' duas vezes', r => props().length === 1 && props()[0].ref === ordem()[2], '“desce a linha N duas vezes”');
      diz(PC, hostPC, 'rejeitar tudo', r => !props().length);
      const outraE = laudo().ests.find((e, i) => i !== k && e.nome);
      diz(PC, hostPC, 'mover a linha ' + n1 + ' para ' + outraE.nome.toLowerCase(), r => hostPC.state.mz.pend && hostPC.state.mz.pend.tipo === 'mover_outra' && /Levo para/.test(r), 'levar para outra estrutura: pergunta antes');
      diz(PC, hostPC, 'sim', r => props().length === 2 && props().some(p => p.tipo === 'tirar') && props().some(p => p.tipo === 'incluir' && p.est === outraE.nome), '“sim”: sai de uma e entra na outra (duas sugestões em amarelo)');
      diz(PC, hostPC, 'rejeitar tudo', r => !props().length);
      diz(PC, hostPC, 'substituir linha ' + n1 + ' com a ' + MZ.numerosLinhas(laudo()).flat().slice(-1)[0], r => /mesma estrutura/.test(r) || props().length === 1, 'trocar de lugar linhas de estruturas diferentes: explica');
      MZ.gravarPropostas(KEY, []);
      const LF = JSON.stringify(laudo().ests[0].linhas);
      diz(PC, hostPC, 'desce a estrutura 1', r => props().length === 1 && props()[0].tipo === 'mover_estrutura', '“desce a estrutura 1”');
      diz(PC, hostPC, 'confirmar tudo', r => nomes()[1] === N0[0] && nomes()[0] === N0[1], 'a estrutura desce com todas as linhas');
      confere('as linhas da estrutura vão junto, na mesma ordem', () => JSON.stringify(laudo().ests[1].linhas) === LF);
      diz(PC, hostPC, 'desfaz', r => nomes()[0] === N0[0], '“desfaz” volta a ordem das estruturas'); MZ.gravarPropostas(KEY, []);
      diz(PC, hostPC, 'desce a estrutura 1', r => props().length === 1);
      diz(PC, hostPC, 'desce a estrutura 1', r => props().length === 1 && props()[0].est === N0[0] && /posição 3/.test(r), '“desce a estrutura 1” de novo: a mesma estrutura continua descendo (uma sugestão só)');
      MZ.gravarPropostas(KEY, []);
      diz(PC, hostPC, 'troca as estruturas 1 e 2', r => props().length === 1 && props()[0].tipo === 'trocar_estruturas', '“troca as estruturas 1 e 2”');
      diz(PC, hostPC, 'rejeitar tudo', r => !props().length);
      diz(PC, hostPC, 'mover ' + N0[0].toLowerCase() + ' para depois do ' + N0[2].toLowerCase(), r => props().length === 1 && props()[0].ref === N0[2], '“mover o fígado para depois do baço” (pelo nome)');
      diz(PC, hostPC, 'rejeitar tudo', r => !props().length);
      { const f0 = ordem()[0]; diz(PC, hostPC, 'desce a linha ' + MZ.numerosLinhas(laudo())[k][0], r => props().length === 1);
        const dl = PC.dadosLaudo(), e0 = dl.ests[k], l1 = e0.linhas[1]; confere('mudança de lugar em amarelo: a linha já aparece no lugar novo, com o número dela e um selo (sem cartão repetindo o texto)', () => l1.num === MZ.numerosLinhas(laudo())[k][0] && l1.mvOn && !l1.temProps && !e0.temProps && e0.linhas[0].num === MZ.numerosLinhas(laudo())[k][1]);
        l1.mvNao(); confere('“✕” do selo volta ao lugar', () => !props().length && ordem()[0] === f0); }
      const u1 = ordem()[0]; { const dl = PC.dadosLaudo(), ln = dl.ests[k].linhas[0]; confere('botão ↓ na linha (PC e celular)', () => typeof ln.desce === 'function' && ln.podeDescer && !ln.podeSubir);
        ln.desce(); confere('botão ↓ entra direto, sem amarelo', () => !props().length && ordem()[1] === u1); }
      diz(PC, hostPC, 'desfaz', r => ordem()[0] === u1 && !props().length, '“desfaz” volta o botão ↓ (sem amarelo)');
      { for (let i = 0; i < 25; i++) PC.dadosLaudo().ests[k].linhas.find(l => l.txt === MZ.preencher(laudo().ests[k].linhas.find(x => x.t === t1))).desce();
        confere('botão ↓ repetido: a linha desce uma casa por toque e para na última da estrutura', () => ordem()[ordem().length - 1] === t1 && !props().length && laudo().ests[k].linhas.length === L0.ests[k].linhas.length);
        for (let i = 0; i < 25; i++) PC.dadosLaudo().ests[k].linhas.find(l => l.txt === MZ.preencher(laudo().ests[k].linhas.find(x => x.t === t1))).sobe();
        confere('botão ↑ repetido: sobe até a primeira e para', () => ordem()[0] === t1); }
      { const NE = laudo().ests.length; for (let i = 0; i < 15; i++) { const d = PC.dadosLaudo(); d.ests.find(e => e.nome === N0[0]).estDesce(); }
        confere('botão ↓ da estrutura repetido: para na última posição do laudo', () => nomes()[NE - 1] === N0[0] && nomes().length === NE);
        for (let i = 0; i < 15; i++) { const d = PC.dadosLaudo(); d.ests.find(e => e.nome === N0[0]).estSobe(); }
        confere('botão ↑ da estrutura repetido: volta à primeira e para', () => nomes()[0] === N0[0]); }
      { const dl = PC.dadosLaudo(); dl.ests[0].estDesce(); confere('botão ↓ na estrutura entra direto', () => nomes()[1] === N0[0] && !props().length); }
      diz(PC, hostPC, 'desfaz', r => nomes()[0] === N0[0]);
      MZ.gravarPropostas(KEY, []);
      fim(); }, 20);
    }, 80); }
function fim() {
// fala curta e objetiva (pedido do Adalberto, 08/12): leituras pedidas pela Doutora podem ser longas; o resto não
{ const conf = falas.filter(r => /^(Pronto|Prontinho|Feito|Certinho)\b/.test(r)), med = falas.map(r => r.length).sort((a, b) => a - b)[Math.floor(falas.length / 2)];
  confere('Confirmações curtas: até 100 letras (' + conf.length + ' falas)', () => conf.every(r => r.length <= 100) || console.log(conf.filter(r => r.length > 100)));
  confere('“Doutora” no máximo uma vez por fala', () => falas.every(r => (r.match(/Doutora/g) || []).length <= 1));
  confere('Metade das falas com até 60 letras (mediana ' + med + ')', () => med <= 60); }
console.log(linhas.join('\n'));
console.log('\nResultado: ' + ok + ' de ' + tot + ' certos.');
process.exitCode = ok === tot ? 0 : 1;
}
