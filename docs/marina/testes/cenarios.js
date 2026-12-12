// PROTÓTIPO — a "Dra." fala com a Marina em vários exames; confere o laudo depois de aprovar as sugestões.
// Uso: node cenarios.js   (lê o motor, o kit e os dados da tela do celular gerada pelo build2.py)
const fs = require('fs'), path = require('path');
const achar = ['prototipo', 'project'].map(d => path.join(__dirname, '..', '..', d, 'Marina.dc.html')).find(f => fs.existsSync(f));
const html = fs.readFileSync(achar, 'utf8').replace(/\r\n/g, '\n');
const js = html.split('data-dc-script')[1].split('>').slice(1).join('>').split('</script>')[0];
const store = {}; global.window = { speechSynthesis: { cancel() {}, speak() {} }, localStorage: { getItem: k => store[k] ?? null, setItem: (k, v) => store[k] = v } };
global.SpeechSynthesisUtterance = function () {};
const pre = js.split('class Component extends DCLogic')[0];
const dados = k => { const i = js.indexOf('this.' + k + ' = ') + ('this.' + k + ' = ').length; return js.slice(i, js.indexOf(';\n', i)); };
const { MZ, MarinaAssistente } = eval(pre + '; ({ MZ, MarinaAssistente })');
const MOD = eval('(' + dados('MOD') + ')'), LIB = eval('(' + js.match(/LIB: (\{"[\s\S]*?\}), CONC:/)[1] + ')'), CONC = eval('(' + js.match(/CONC: (\[\[[\s\S]*?\]\]) \}/)[1] + ')');
const DIAS = ['Seg 23/11', 'Ter 24/11', 'Qua 25/11', 'Qui 26/11', 'Sex 27/11', 'Sáb 28/11', 'Dom 29/11'];

let ok = 0, falhas = [];
function sessao(exame, passos) {
  const host = { state: {}, setState(o) { Object.assign(this.state, o); } };
  let L = MZ.novoLaudoL(MOD, exame); const key = 'AT-TESTE|' + exame;
  MZ.gravarPropostas(key, []);
  const A = new MarinaAssistente(host, { onde: 'celular', dados: { MOD, LIB, CONC }, seed: [], hoje: 3, dias: DIAS, contexto: () => ({ key, L, exame, rotulo: 'teste' }) });
  console.log('\n=== ' + exame + ' ===');
  for (const [cmd, conferir, rot, seMarinaPerguntar] of passos) {
    A.processar(cmd, 'texto');
    let resp = host.state.mz.conversa.slice(-1)[0].texto;
    // quando a Marina não tem certeza, ela lê a frase mais parecida e pergunta; a "Dra." responde
    if (host.state.mz.conf) { const r = seMarinaPerguntar || 'sim'; A.processar(r, 'texto'); resp = 'perguntou: ' + resp.slice(0, 110) + '… | Dra.: “' + r + '” | ' + host.state.mz.conversa.slice(-1)[0].texto; }
    // a Dra. aprova tudo no PC
    const ramo = MZ.propostasDe(key).reduce((x, p) => MZ.aplicar(x, p), L);
    const txt = ramo.ests.map(e => '[' + e.nome + '] ' + e.linhas.map(l => MZ.preencher(l)).join(' | ')).join('\n') + '\n[CONCLUSÃO] ' + ramo.conclusao;
    let passou = true; try { passou = conferir ? conferir(txt, ramo, resp) : true; } catch (e) { passou = false; }
    if (passou) ok++; else falhas.push(exame + ': ' + cmd);
    console.log((passou ? '  ✓ ' : '  ✗ ') + '“' + cmd + '”  →  ' + resp + (rot && !passou ? '\n      esperado: ' + rot : ''));
  }
  const final = MZ.propostasDe(key).reduce((x, p) => MZ.aplicar(x, p), L);
  console.log('  — laudo final (' + MZ.propostasDe(key).length + ' sugestões aprovadas):');
  final.ests.forEach(e => console.log('    ' + e.nome.toUpperCase() + ': ' + e.linhas.map(l => MZ.preencher(l)).join(' ').slice(0, 230)));
  console.log('    CONCLUSÃO: ' + final.conclusao);
}
const tem = s => t => t.toLowerCase().includes(s.toLowerCase());
const naoTem = s => t => !t.toLowerCase().includes(s.toLowerCase());
const est = (nome, s) => (t, L) => { const e = L.ests.find(x => x.nome === nome); return !!e && e.linhas.some(l => MZ.preencher(l).toLowerCase().includes(s.toLowerCase())); };
const semEst = nome => (t, L) => !L.ests.some(x => x.nome === nome);
const conc = s => (t, L) => L.conclusao.toLowerCase().includes(s.toLowerCase());

sessao('Abdome total', [
  ['fígado com esteatose grau 1', est('Fígado', 'discreto aumento da ecogenicidade'), 'esteatose leve no fígado'],
  ['vesícula com cálculo de 1,5 centímetros', est('Vesícula biliar', '1,5'), 'cálculo de 1,5 cm na vesícula'],
  ['rim esquerdo mede nove vírgula oito por quatro vírgula um', est('Rins', 'rim esquerdo mede: 9,8 por 4,1'), 'medida do rim esquerdo'],
  ['corrige o rim esquerdo para 10 por 4', (t, L) => est('Rins', 'rim esquerdo mede: 10 por 4')(t, L) && !t.includes('9,8'), 'valores corrigidos, sem 9,8'],
  ['tira o baço', semEst('Baço'), 'sem a estrutura Baço'],
  ['troca homogênea por heterogênea no fígado', est('Fígado', 'heterogênea e as bordas'), 'palavra trocada no fígado'],
  ['tira a linha da veia porta', naoTem('calibre normal da veia porta'), 'linha da veia porta removida'],
  ['escreve bexiga com paredes discretamente espessadas', est('Bexiga', 'paredes discretamente espessadas'), 'texto livre na bexiga'],
  ['conclusão esteatose hepática', conc('esteatose'), 'conclusão com esteatose'],
  ['acrescenta na conclusão colelitíase', (t, L) => conc('esteatose')(t, L) && /calculos|litíase/i.test(L.conclusao), 'as duas conclusões'],
  ['pâncreas normal', est('Pâncreas', 'pâncreas de dimensões'), 'pâncreas normal do modelo'],
  ['desfazer', conc('esteatose'), 'última sugestão (pâncreas) retirada'],
  ['baço normal', est('Baço', 'baço de dimensões normais'), 'Baço volta (estrutura inteira)'],
  ['troca a frase do baço por baço aumentado', est('Baço', 'aumentadas'), 'frase inteira trocada no baço'],
  ['remove a vesícula', semEst('Vesícula biliar'), 'estrutura inteira removida'],
]);
sessao('Tireoide', [
  ['nódulo na tireoide de 1,2 por 0,8 centímetros', est('Tireoide', 'nódulo'), 'nódulo na tireoide'],
  ['tira a linha do nódulo', naoTem('nódulo sólido hipoecóico e heterogêneo'), 'nódulo removido'],
  ['tireoide normal', est('Tireoide', 'tireoide tópica'), 'tireoide normal do modelo'],
  ['conclusão tireoide normal', conc('tireóide ecograficamente normal'), 'conclusão normal da tireoide'],
]);
sessao('Transvaginal', [
  ['endométrio mede 0,8 cm', est('Útero', '0,8'), 'medida do endométrio'],
  ['cisto no ovário direito de 3 cm', est('Ovários', 'cístic'), 'formação cística no ovário'],
  ['útero com miomatose', est('Útero', 'nódulo'), 'nódulo/mioma no útero'],
  ['conclusão cisto anexial direito', conc('cisto anexial direito'), 'conclusão do cisto'],
]);
sessao('Próstata', [
  ['próstata aumentada', est('Próstata', 'aument'), 'próstata aumentada'],
  ['bexiga com resíduo pós miccional de 50 ml', est('Bexiga', '50'), 'resíduo de 50 ml'],
  ['conclusão aumento prostático', conc('prost'), 'conclusão de próstata'],
]);
sessao('Mamas e regiões axilares', [
  ['mama com nódulo sólido de 1 por 0,8 cm', est('Mamas', 'presença de nódulo sólido'), 'frase de nódulo sólido da Dra.'],
  ['tira a última', tem('[Mamas]'), 'remove a última (texto continua com Mamas)'],
  ['conclusão mamas normais', conc('mamas'), 'conclusão normal das mamas'],
]);
sessao('Abdome total', [
  ['aprende: fígado com calcificação puntiforme de 0,3 cm', null],
  ['fígado com calcificação puntiforme de 0,4 cm', est('Fígado', 'calcificação puntiforme de 0,4 cm'), 'usa a frase recém-aprendida com o valor novo'],
  ['quando eu disser fígado brilhante é esteatose leve', null],
  ['fígado brilhante', est('Fígado', 'discreto aumento da ecogenicidade'), 'usa o apelido ensinado'],
  ['aprende conclusão: Esteatose hepática leve, recomenda-se correlação clínica.', null],
  ['conclusão esteatose leve correlação clínica', conc('recomenda-se correlação'), 'usa a conclusão aprendida'],
]);
console.log('\nResultado: ' + ok + ' de ' + (ok + falhas.length) + ' passos certos.' + (falhas.length ? '\nErrou: \n  - ' + falhas.join('\n  - ') : ''));
