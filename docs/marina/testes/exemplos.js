// PROTÓTIPO — os exemplos de conversa pedidos pela cliente (agenda, laudo e dia a dia), na tela de Laudos do PC.
const fs = require('fs'), path = require('path');
const pasta = ['prototipo', 'project'].map(d => path.join(__dirname, '..', '..', d)).find(d => fs.existsSync(path.join(d, 'Laudo.dc.html')));
const store = {}; global.window = { localStorage: { getItem: k => store[k] ?? null, setItem: (k, v) => store[k] = v }, addEventListener() {}, speechSynthesis: { cancel() {}, speak() {}, getVoices: () => [] } };
global.SpeechSynthesisUtterance = function () {}; global.DCLogic = class { constructor() {} setState(o) { Object.assign(this.state, o); } };
const load = f => { const s = fs.readFileSync(path.join(pasta, f), 'utf8').replace(/\r\n/g, '\n'); const js = s.split('data-dc-script')[1].split('>').slice(1).join('>').split('</script>')[0]; return eval(js + ';Component'); };
const pc = new (load('Laudo.dc.html'))({}); pc.renderVals();
const D = t => { pc.mzA.processar('Marina, ' + t, 'texto'); const v = pc.renderVals(); const fala = pc.state.mz.conversa.filter(c => c.quem === 'marina').slice(-1)[0].texto; console.log('Dra.: ' + t + '\n   Marina: ' + fala); return v; };
console.log('== AGENDA =='); ['como tá minha agenda hoje?', 'qual o meu primeiro horário amanhã?', 'tenho algum horário livre hoje à tarde?', 'quem é o próximo paciente e qual exame ele vai fazer?',
 'bloqueia a minha agenda de sexta-feira a partir das 14h', 'sim', 'passa o paciente das 15h20 para as 15h40', 'sim', 'encaixa a paciente Ana Clara hoje às 15h para um ultrassom transvaginal', 'sim',
 'cancela o horário das 16h de hoje', 'sim', 'adiciona uma observação no agendamento das 14h40 dizendo que precisa de contraste'].forEach(D);
console.log('\n== LAUDO =='); ['abre o modelo de laudo de ultrassom de abdome total pro paciente atual', 'preenche como exame normal e coloca na conclusão exame ultrassonográfico dentro dos limites da normalidade',
 'anota aí na descrição do fígado: dimensões aumentadas, contornos regulares e ecotextura homogênea, compatível com esteatose grau 1', 'sim, pode adicionar na conclusão',
 'muda a medida do rim direito para 10,4 por 4,8 centímetros', 'apaga o último parágrafo da descrição da vesícula biliar', 'troca a palavra homogênea por heterogênea no fígado',
 'lê a conclusão desse laudo pra mim antes de eu fechar', 'perfeito, pode salvar e finalizar o laudo', 'sim'].forEach(D);
console.log('\n== DIA A DIA =='); ['e aí, beleza?', 'bom dia', 'como andam as coisas?', 'e as novidades?', 'bora tomar um café?', 'tem um minutinho?', 'me passa a senha do wi-fi', 'aceita pix ou cartão?', 'faz sentido o que eu tô falando?', 'já almoçou?', 'quem é você?', 'qual o preparo do abdome total?', 'e da transvaginal, qual o preparo?', 'tchau, até amanhã'].forEach(D);
const at = JSON.parse(store['econ.atend']); console.log('\nNa agenda: ' + at.filter(a => a.day === 3).map(a => a.time + ' ' + a.name.split(' ')[0] + ' [' + a.status + ']' + (a.obs ? ' obs: ' + a.obs : '')).join(' | '));
console.log('Bloqueios: ' + store['econ.agenda.bloqueios']); console.log('Laudo pronto? ' + JSON.stringify(pc.state.ready));
