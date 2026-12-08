// Teste da Marina no canto da tela Laudos (Parte 07): kit + motor + ponte + tela.js, com o C# e a tela de mentira.
// Confere os ganchos (abrir paciente, começar, confirmar o exame, imprimir), a espera enquanto o laudo novo abre,
// o ligar/desligar por usuário e que o canto do app é o mesmo do protótipo. Rodar: node testes/tela.js
const fs = require('fs'), path = require('path');
const D = path.join(__dirname, '..');
const W = process.env.MARINA_APP || path.join(D, '..', '..', 'src', 'Econcenter.Desktop', 'wwwroot', 'js', 'marina');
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

// ---- C# de mentira: a ponte (Carregar/Executar) e a tela Laudos (Focar, Comecar, Finalizar, Imprimir, Mudou)
const chamadas = []; let proximo = 100;
const dotnet = {
  async invokeMethodAsync(metodo, ...a) {
    chamadas.push([metodo, ...a]);
    if (metodo === 'Carregar') return JSON.stringify({ laudo: a[0], propostas: [], historico: [], revisadas: {} });
    if (metodo === 'Executar') { const lote = JSON.parse(a[1]), ids = {}; for (const o of lote.ops) if (o.op === 'propor' || o.op === 'aplicar') ids[o.js] = [proximo++, 1]; return JSON.stringify({ ids, erro: null, disse: [] }); }
    return null;
  },
};
const ponte = require(path.join(W, 'ponte.js')).criar(MZ, dotnet, window.localStorage);
MZ.usarArmazem(ponte.armazem);
const { criar } = require(path.join(W, 'tela.js'));
let desenhos = 0;
const T = criar(MZ, MarinaAssistente, ponte, dotnet, { dados: { MOD, LIB, CONC }, usuario: 7, impressoras: ['Sala de laudos', 'Recepção'] }, () => desenhos++);
const A = T.A;
A.h.state.mz.palco = true;

const EX = 'Abdome total', KM = 'AT-000451|' + EX, KJ = 'AT-000452|' + EX;
const ctx = (key, nome) => ({ key, L: MZ.novoLaudoL(MOD, EX), exame: EX, rotulo: nome + ' · ' + EX, exames: [EX] });
T.pacientes([{ code: 'AT-000451', nome: 'Maria das Dores', exames: [EX], status: 'atendendo' },
             { code: 'AT-000452', nome: 'Joana Silva', exames: [EX], status: 'laudo' },
             { code: 'AT-000453', nome: 'Rita Souza', exames: ['Tireoide'], status: 'aguardando' }]);

let ok = 0, tot = 0; const linhas = [];
const confere = (titulo, cond) => { let c = false, erro = ''; try { c = !!cond(); } catch (e) { erro = ' [' + e.message + ']'; } tot++; if (c) ok++; linhas.push((c ? '✓ ' : '✗ ') + titulo + erro); };
const fala = () => { const c = A.s.conversa.filter(x => x.quem === 'marina'); return c.length ? c[c.length - 1].texto : ''; };
const diz = txt => A.processar('Marina, ' + txt, 'voz');
const espera = () => new Promise(r => setTimeout(r, 0)).then(() => ponte.pronto());
const ult = m => chamadas.filter(c => c[0] === m).slice(-1)[0];

