// PROTÓTIPO — a Marina aprendendo com os laudos da Doutora (hábitos, rede e conversa do dia a dia).
const fs = require('fs'), path = require('path');
const achar = ['prototipo', 'project'].map(d => path.join(__dirname, '..', '..', d, 'Marina.dc.html')).find(f => fs.existsSync(f));
const js = fs.readFileSync(achar, 'utf8').replace(/\r\n/g, '\n').split('data-dc-script')[1].split('>').slice(1).join('>').split('</script>')[0];
const store = {}; global.window = { localStorage: { getItem: k => store[k] ?? null, setItem: (k, v) => store[k] = v }, speechSynthesis: { cancel() {}, speak() {} } };
global.SpeechSynthesisUtterance = function () {};
const { MZ, MarinaAssistente } = eval(js.split('class Component extends DCLogic')[0] + '; ({ MZ, MarinaAssistente })');
const MOD = eval('(' + js.slice(js.indexOf('this.MOD = ') + 11, js.indexOf(';\n', js.indexOf('this.MOD = '))) + ')');
const LIB = eval('(' + js.match(/LIB: (\{"[\s\S]*?\}), CONC:/)[1] + ')'), CONC = eval('(' + js.match(/CONC: (\[\[[\s\S]*?\]\]) \}/)[1] + ')');
const DIAS = ['Seg 23/11', 'Ter 24/11', 'Qua 25/11', 'Qui 26/11', 'Sex 27/11', 'Sáb 28/11', 'Dom 29/11'];
const host = { state: {}, setState(o) { Object.assign(this.state, o); } };
let key = 'AT-1|Abdome total', L = MZ.novoLaudoL(MOD, 'Abdome total');
const pacs = [{ code: 'AT-1', nome: 'Paciente Teste', exames: ['Abdome total'], status: 'Atendendo' }];
const A = new MarinaAssistente(host, { onde: 'celular', dados: { MOD, LIB, CONC }, seed: [], hoje: 3, dias: DIAS, contexto: () => ({ key, L, exame: 'Abdome total', rotulo: 'Paciente Teste · Abdome total', exames: ['Abdome total'] }),
  pacientes: () => pacs, focar: () => 'ok' });
const fala = t => { A.processar('Marina, ' + t, 'texto'); const r = host.state.mz.conversa.slice(-1)[0].texto; console.log('  Dra.: ' + t + '\n    Marina: ' + r); return r; };
const aprova = () => { L = MZ.propostasDe(key).reduce((x, p) => MZ.aplicar(x, p), L); MZ.gravarPropostas(key, []); };
console.log('== 3 laudos da Doutora: esteatose leve, conclusão dela, e sempre tira o Retroperitônio ==');
for (let n = 1; n <= 3; n++) {
  L = MZ.novoLaudoL(MOD, 'Abdome total'); key = 'AT-' + n + '|Abdome total';
  fala('fígado com esteatose grau 1'); fala('tira o retroperitônio'); aprova();
  L = { ...L, conclusao: 'Esteatose hepática leve. Demais estruturas sem alterações.' };
  const rv = A.revisar(L, 'Abdome total'); console.log('  → laudo ' + n + ' pronto: a Marina revisou (' + rv.laudos + ' laudos, ' + rv.aprendeu + ' linhas aprendidas)');
}
console.log('\n== 4º laudo: a Marina já conhece o jeito da Doutora ==');
L = MZ.novoLaudoL(MOD, 'Abdome total'); key = 'AT-4|Abdome total';
const r1 = fala('abre o paciente teste');
const r2 = fala('sim');
const r3 = fala('fígado com esteatose grau 1');
const r4 = fala('sim');
aprova(); console.log('    → conclusão no laudo: ' + L.conclusao + ' | Retroperitônio no laudo? ' + L.ests.some(e => e.nome === 'Retroperitônio'));
console.log('\n== rede: a Doutora escolhe a mesma frase depois de recusar a primeira ==');
for (let n = 0; n < 4; n++) { fala('fígado com algo diferente no parênquima'); if (host.state.mz.conf) { const c = host.state.mz.conf; console.log('    (1ª opção oferecida: ' + c.lista[0].texto.slice(0, 60) + '…)'); fala('a segunda'); } MZ.gravarPropostas(key, []); }
console.log('    pesos da rede: ' + JSON.stringify(A.motor.A.rede.w.map(x => +x.toFixed(2))) + ' · treinada ' + A.motor.A.rede.n + 'x');
console.log('\n== conversa do dia a dia ==');
['como você está', 'estou cansada', 'que horas são', 'qual é o seu nome', 'muito bem, Marina', 'conta uma piada', 'desculpa', 'fala mais devagar', 'aprende: comprar pão amanhã'].forEach(fala);
const ok = [/Tiro Retroperitônio, como de costume/.test(r1), /Saem Retroperitônio/.test(r2), /Ponho também na conclusão/.test(r3), /conclusão/.test(r4) && L.conclusao.includes('Esteatose hepática leve'), !L.ests.some(e => e.nome === 'Retroperitônio')];
console.log('\nResultado: ' + ok.filter(Boolean).length + ' de ' + ok.length + ' comportamentos aprendidos certos.');
