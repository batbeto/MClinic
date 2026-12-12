// Teste do celular da Dra. (Parte 10): a cifra (igual à do PC: o mesmo vetor fixo de CelularTestes.cs), o link do QR code,
// o correio (pedido → resposta do PC, aviso "mudou", celular desautorizado), os ganchos do kit no celular
// (PDF e "Imprimir no PC" vão ao PC) e que a página /c está gerada com os MESMOS kit/motor/ponte/tela. Rodar: node testes/celular.js
const fs = require('fs'), path = require('path');
const D = path.join(__dirname, '..'), RAIZ = path.join(D, '..', '..');
const W = process.env.MARINA_APP || path.join(RAIZ, 'src', 'Econcenter.Desktop', 'wwwroot', 'js', 'marina');
const CEL = path.join(RAIZ, 'src', 'Econcenter.Nuvem', 'Celular');
const ler = f => fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n');
if (!globalThis.crypto) globalThis.crypto = require('crypto').webcrypto;
const local = {};
global.window = { localStorage: { getItem: k => local[k] ?? null, setItem: (k, v) => { local[k] = v; }, removeItem: k => { delete local[k]; } }, addEventListener() {},
  speechSynthesis: { cancel() {}, speak() {}, getVoices: () => [] }, crypto: globalThis.crypto };
