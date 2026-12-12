// Teste da voz da Marina, a Dora (Parte 08): texto → fonemas (léxico do espeak-ng + regras para nomes), números e unidades,
// falas sem as frases do laudo (só lidas quando a Doutora pede), o kit usando a Dora quando ela existe, e as cópias do app
// e do celular iguais às de docs/marina. Com MARINA_MODELO=pasta (kokoro-v1.0.int8.onnx + ort-wasm-simd-threaded.wasm)
// também gera áudio de verdade. Rodar: node testes/voz.js
const fs = require('fs'), path = require('path');
const D = path.join(__dirname, '..'), RAIZ = path.join(D, '..', '..');
const W = process.env.MARINA_APP || path.join(RAIZ, 'src', 'Econcenter.Desktop', 'wwwroot', 'js', 'marina');
const CEL = path.join(RAIZ, 'src', 'Econcenter.Nuvem', 'Celular');
const ler = f => fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n');
const V = require(path.join(D, 'voz.js'));
const lex = JSON.parse(ler(path.join(D, 'voz', 'lexico.json')));
let ok = 0, tot = 0; const linhas = [];
async function confere(nome, f) { tot++; let r = false; try { r = await f(); } catch (e) { r = false; nome += ' — ' + e.message; } if (r) ok++; linhas.push((r ? '✓ ' : '✗ ') + nome); }