(async () => {
  confere('A fila vem da tela com os status do kit', () => A.pacientes().length === 3 && T.est.pacientes[2].status === 'Aguardando');
  confere('As impressoras da clínica (sem IP) vão para a Marina', () => MZ.IMPRESSORAS[0] === 'Sala de laudos' && MZ.IMPRESSORAS.length === 2);

  // sem laudo aberto
  diz('fígado com esteatose leve');
  confere('Sem laudo aberto, a Marina pede o paciente', () => /não tem laudo aberto/i.test(fala()));

  // abrir a Maria: a tela abre (Focar) e a Marina espera o laudo chegar
  diz('abre a Maria');
  confere('"Abre a Maria" → a tela abre o atendimento e o exame', () => ult('Focar') && ult('Focar')[1] === 'AT-000451' && ult('Focar')[2] === EX);
  diz('fígado com esteatose leve');
  confere('Enquanto o laudo abre, o pedido espera (não cai em outro laudo)', () => T.est.fila.length === 1 && MZ.propostasDe(KM).length === 0);
  await ponte.vincular(KM, 51); T.contexto(JSON.stringify(ctx(KM, 'Maria')));
  await espera();
  confere('Chegou o laudo: o pedido que esperava vira sugestão amarela da Maria', () => T.est.fila.length === 0 && MZ.propostasDe(KM).length === 1);
  confere('…e vai ao banco pela ponte ("propor", por voz)', () => { const e = ult('Executar'); return e && e[1] === 51 && JSON.parse(e[2]).ops[0].op === 'propor' && JSON.parse(e[2]).ops[0].quem.origem === 'voz'; });
  confere('…e a tela é avisada para recarregar (Mudou)', () => !!ult('Mudou'));

  // "aprova tudo" confirma pelo gancho (banco decide)
  diz('confirma tudo'); await espera();
  confere('"Confirma tudo" → decidir "confirmar" no banco', () => { const e = ult('Executar'); return JSON.parse(e[2]).ops.some(o => o.op === 'decidir' && o.acao === 'confirmar'); });
  confere('…e a Marina diz o que confirmou', () => /Confirmad/.test(fala()) && MZ.propostasDe(KM).length === 0);

  // laudo que demora a abrir: depois do tempo, a Marina avisa e não faz nada
  diz('abre a Joana');
  diz('vesícula com cálculo de 1 cm');
  confere('Outro paciente: espera de novo', () => T.est.esperando === KJ && T.est.fila.length === 1);
  T.contexto(JSON.stringify(ctx(KM, 'Maria')));   // a tela ainda mostra a Maria: continua esperando
  confere('Laudo errado não solta o que esperava', () => T.est.fila.length === 1);
  await ponte.vincular(KJ, 52); T.contexto(ctx(KJ, 'Joana')); await espera();
  confere('Laudo da Joana chegou: a sugestão é da Joana, não da Maria', () => MZ.propostasDe(KJ).length === 1 && MZ.propostasDe(KM).length === 0);

  // paciente aguardando: pergunta antes de começar
  diz('abre a Rita');
  confere('Paciente aguardando: pergunta se começa o atendimento', () => /ainda não começou/.test(fala()) && T.est.esperando === null);
  diz('sim');
  confere('"Sim" → a tela começa o atendimento (Comecar)', () => ult('Comecar') && ult('Comecar')[1] === 'AT-000453');
  T.contexto(null); T.est.esperando = null; T.est.fila = [];

  // confirmar o exame e imprimir: são da tela
  T.contexto(ctx(KJ, 'Joana'));
  MZ.gravarPropostas(KJ, []); await espera();
  diz('confirmar laudo');
  if (/confirma\?|tem certeza|Confirmo/i.test(fala()) || A.s.pend) diz('sim');
  confere('"Confirmar laudo" → a tela confirma o exame (Finalizar, por voz)', () => ult('Finalizar') && ult('Finalizar')[1] === KJ && ult('Finalizar')[2] === 'voz');
  MZ.registrar(KJ, { acao: 'finalizar', est: 'Laudo', txt: 'Exame confirmado pela médica', onde: 'pc', origem: 'voz' });
  diz('imprimir o laudo na recepção');
  if (A.s.pend) diz('sim');
  confere('"Imprimir na recepção" → a tela imprime na impressora 2 (índice 1)', () => ult('Imprimir') && ult('Imprimir')[1] === KJ && ult('Imprimir')[2] === 1);
  T.avisar('Documento enviado à impressora Recepção.');
  confere('A tela conta pela Marina que o documento foi enviado', () => /enviado à impressora/.test(fala()));

  // ligar/desligar: por usuário
  diz('desativar');
  confere('"Marina, desativar" → desligada para este usuário', () => local['econ.marina.desligada.u7'] === 'true' && local['econ.marina.desligada'] === undefined);
  const nAntes = chamadas.length; diz('fígado com esteatose leve'); await espera();
  confere('Desligada: não interpreta nem sugere nada', () => MZ.propostasDe(KJ).length === 0 && chamadas.length === nAntes);
  ponte.usuario(8);
  confere('Outro usuário no mesmo computador: a Marina dele está ligada', () => !MZ.ler('econ.marina.desligada'));
  ponte.usuario(7);
  diz('ativar');
  confere('"Marina, ativar" → volta para este usuário', () => local['econ.marina.desligada.u7'] === 'false' && /Voltei/.test(fala()));

  // mãos livres lembrado por usuário
  const v = T.valores();
  confere('O canto tem o ⏻ e o botão mãos livres', () => typeof v.mzAlternarLigada === 'function' && typeof v.mzTogMaos === 'function');
  confere('Valores redesenham a tela da Marina', () => desenhos > 0);

  // o canto do app é o do protótipo
  const canto = require(path.join(W, 'canto.js'));
  confere('canto.js traz o canto do protótipo (rosto, ⏻, ⋯) com o "📋 Laudo" escondido', () => canto.html.includes('{{mzChamar}}') && canto.html.includes('{{mzAlternarLigada}}') && canto.html.includes('hidden onClick="{{mzAbrirResumo}}"') && canto.css.includes('mzAurora'));
  const ler = f => fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n');
  confere('A cópia de mini-dc.js no app é igual à de docs/marina', () => ler(path.join(W, 'mini-dc.js')).split('\n').slice(1).join('\n') === ler(path.join(D, 'mini-dc.js')));

  console.log(linhas.join('\n'));
  console.log(`\nResultado: ${ok} de ${tot} certos.`);
  process.exitCode = ok === tot ? 0 : 1;
  process.exit();
})();
