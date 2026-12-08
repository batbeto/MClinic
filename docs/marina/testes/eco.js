// PROTÓTIPO — reproduz o vídeo de 05/12: a Marina ouvindo a própria voz e conversa misturada com laudo.
const fs = require('fs'), path = require('path');
const pasta = ['prototipo', 'project'].map(d => path.join(__dirname, '..', '..', d)).find(d => fs.existsSync(path.join(d, 'Marina.dc.html')));
const js = fs.readFileSync(path.join(pasta, 'Marina.dc.html'), 'utf8').replace(/\r\n/g, '\n').split('data-dc-script')[1].split('>').slice(1).join('>').split('</script>')[0];
const store = {}; let falou = []; global.window = { localStorage: { getItem: k => store[k] ?? null, setItem: (k, v) => store[k] = v }, speechSynthesis: { cancel() { falou.push('[CALOU]'); }, speak(u) { falou.push(u.text); }, getVoices: () => [] } };
global.SpeechSynthesisUtterance = function (t) { this.text = t; };
const { MZ, MarinaAssistente } = eval(js.split('class Component extends DCLogic')[0] + '; ({ MZ, MarinaAssistente })');
const MOD = eval('(' + js.slice(js.indexOf('this.MOD = ') + 11, js.indexOf(';\n', js.indexOf('this.MOD = '))) + ')');
const LIB = eval('(' + js.match(/LIB: (\{"[\s\S]*?\}), CONC:/)[1] + ')'), CONC = eval('(' + js.match(/CONC: (\[\[[\s\S]*?\]\]) \}/)[1] + ')');
const host = { state: {}, setState(o) { Object.assign(this.state, o); } };
const L = MZ.novoLaudoL(MOD, 'Abdome total');
const A = new MarinaAssistente(host, { onde: 'celular', dados: { MOD, LIB, CONC }, seed: [], hoje: 3, dias: [], contexto: () => ({ key: 'AT|Abdome total', L, exame: 'Abdome total', rotulo: 'Maria · Abdome total' }) });
host.state.mz.palco = true;
let ok = 0, tot = 0;
const ouvir = (txt, espera) => { // simula o reconhecimento de voz entregando uma frase
  const marca = { quem: 'marca' }; host.state.mz.conversa = [...host.state.mz.conversa.slice(-10), marca]; const limpo = A.limparEco(txt);
  if (limpo) A.processar(limpo, 'voz');
  const cv = host.state.mz.conversa, novas = cv.slice(cv.indexOf(marca) + 1).filter(c => c.quem === 'marina').map(c => c.texto);
  const certo = espera(limpo, novas); tot++; if (certo) ok++;
  console.log((certo ? '✓ ' : '✗ ') + 'ouviu: “' + txt + '”' + (limpo === null ? '  → era a voz dela: ignorou' : limpo !== txt ? '  → limpou para: “' + limpo + '”' : '') + (novas.length ? '\n     Marina: ' + novas.join(' | ') : '\n     (Marina ficou quieta)'));
};
A.processar('Marina, boa noite', 'texto');                         // ela responde "Boa noite, Doutora!..."
const ultimaFala = () => falou.filter(x => x !== '[CALOU]').slice(-1)[0];
ouvir(ultimaFala().toLowerCase().replace(/[!.,]/g, ''), (l) => l === null);   // o microfone pega a resposta dela inteira
ouvir('oi', (l, n) => n.length === 1);
ouvir('doutora', (l, n) => l === null || n.length === 0);
A.processar('Marina, rins com algo estranho', 'texto');            // ela pergunta "não tenho certeza… É essa?"
ouvir('desculpe marina ' + ultimaFala().toLowerCase().replace(/[!.,:“”]/g, '').split(' ').slice(0, 12).join(' '), (l, n) => l && /desculpe/.test(l) && !/certeza/.test(l));   // a Doutora fala por cima do eco
ouvir(ultimaFala().toLowerCase().replace(/[!.,:“”]/g, '').split(' ').slice(6, 16).join(' '), (l) => l === null);   // pedaço do meio da fala dela
ouvir('pare', (l, n) => n.length === 1 && /Parei/.test(n[0]) && falou.includes('[CALOU]'));
ouvir('que coisa', (l, n) => n.every(x => !/certeza|frase mais parecida/.test(x)));
ouvir('fígado com esteatose grau 2', (l, n) => n.some(x => /Fígado|esteatose|ecogenicidade/i.test(x)));
console.log('\nResultado: ' + ok + ' de ' + tot + ' certos.');