global.SpeechSynthesisUtterance = function (t) { this.text = t; };
const C = require(path.join(CEL, 'celular.js'));
const codigo = ler(path.join(D, 'motor.js')).replace(/if \(typeof module[^\n]*/, '') + '\n' + ler(path.join(D, 'kit.js'));
const { MZ, MarinaAssistente } = eval(codigo + '; ({ MZ, MarinaAssistente })');

let ok = 0, tot = 0; const linhas = [];
async function confere(nome, f) { tot++; let r = false; try { r = await f(); } catch (e) { r = false; nome += ' — ' + e.message; } if (r) ok++; linhas.push((r ? '✓ ' : '✗ ') + nome); }
const esperar = ms => new Promise(f => setTimeout(f, ms));

(async () => {
  const CHAVE = 'AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8';
  const ENV = 'ZGVmZ2hpamtsbW5vB3cdx1XJEvFLFjCau0RKhmC2JDCpCpoexvPRAsWqxHbMT8d4hn6jgf_rYw';
  const c = await C.cifra(CHAVE, globalThis.crypto.subtle);
  await confere('Abre o envelope fechado pelo PC (vetor fixo de CelularTestes.cs)', async () => (await c.abrir(ENV)) === 'Olá, Doutora! {"t":"fila"}');
  await confere('Fecha e abre de novo; cada envelope com nonce novo', async () => { const a = await c.fechar('laudo'), b = await c.fechar('laudo'); return a !== b && (await c.abrir(a)) === 'laudo'; });
  await confere('Outra chave não abre', async () => { const o = await C.cifra(C.b64(new Uint8Array(32).fill(7)), globalThis.crypto.subtle); try { await o.abrir(ENV); return false; } catch (e) { return true; } });

  // link do QR code: o que vem depois do "#" fica só no celular
  const tok = 'T'.repeat(43);
  await confere('Link do QR code guarda o acesso e depois funciona sem o "#"', () => {
    const a = C.acesso({ hash: '#' + tok + '.' + CHAVE }, window.localStorage), b = C.acesso({ hash: '' }, window.localStorage);
    return a.doLink && a.token === tok && a.chave === CHAVE && b.token === tok && !b.doLink;
  });
  await confere('Link estragado não vale', () => { delete local['econ.celular.acesso']; return C.acesso({ hash: '#abc.def' }, window.localStorage) === null; });

  // correio de mentira: a nuvem + o PC da clínica (que responde com a mesma chave)
  let seq = 0, respostas = [], status = 200; const pedidos = [];
  const fetch_ = async (url, init) => {
    if (status !== 200) return { status, ok: false };
    if (url.startsWith('c/api/pedido')) {
      const m = JSON.parse(await c.abrir(JSON.parse(init.body).blob)); pedidos.push(m);
      if (m.t === 'fila') respostas.push({ seq: ++seq, blob: await c.fechar(JSON.stringify({ id: m.id, ok: true, fila: [{ code: 'AT-1', nome: 'Ana' }] })) });
      return { status: 200, ok: true, json: async () => ({ seq }) };
    }
    const depois = +new URL('https://x/' + url).searchParams.get('depois');
    if (depois < 0) return { status: 200, ok: true, json: async () => ({ itens: [], ultimo: seq, clinica: true }) };
    await esperar(5);
    const itens = respostas.filter(r => r.seq > depois);
    return { status: 200, ok: true, json: async () => ({ itens, ultimo: seq, clinica: true }) };
  };
  let mudou = 0, estado = '';
  const k = C.correio({ token: tok }, c, fetch_, () => mudou++, e => { estado = e; }, { tentar401: 3, espera401: 40 });
  const r = await k.pedir({ t: 'fila' });
  await confere('Pedido cifrado chega ao PC e a resposta volta pelo id', () => r.ok && r.fila[0].nome === 'Ana' && pedidos[0].t === 'fila' && !!pedidos[0].id);
  respostas.push({ seq: ++seq, blob: await c.fechar('{"t":"mudou"}') }); await esperar(50);
  await confere('Aviso "mudou" do PC chega', () => mudou === 1);
  respostas.push({ seq: ++seq, blob: 'lixo-que-nao-abre' }); await esperar(50);
  await confere('Envelope que não abre é ignorado', () => estado === 'ok');
  status = 401; await esperar(20);
  await confere('Um 401 sozinho não derruba o celular (o PC pode ainda não ter registrado)', () => estado !== 'sem-acesso');
  await esperar(200); k.parar();
  await confere('Celular desautorizado no PC (401 seguido): aviso de sem acesso', () => estado === 'sem-acesso');

  // ganchos do kit no celular: PDF e "Imprimir no PC" vão ao PC (o celular não imprime folha montada aqui)
  const pt = require(path.join(W, 'ponte.js')).criar(MZ, { async invokeMethodAsync(m, ...a) { return m === 'Carregar' ? JSON.stringify({ laudo: a[0], propostas: [], historico: [{ acao: 'finalizar', onde: 'pc', origem: 'clique', est: 'Laudo', quando: '10:00' }], revisadas: {} }) : JSON.stringify({ ids: {}, erro: null, disse: [] }); } }, window.localStorage);
  MZ.usarArmazem(pt.armazem);
  const chamados = [];
  const T = require(path.join(W, 'tela.js')).criar(MZ, MarinaAssistente, pt, { invokeMethodAsync: async () => null },
    { dados: { MOD: {}, LIB: {}, CONC: [] }, onde: 'celular', ganchos: { saidaCelular: (cx, modo) => chamados.push('pdf:' + modo), filaPC: () => chamados.push('fila'), reordenar: o => chamados.push('ordem:' + o.join('/')) } });
  const ctx = { key: 'AT-1|Abdome', exame: 'Abdome', rotulo: 'Ana · Abdome', exames: ['Abdome'], L: { ests: [], conc: [] } };
  await pt.vincular(ctx.key, 7); T.contexto(ctx);
  const cx = T.A.ctxLaudo();
  T.A.saidaCelular(cx, 'pdf'); T.A.mandarParaPC(cx);
  await confere('No celular, PDF e "Imprimir no PC" pedem ao PC', () => chamados.join(',') === 'pdf:pdf,fila' && T.A.o.onde === 'celular');
  T.pacientes([{ code: 'AT-1', nome: 'Ana', exames: ['Abdome'], status: 'laudo' }, { code: 'AT-2', nome: 'Bia', exames: ['Mamas'], status: 'aguardando' }]);
  T.A.moverFila({ code: 'AT-1' }, 1);
  await confere('"Mudar a ordem ‹ ›" no celular grava a ordem no PC (a mesma fila)', () => chamados.includes('ordem:AT-2/AT-1') && !local['econ.fila']);

  // a página /c: gerada do protótipo, com os mesmos arquivos
  const html = ler(path.join(CEL, 'celular.html'));
  await confere('celular.html foi gerada com o celular.js, o kit e a ponte de agora (rode build_celular_app.py)', () =>
    [ler(path.join(CEL, 'celular.js')), ler(path.join(D, 'kit.js')), ler(path.join(D, 'motor.js')), ler(path.join(W, 'ponte.js')), ler(path.join(W, 'tela.js')), ler(path.join(D, 'mini-dc.js'))].every(s => html.includes(s)));
  await confere('Tela do celular é a do protótipo (abas Marina/Laudo/Histórico), em tela cheia e sem nome fixo', () =>
    html.includes('{{mzIrHist}}') && html.includes('{{mzImprimirPC}}') && !html.includes('390px') && !html.includes('Creuzelina') && !/https?:\/\/(?!fonts\.|web\.dev\/)/.test(html.replace(/http:\/\/www\.w3\.org[^"']*/g, '')));   // web.dev: só um texto de erro do onnxruntime

  console.log(linhas.join('\n'));
  console.log(`\nResultado: ${ok} de ${tot} certos.`);
  process.exitCode = ok === tot ? 0 : 1;
  process.exit();
})();