(async () => {
  await confere('Números, vírgula, unidades e horas por extenso', () =>
    V.normalizar('Nódulo de 1,2 cm e 10,05 mm às 10:30, 25% e 3º exame') === 'Nódulo de um vírgula dois centímetros e dez vírgula zero cinco milímetros às dez e trinta, vinte e cinco por cento e terceiro exame');
  await confere('Dra. vira Doutora e códigos (AT-000123) não são lidos', () => V.normalizar('Dra. Ana, AT-000123') === 'Doutora Ana,');
  await confere('Por extenso até milhares', () => V.porExtenso(2026) === 'dois mil e vinte e seis' && V.porExtenso(115) === 'cento e quinze' && V.porExtenso(100) === 'cem');
  await confere('Palavras dos laudos vêm do léxico (espeak-ng)', () => V.fonemas('Fígado de ecogenicidade aumentada.', lex) === [lex['fígado'], lex['de'], lex['ecogenicidade'], lex['aumentada'] + '.'].join(' '));
  await confere('O léxico cobre o vocabulário dos modelos e das frases', () => {
    const txt = ler(path.join(D, 'frases.json')) + ler(path.join(D, 'modelos.json'));
    const ws = [...new Set((txt.replace(/\\u([0-9a-f]{4})/gi, (_, h) => String.fromCharCode(parseInt(h, 16))).match(/[a-zà-ü]{3,}/gi) || []).map(w => w.toLowerCase()))];
    const fora = ws.filter(w => !lex[w]); return fora.length / ws.length < 0.01;
  });
  // regras para nomes (sem léxico): parecidas com o espeak-ng
  const nomes = { creuzelina: 'krˌeʊzelˈinæ', 'joão': 'ʒuˈɐ̃ʊ̃', marina: 'maɾˈinæ', 'gonçalves': 'ɡõŋsˈaʊvys' };
  const ed = (a, b) => { const d = Array.from({ length: a.length + 1 }, (_, i) => [i]); for (let j = 1; j <= b.length; j++) d[0][j] = j;
    for (let i = 1; i <= a.length; i++) for (let j = 1; j <= b.length; j++) d[i][j] = Math.min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1)); return d[a.length][b.length]; };
  await confere('Nomes fora do léxico: regras do português chegam perto do espeak-ng', () => Object.entries(nomes).every(([w, p]) => ed(V.palavra(w), p.replace(/ˌ/g, '')) <= 3));
  await confere('Regras acertam a maioria das palavras do léxico (≥ 60% idênticas)', () => {
    const ws = Object.keys(lex).filter(w => /^[a-zà-ü]{3,}$/.test(w)); let iguais = 0;
    for (const w of ws) if (V.palavra(w) === lex[w].replace(/ˌ/g, '')) iguais++;
    return iguais / ws.length >= 0.6;
  });

  // o kit: a Dora no lugar da voz do navegador, e as frases do laudo só quando a Doutora pede
  const local = {}, falado = [];
  global.window = { localStorage: { getItem: k => local[k] ?? null, setItem: (k, v) => { local[k] = v; } }, addEventListener() {},
    speechSynthesis: { cancel() {}, speak(u) { falado.push('navegador:' + u.text); }, getVoices: () => [] } };
  global.SpeechSynthesisUtterance = function (t) { this.text = t; };
  const codigo = ler(path.join(D, 'motor.js')).replace(/if \(typeof module[^\n]*/, '') + '\n' + ler(path.join(D, 'kit.js'));
  const { MZ, MarinaAssistente } = eval(codigo + '; ({ MZ, MarinaAssistente })');
  const host = { state: {}, setState(o) { Object.assign(this.state, o); } };
  const A = new MarinaAssistente(host, { onde: 'pc', dados: { MOD: {}, LIB: {}, CONC: [] }, seed: [], hoje: 0, dias: [] });
  A.s.falar = true;
  const dora = []; let parou = 0;
  MZ.voz = { falar: (t, op) => { dora.push(t); if (op && op.fim) op.fim(); }, parar: () => { parou++; }, falando: () => false };
  A.lerTudo = false; A.falarAlto('Pronto! Sai de Baço: “Ecotextura preservada.”. Ficou em amarelo.');
  await confere('Com a Dora, a fala vai para ela (não para a voz do navegador)', () => dora.length === 1 && !falado.length);
  await confere('Sem pedir, a frase do laudo (entre “ ”) não é lida', () => dora[0] === 'Pronto! Sai de Baço. Ficou em amarelo.');
  await confere('"lê…", "repete", "como ficou?", "o que você mudou?" pedem a leitura', () =>
    ['Marina, lê a linha 3', 'repete', 'como ficou?', 'Marina, o que você mudou', 'ler a conclusão'].every(c => A.pediuLeitura(c)) && !A.pediuLeitura('tira a linha 3') && !A.pediuLeitura('confirma'));
  A.lerTudo = true; A.falarAlto('Linha 3: “Ecotextura preservada.”');
  await confere('Quando a Doutora pede, a frase do laudo é lida', () => dora[1] === 'Linha 3: “Ecotextura preservada.”');
  await confere('Só a frase do laudo: fala o curto', () => { A.lerTudo = false; A.falarAlto('“Ecotextura preservada.”'); return dora[2] === 'Pronto.'; });
  MZ.calar();
  await confere('"Pare" cala a Dora', () => parou > 0);
  MZ.voz = null; A.lerTudo = false; A.falarAlto('Feito! Sai: “x”.');
  await confere('Sem a Dora, usa a voz do navegador (também sem a frase do laudo)', () => falado[falado.length - 1] === 'navegador:Feito! Sai.');

  // cópias
  await confere('A cópia de voz.js no app é igual à de docs/marina', () => ler(path.join(W, 'voz.js')).split('\n').slice(1).join('\n') === ler(path.join(D, 'voz.js')));
  await confere('Os arquivos pequenos da voz no app e no celular são os de docs/marina/voz', () =>
    ['ort.wasm.min.js', 'ort-wasm-simd-threaded.mjs', 'lexico.json', 'pf_dora.bin'].every(n => fs.readFileSync(path.join(W, 'voz', n)).equals(fs.readFileSync(path.join(D, 'voz', n))))
    && ['ort-wasm-simd-threaded.mjs', 'lexico.json', 'pf_dora.bin'].every(n => fs.readFileSync(path.join(CEL, 'voz', n)).equals(fs.readFileSync(path.join(D, 'voz', n)))));
  await confere('A página do celular leva a voz (voz.js e o motor)', () => { const h = ler(path.join(CEL, 'celular.html')); return h.includes(ler(path.join(D, 'voz.js'))) && h.includes(ler(path.join(D, 'voz', 'ort.wasm.min.js')).trim()); });
  await confere('A voz pf_dora tem 510 estilos de 256 números', () => fs.statSync(path.join(D, 'voz', 'pf_dora.bin')).size === 510 * 256 * 4);

  if (process.env.MARINA_MODELO) {
    const ort = require(path.join(process.env.MARINA_ORT || 'onnxruntime-web'));
    const P = process.env.MARINA_MODELO;
    const voz = V.criar({ ort, arquivo: async n => { const f = ['kokoro-v1.0.int8.onnx', 'ort-wasm-simd-threaded.wasm'].includes(n) ? path.join(P, n) : path.join(D, 'voz', n); const b = fs.readFileSync(f); return b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength); } });
    const som = await voz.gerar('Laudo confirmado, Doutora!');
    await confere('Gera a fala de verdade (1 a 4 segundos para "Laudo confirmado, Doutora!")', () => som.length / V.TAXA > 1 && som.length / V.TAXA < 4);
  }

  console.log(linhas.join('\n'));
  console.log(`\nResultado: ${ok} de ${tot} certos.`);
  process.exitCode = ok === tot ? 0 : 1;
  process.exit();
})();
