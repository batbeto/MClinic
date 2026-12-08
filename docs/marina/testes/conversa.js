// PROTÓTIPO — conversa da "Dra." com a Marina no celular, com o laudo do PC aberto ao mesmo tempo.
// Uso: node conversa.js   (usa as telas geradas em ../../prototipo ou ../../project)
const fs = require('fs'), path = require('path');
const pasta = ['prototipo', 'project'].map(d => path.join(__dirname, '..', '..', d)).find(d => fs.existsSync(path.join(d, 'Marina.dc.html')));
const store = {}; global.window = { localStorage: { getItem: k => store[k] ?? null, setItem: (k, v) => store[k] = v }, addEventListener() {}, speechSynthesis: { cancel() {}, speak(u) { setTimeout(() => u.onend && u.onend(), 0); } } };
global.SpeechSynthesisUtterance = function (t) { this.text = t; };
global.DCLogic = class { constructor() {} setState(o) { Object.assign(this.state, o); } };
const load = f => { const s = fs.readFileSync(path.join(pasta, f), 'utf8').replace(/\r\n/g, '\n'); const js = s.split('data-dc-script')[1].split('>').slice(1).join('>').split('</script>')[0]; return eval(js + ';Component'); };
const pc = new (load('Laudo.dc.html'))({}); pc.renderVals();
const cel = new (load('Marina.dc.html'))({}); let v = cel.renderVals();
const D = t => { cel.mzA.processar(t, 'voz'); v = cel.renderVals(); console.log('Dra.: ' + t + '\n   Marina: ' + v.mzUltima + (v.mzConfOn ? '\n      (opções na tela: ' + v.mzConf.length + ')' : '')); };
['fígado com esteatose', 'Marina', 'boa tarde, Marina', 'abre o José', 'sim', 'próstata aumentada', 'próximo exame', 'abre a Maria', 'abrir tireoide',
 'tireoide com algo diferente no lobo', 'a próxima', 'sim', 'procura frases de vesícula', 'a segunda', 'quero o fígado brilhando', 'não', 'não', 'não', 'não',
 'quando eu disser fígado brilhante é esteatose leve', 'fígado brilhante', 'Marina, como está o laudo?', 'me mostra o resumo', 'fecha o resumo', 'quem é o próximo', 'obrigada, Marina'].forEach(D);
const vp = pc.renderVals(); console.log('\nNo PC: ' + vp.mzPropsTxt + ' | paciente aberto no PC: ' + vp.pt.nome + ' · ' + vp.exame);
setTimeout(() => { console.log('Marina saiu da frente depois do “obrigada”: ' + !cel.state.mz.palco); process.exit(0); }, 1500);
