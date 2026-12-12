// Teste da página do celular dentro do app Android (src/Nuvem/Celular/android.js): fora do app não muda nada;
// dentro, o microfone e a voz do Android aparecem para o kit como SpeechRecognition e speechSynthesis, o PDF vai ao app
// e o celular.html gerado leva o android.js. Rodar: node testes/android.js
const fs = require('fs'), path = require('path'), vm = require('vm');
const D = path.join(__dirname, '..'), RAIZ = path.join(D, '..', '..');
const CEL = path.join(RAIZ, 'src', 'Econcenter.Nuvem', 'Celular');
const fonte = fs.readFileSync(path.join(CEL, 'android.js'), 'utf8');

let ok = 0, tot = 0; const linhas = [];
async function confere(nome, f) { tot++; let r = false; try { r = await f(); } catch (e) { r = false; nome += ' — ' + e.message; } if (r) ok++; linhas.push((r ? '✓ ' : '✗ ') + nome); }
const esperar = ms => new Promise(f => setTimeout(f, ms));

/** Uma "janela" com o app: guarda cada chamada ao app e responde o que o teste mandar. */
function janela(ua, mz) {
  const chamadas = [], respostas = {};
  const w = { navigator: { userAgent: ua }, setTimeout, console,
    prompt(texto) { const m = /^econ-app:(.*)$/s.exec(texto); if (!m) return null; const c = JSON.parse(m[1]); chamadas.push(c); return JSON.stringify(respostas[c.m] ?? { ok: true }); } };
  w.window = w; if (mz) w.MZ = mz;
  vm.createContext(w); vm.runInContext(fonte, w);
  return { w, chamadas, respostas };
}

