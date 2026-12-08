// Teste da ponte da Marina com o C# (Parte 03): a Doutora fala com a Marina de verdade (kit + motor), e confere-se o que a
// ponte (src/Econcenter.Desktop/wwwroot/js/marina/ponte.js) pede ao C#. O C# aqui é de mentira: anota os pedidos e devolve ids.
// Rodar: node testes/ponte.js
const fs = require('fs'), path = require('path');
const D = path.join(__dirname, '..');
const PONTE = process.env.PONTE_JS || path.join(D, '..', '..', 'src', 'Econcenter.Desktop', 'wwwroot', 'js', 'marina', 'ponte.js');
const pasta = ['prototipo', 'project'].map(d => path.join(D, '..', d)).find(d => fs.existsSync(path.join(d, 'Marina.dc.html')));
const pagina = fs.readFileSync(path.join(pasta, 'Marina.dc.html'), 'utf8').replace(/\r\n/g, '\n');
const local = {}, falado = [];
global.window = { localStorage: { getItem: k => local[k] ?? null, setItem: (k, v) => { local[k] = v; } }, addEventListener() {},
  speechSynthesis: { cancel() {}, speak(u) { falado.push(u.text); }, getVoices: () => [] } };
global.SpeechSynthesisUtterance = function (t) { this.text = t; };
const codigo = fs.readFileSync(path.join(D, 'motor.js'), 'utf8').replace(/\r\n/g, '\n').replace(/if \(typeof module[^\n]*/, '') + '\n' + fs.readFileSync(path.join(D, 'kit.js'), 'utf8').replace(/\r\n/g, '\n');
const { MZ, MarinaAssistente } = eval(codigo + '; ({ MZ, MarinaAssistente })');
const js = pagina.split('data-dc-script')[1];
const MOD = eval('(' + js.slice(js.indexOf('this.MOD = ') + 11, js.indexOf(';\n', js.indexOf('this.MOD = '))) + ')');
const LIB = eval('(' + js.match(/LIB: (\{"[\s\S]*?\}), CONC:/)[1] + ')'), CONC = eval('(' + js.match(/CONC: (\[\[[\s\S]*?\]\]) \}/)[1] + ')');

// ---- C# de mentira: anota cada lote e responde como o PonteMarina
const lotes = []; let proximo = 100, resposta = null;
const dotnet = {
  async invokeMethodAsync(metodo, laudo, txt) {
    if (metodo === 'Carregar') return JSON.stringify({ laudo, propostas: [], historico: [{ acao: 'propor', _bd: 5, est: 'Fígado', txt: 'antiga', em: '08:00', ts: 1, onde: 'pc', origem: 'voz' }], revisadas: {} });
    const lote = JSON.parse(txt); lotes.push(lote);
    if (resposta) { const r = resposta(lote); resposta = null; return JSON.stringify(r); }
    const ids = {}; for (const o of lote.ops) if (o.op === 'propor' || o.op === 'aplicar') ids[o.js] = [proximo++, 1];
    return JSON.stringify({ ids, erro: null, disse: [] });
  },
};
const { criar } = require(PONTE);
const ponte = criar(MZ, dotnet, window.localStorage);
MZ.usarArmazem(ponte.armazem);
const avisos = []; ponte.aoMudar(a => avisos.push(a));

const KEY = 'AT-000451|Abdome total', EX = 'Abdome total', LAUDO = 77;
let L = MZ.novoLaudoL(MOD, EX);
const contexto = () => ({ key: KEY, L, exame: EX, rotulo: 'Maria · ' + EX, exames: [EX] });
const host = { state: {}, setState(o) { Object.assign(this.state, o); } };
const g = ponte.ganchos(contexto);
const PC = new MarinaAssistente(host, { onde: 'pc', dados: { MOD, LIB, CONC }, seed: [], hoje: 3, dias: [], contexto, decidir: g.decidir, desfazer: g.desfazer });
host.state.mz.palco = true;

let ok = 0, tot = 0; const linhas = [];
const confere = (titulo, cond) => { let c = false, erro = ''; try { c = !!cond(); } catch (e) { erro = ' [' + e.message + ']'; } tot++; if (c) ok++; linhas.push((c ? '✓ ' : '✗ ') + titulo + erro); };
const fala = () => { const c = host.state.mz.conversa.filter(x => x.quem === 'marina'); return c.length ? c[c.length - 1].texto : ''; };
const diz = txt => PC.processar('Marina, ' + txt, 'voz');
const espera = () => ponte.pronto();
const ult = () => lotes[lotes.length - 1];
const ops = () => (ult() ? ult().ops : []);

(async () => {
  await ponte.vincular(KEY, LAUDO);
  confere('Ao abrir o laudo, o histórico do banco vem para a Marina', () => MZ.historico(KEY).length === 1 && MZ.historico(KEY)[0].id === 'b5');
  confere('Chaves que não são da Marina continuam no localStorage', () => { MZ.gravar('econ.teste.ponte', { a: 1 }); return local['econ.teste.ponte'] === '{"a":1}' && MZ.ler('econ.teste.ponte').a === 1; });

  diz('fígado com esteatose leve'); await espera();
  const p1 = MZ.propostasDe(KEY)[0];
  confere('Sugestão por voz → um pedido "propor" com a sugestão do kit e "voz"', () => ops().length === 1 && ops()[0].op === 'propor' && ops()[0].js === p1.id && ops()[0].prop.est === 'Fígado' && ops()[0].quem.origem === 'voz');
  confere('A ponte guarda o id do banco', () => ponte !== null && avisos.length === 1 && !avisos[0].erro);

  diz('confirma essa alteração'); await espera();
  confere('Confirmar → "decidir confirmar" com o id do kit, e o id do banco vai junto', () => ops().length === 1 && ops()[0].op === 'decidir' && ops()[0].acao === 'confirmar' && ops()[0].js[0] === p1.id && ult().ids[p1.id][0] === 100);
  confere('Saiu da lista porque foi decidida: não vira "retirar"', () => !ops().some(o => o.op === 'retirar'));

  diz('tira o baço'); await espera();
  diz('rejeita essa sugestão'); await espera();
  confere('Rejeitar → "decidir rejeitar"', () => ops().length === 1 && ops()[0].op === 'decidir' && ops()[0].acao === 'rejeitar');

  diz('marca o fígado como revisado'); await espera();
  confere('Revisada → "revisar" com o nome da estrutura', () => ops().some(o => o.op === 'revisar' && o.est === 'Fígado' && o.on === true));

  // botão ↓ da Doutora: entra direto ("aplicar"), sem "decidir" separado
  const c = PC.ctxLaudo(), linha = L.ests.find(e => e.nome === 'Fígado').linhas[0].t;
  PC.moverBotao(c, 'mover', 'Fígado', linha, 1, 'Linha 1 desceu'); await espera();
  confere('Botão ↓ → "aplicar" (entra direto) e nenhum "decidir"', () => ops().length === 1 && ops()[0].op === 'aplicar' && ops()[0].prop.tipo === 'mover' && ops()[0].quem.origem === 'clique');

  // desfazer: quem desfaz é o banco; a Marina diz o que voltou e a memória fica igual à do banco
  resposta = () => ({ ids: {}, erro: null, disse: ['Voltei o laudo a como estava.'], estado: { laudo: LAUDO, propostas: [{ tipo: 'tirar_estrutura', est: 'Baço', origem: 'pc', _bd: 101, _bv: 1 }], historico: [], revisadas: {} } });
  diz('desfaz'); await espera(); await new Promise(r => setTimeout(r, 0));
  confere('Desfazer → um pedido "desfazer" só', () => ops().length === 1 && ops()[0].op === 'desfazer');
  confere('A Marina diz o que o banco desfez', () => /Pronto, Doutora\. Voltei o laudo/.test(fala()));
  confere('A sugestão que voltou ao amarelo aparece com o mesmo id do kit', () => MZ.propostasDe(KEY).length === 1 && MZ.propostasDe(KEY)[0].id !== 'b101' && ult().ids !== undefined);

  // conflito: o banco recusa, a memória fica como o banco e a tela é avisada
  const p2 = MZ.propostasDe(KEY)[0];
  resposta = () => ({ ids: {}, erro: { op: 0, conflito: true, msg: 'Essa sugestão já tinha sido decidida ou mudou em outro aparelho.' }, disse: [], estado: { laudo: LAUDO, propostas: [], historico: [], revisadas: {} } });
  diz('confirma essa alteração'); await espera();
  confere('Conflito → a tela recebe o aviso', () => avisos[avisos.length - 1].erro && avisos[avisos.length - 1].erro.conflito);
  confere('Conflito → a lista fica como a do banco (vazia)', () => MZ.propostasDe(KEY).length === 0 && p2);

  // sugestão retirada sem decidir (a Marina trocou por outra)
  diz('vesícula com cálculo de 0,9 cm'); await espera();
  const p3 = MZ.propostasDe(KEY)[0];
  MZ.gravarPropostas(KEY, []); await espera();
  confere('Saiu sem decidir → "retirar"', () => ops().length === 1 && ops()[0].op === 'retirar' && ops()[0].js === p3.id);

  // laudo que a ponte não conhece não gera pedido
  const antes = lotes.length; MZ.gravarPropostas('OUTRO|Tireoide', [{ id: 'x', tipo: 'tirar', est: 'Lobo', alvo: 'a' }]); await espera();
  confere('Laudo sem vínculo não manda nada ao banco', () => lotes.length === antes);

  // motor.js e kit.js do app são cópias de docs/marina (com uma linha de aviso no topo): não podem ficar diferentes
  const W = path.dirname(PONTE), ler = f => fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n');
  for (const nome of ['motor.js', 'kit.js'])
    if (fs.existsSync(path.join(W, nome))) confere('A cópia de ' + nome + ' no app é igual à de docs/marina', () => ler(path.join(W, nome)).split('\n').slice(1).join('\n') === ler(path.join(D, nome)));

  console.log(linhas.join('\n'));
  console.log(`\nResultado: ${ok} de ${tot} certos.`);
  process.exitCode = ok === tot ? 0 : 1;
})();