(async () => {
  await confere('Fora do app (Chrome comum) não muda nada', () => {
    const { w } = janela('Mozilla/5.0 (Linux; Android 14) Chrome/131.0 Mobile Safari/537.36');
    return w.SpeechRecognition === undefined && w.EconAndroid === undefined && w.__econAndroid === undefined;
  });

  const ua = 'Mozilla/5.0 (Linux; Android 14; wv) Chrome/131.0 Mobile Safari/537.36 EconcenterApp/1';
  const { w, chamadas } = janela(ua);
  await confere('No app: SpeechRecognition, webkitSpeechRecognition, speechSynthesis e EconAndroid existem', () =>
    typeof w.SpeechRecognition === 'function' && w.webkitSpeechRecognition === w.SpeechRecognition && typeof w.speechSynthesis.speak === 'function' && typeof w.EconAndroid.abrirPdf === 'function');

  // ouvir: do jeito que o kit usa (lang, interimResults, continuous; onstart/onresult/onerror/onend)
  const ev = []; const R = new w.SpeechRecognition(); R.lang = 'pt-BR'; R.interimResults = true; R.continuous = true;
  R.onstart = () => ev.push('inicio'); R.onresult = e => { for (let i = e.resultIndex; i < e.results.length; i++) ev.push((e.results[i].isFinal ? 'F:' : 'P:') + e.results[i][0].transcript); };
  R.onerror = e => ev.push('erro:' + e.error); R.onend = () => ev.push('fim');
  R.start();
  await confere('start() pede ao app para ouvir em pt-BR, com parciais e sem o bip (a Marina está calada)', () => {
    const c = chamadas.at(-1); return c.m === 'ouvir' && c.a.lang === 'pt-BR' && c.a.parcial === true && c.a.semBip === true; });
  w.__econAndroid({ e: 'ouvir', f: 'inicio' });
  w.__econAndroid({ e: 'ouvir', f: 'parcial', t: 'marina fígado' });
  w.__econAndroid({ e: 'ouvir', f: 'final', t: 'marina fígado normal' });
  w.__econAndroid({ e: 'ouvir', f: 'fim' });
  await confere('O que o Android ouviu chega ao kit: início, parcial, final e fim, nessa ordem', () =>
    ev.join('|') === 'inicio|P:marina fígado|F:marina fígado normal|fim');

  ev.length = 0; R.start(); w.__econAndroid({ e: 'ouvir', f: 'fim', erro: 'no-speech' });
  await confere('Silêncio do Android vira "no-speech" e depois o fim (o kit liga de novo sozinho)', () => ev.join('|') === 'erro:no-speech|fim');

  ev.length = 0; R.start(); R.abort(); await esperar(5);
  w.__econAndroid({ e: 'ouvir', f: 'final', t: 'atrasado' });
  await confere('abort() cancela no app, avisa "aborted" e ignora o que chegar atrasado', () =>
    chamadas.at(-1).m === 'ouvirCancelar' && ev.join('|') === 'erro:aborted|fim');

  ev.length = 0; R.start(); R.stop();
  await confere('stop() pede ao app para parar de ouvir', () => chamadas.at(-1).m === 'ouvirParar');
  w.__econAndroid({ e: 'ouvir', f: 'fim' }); ev.length = 0;

  const outro = janela(ua);
  outro.respostas.ouvir = { erro: 'not-allowed' };
  const ev2 = []; const R2 = new outro.w.SpeechRecognition(); R2.onerror = e => ev2.push('erro:' + e.error); R2.onend = () => ev2.push('fim'); R2.start(); await esperar(5);
  await confere('Sem permissão do microfone: "not-allowed" (o kit mostra o aviso e para)', () => ev2.join('|') === 'erro:not-allowed|fim');

  const calada = janela(ua, { falando: () => true });
  new calada.w.SpeechRecognition().start();
  await confere('Com a Marina falando, o microfone liga com o bip normal (não silencia a voz dela)', () => calada.chamadas.at(-1).a.semBip === false);

  // falar: a voz do Android enquanto a Dora não chegou
  const fala = []; const u = new w.SpeechSynthesisUtterance('Boa tarde, Doutora!'); u.rate = 1.1; u.onstart = () => fala.push('inicio'); u.onend = () => fala.push('fim');
  await confere('getVoices() tem uma voz pt-BR (o kit escolhe a voz por aí)', () => w.speechSynthesis.getVoices().some(v => v.lang === 'pt-BR'));
  w.speechSynthesis.speak(u);
  const cf = chamadas.at(-1);
  await confere('speak() manda o texto e o ritmo ao app e fica "falando"', () => cf.m === 'falar' && cf.a.texto === 'Boa tarde, Doutora!' && cf.a.ritmo === 1.1 && w.speechSynthesis.speaking);
  w.__econAndroid({ e: 'falar', id: cf.a.id, f: 'inicio' }); w.__econAndroid({ e: 'falar', id: cf.a.id, f: 'fim' });
  await confere('Início e fim da fala chegam ao kit e "falando" volta a falso', () => fala.join('|') === 'inicio|fim' && !w.speechSynthesis.speaking);
  const fala2 = []; const u2 = new w.SpeechSynthesisUtterance('Texto longo'); u2.onend = () => fala2.push('fim');
  w.speechSynthesis.speak(u2); w.speechSynthesis.cancel();
  await confere('cancel() cala o app e encerra a fala pendente (o kit não fica esperando)', () => chamadas.at(-1).m === 'calar' && fala2.join() === 'fim' && !w.speechSynthesis.speaking);

  // PDF e QR code
  w.EconAndroid.abrirPdf('Laudo LD-000012.pdf', 'JVBERi0x');
  await confere('PDF do laudo vai ao app com o nome e os bytes', () => { const c = chamadas.at(-1); return c.m === 'abrirPdf' && c.a.nome === 'Laudo LD-000012.pdf' && c.a.dados === 'JVBERi0x'; });
  w.EconAndroid.lerQr();
  await confere('"Ler o QR code" abre o leitor do app', () => chamadas.at(-1).m === 'lerQr');
  await confere('Mensagem estranha do app é ignorada sem erro', () => { w.__econAndroid(null); w.__econAndroid('x'); w.__econAndroid({ e: 'ouvir', f: 'parcial', t: 'sem ninguém ouvindo' }); return true; });

  // a página gerada leva o android.js antes do celular.js
  const html = fs.readFileSync(path.join(CEL, 'celular.html'), 'utf8');
  await confere('celular.html gerado traz o android.js antes do celular.js', () => {
    const a = html.indexOf('EconcenterApp'), c = html.indexOf('const GUARDA'); return a > 0 && c > a; });
  const cel = fs.readFileSync(path.join(CEL, 'celular.js'), 'utf8');
  await confere('celular.js usa o app para o PDF e para ler o QR code de novo', () => cel.includes('raiz.EconAndroid.abrirPdf(') && cel.includes('raiz.EconAndroid.lerQr()'));

  console.log(linhas.join('\n'));
  console.log(`\nResultado: ${ok} de ${tot} certos.`);
  process.exitCode = ok === tot ? 0 : 1;
})();
