# PROTÓTIPO — página de teste de voz da Marina, fora do quadro do protótipo (o quadro bloqueia o microfone).
# Abre direto no Chrome ou no Edge: dois cliques no arquivo. Usa o mesmo motor, o mesmo kit e os dados da Dra.
import json, os, re, html
D = os.path.dirname(os.path.abspath(__file__))
import sys; sys.path.insert(0, D)
from rosto import rosto
import build2 as B   # reaproveita dados, CSS e caminhos (gera as telas também)
css = B.MZ_CSS.replace('<style>', '').replace('</style>', '')
mini = open(os.path.join(D, 'mini-dc.js'), encoding='utf-8').read()
EXEMPLOS = "['abre a Maria', 'listar tudo do pâncreas', 'a quarta', 'eu quero adicionar uma descrição ao fígado', 'fígado com esteatose leve', 'confirmar linha 1', 'rejeitar linha', 'tira a linha 3', 'troca a linha 2 por ecotextura homogênea', 'depois da linha 1 escreve pequeno cisto simples de 0,8 cm', 'adiciona a estrutura apêndice', 'confirmar todas as revisões', 'confirmar laudo', 'imprimir o laudo', 'mostra o histórico', 'pare']"
# a Marina do canto e a de tela cheia são as MESMAS do protótipo; aqui o "Laudo" (folha da Dra.) não precisa abrir por cima
WID = B.WIDGET.replace('<button type="button" onClick="{{mzAbrirResumo}}"', '<button type="button" hidden onClick="{{mzAbrirResumo}}"')
CHIP = "padding: 6px 11px; border-radius: 999px; font: 600 12.5px Inter, sans-serif; cursor: pointer; min-height: 34px; margin: 2px"
TELA = """<header class="topo"><div class="tit"><b>Laudo</b> <span>{{mzFoco}}</span></div>
<div class="chips"><sc-for list="{{mzPacs}}" as="c"><button type="button" onClick="{{c.pick}}" style="{{c.style}}">{{c.nome}} · {{c.status}}</button></sc-for></div>
<div class="chips"><button type="button" onClick="{{tRecomecar}}" title="Apaga as sugestões, o histórico e os laudos deste teste" style="background: #fff; border: 1px dashed #B9CCCB; color: #4F6463; padding: 6px 11px; border-radius: 999px; font: 600 12.5px Inter, sans-serif; cursor: pointer; min-height: 34px; margin: 2px">↺ Recomeçar o teste</button></div>
<div class="chips"><sc-for list="{{mzExames}}" as="c"><button type="button" onClick="{{c.pick}}" style="{{c.style}}">{{c.nome}}</button></sc-for><sc-if value="{{tTemPend}}"><button type="button" onClick="{{tConfTodas}}" style="background: #1E6B3A; color: #fff; border: 0; """ + CHIP + """">✓ Confirmar todas as sugestões</button></sc-if></div></header>
<main class="pg" aria-label="Laudo">
<sc-if value="{{tSemLaudo}}"><p style="font-size: 15px">Nenhum atendimento começado. Diga “Marina, abre a Maria” ou toque num paciente acima.</p></sc-if>
<sc-if value="{{mzTemL}}">""" + B.LAUDO_VIEW + """
<sc-if value="{{tPronto}}"><div class="cx"><b>Imprimir</b><div style="font-size: 12.5px; color: #4F6463">Impressoras da rede da clínica</div><div><sc-for list="{{tImps}}" as="i"><button type="button" onClick="{{i.pick}}" style="{{i.style}}">{{i.nome}}</button></sc-for></div>
<div style="display: flex; gap: 8px; margin-top: 6px; flex-wrap: wrap"><button type="button" onClick="{{tImprimir}}" style="padding: 9px 14px; border-radius: 10px; border: 0; background: #0B6B6A; color: #fff; font: 700 14px Inter, sans-serif; cursor: pointer; min-height: 44px">Imprimir laudo</button><button type="button" onClick="{{tReabrir}}" style="padding: 9px 14px; border-radius: 10px; border: 1px solid #B9CCCB; background: #fff; font: 600 13px Inter, sans-serif; cursor: pointer; min-height: 44px">Reabrir para corrigir</button></div>
<div role="status" style="font-weight: 600; margin-top: 6px">{{tImpTxt}}</div><sc-if value="{{tImpNota}}"><div style="font-size: 12px; color: #4F6463">A impressora não informa quando termina: confira a folha.</div></sc-if>
<details style="margin-top: 6px"><summary style="cursor: pointer; font-size: 13px">Ver o texto que vai para a folha</summary><pre style="white-space: pre-wrap; font: 13px/1.5 Georgia, serif; background: #fff; border: 1px solid #DDE5E4; border-radius: 8px; padding: 8px">{{tFolha}}</pre></details></div></sc-if>
</sc-if>
<details class="cx" style="margin-top: 14px" open="{{mzAjudaOn}}"><summary style="cursor: pointer; font-weight: 600">Comandos da Marina (tudo o que ela entende, por voz ou digitando no ⋯)</summary><div style="margin-top: 6px; display: flex; flex-direction: column; gap: 8px"><sc-for list="{{mzComandos}}" as="cg"><div><div style="font: 700 13px Inter, sans-serif; color: #0B5554">{{cg.g}}</div><div style="font-size: 13px; color: #24403F; line-height: 1.5">{{cg.x}}</div></div></sc-for></div></details>
<details class="cx" style="margin-top: 14px"><summary style="cursor: pointer; font-weight: 600">Frases para testar (toque para a Marina ouvir como se fosse a voz)</summary><div style="margin-top: 6px"><sc-for list="{{mzExemplos}}" as="x"><button type="button" onClick="{{x.usar}}" style="background: #fff; border: 1px solid #B9CCCB; color: #12302F; """ + CHIP + """">“{{x.t}}”</button></sc-for></div></details>
<p style="font-size: 12px; color: #5E6E6D">{{mzNApr}} aprendidos · {{mzLaudosRevisados}} laudos revisados · protótipo de teste</p>
</main>""" + WID
pagina = """<!doctype html>
<html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Marina — teste de voz (protótipo)</title>
<style>
body{margin:0;font-family:Inter,Segoe UI,system-ui,sans-serif;background:#F4F7F7;color:#12302F}
""" + css + """
.topo{position:sticky;top:0;z-index:20;background:#fff;border-bottom:1px solid #DDE7E6;padding:10px 290px 8px 20px;display:flex;flex-direction:column;gap:2px}
.tit{font-size:15px}.tit span{color:#4F6463;margin-left:6px}
.chips{display:flex;flex-wrap:wrap}
.pg{box-sizing:border-box;max-width:1200px;padding:14px 290px 40px 20px;margin:0 auto}
.cx{background:#fff;border:1px solid #DDE7E6;border-radius:12px;padding:10px 12px;margin-top:10px}
.aviso{position:relative;z-index:10;background:#FFF1B8;color:#3A2E00;border-bottom:2px solid #D4A800;padding:12px 16px;font:600 15px/1.45 Inter,Segoe UI,sans-serif;display:none}
.aviso b{color:#7A2E00}
@media (max-width:820px){.topo{padding-right:16px;padding-top:76px}.pg{padding-right:16px}}
</style></head><body>
<div class="aviso" id="aviso" role="alert"></div>
<div id="app"></div>
<script>
""" + mini + B.MZ_JS + """
// ---- página de teste: faz o papel do PC (dona do laudo). As telas são as mesmas do protótipo, desenhadas pelo mini-dc. ----
const MOD = """ + B.MOD + """, LIB = """ + B.LIB + """, CONC = """ + B.CONC + """, SEED = """ + B.SEED + """;
let tela = null;
const host = { state: { foco: null }, setState(o) { Object.assign(this.state, o); if (tela) tela.agendar(); } };
const agendar = () => tela && tela.agendar();
const atend = () => MZ.ler('econ.atend') || SEED;
const lista = () => { const o = { Atendendo: 0, Laudo: 1, Aguardando: 2 }; return atend().filter(a => a.day === 3 && a.status in o).sort((a, b) => o[a.status] - o[b.status] || a.time.localeCompare(b.time)); };
const foco = () => { const l = lista(), f = host.state.foco; let a = f && l.find(x => x.code === f.at); if (!a) a = l.find(x => ['Atendendo', 'Laudo'].includes(x.status)); if (!a) return null; return { a, ex: f && f.at === a.code && a.exams.includes(f.ex) ? f.ex : a.exams[0] }; };
const laudoDe = (key, ex) => { const t = MZ.ler('econ.laudos.pc') || {}; return t[key] ? t[key].L : MZ.novoLaudoL(MOD, ex); };
const contexto = () => { const f = foco(); if (!f || !['Atendendo', 'Laudo'].includes(f.a.status)) return null; const key = f.a.code + '|' + f.ex; return { key, L: laudoDe(key, f.ex), exame: f.ex, rotulo: MZ.curto(f.a.name) + ' · ' + f.ex, exames: f.a.exams }; };
const PC = { onde: 'pc', origem: 'manual' };
const A = new MarinaAssistente(host, { onde: 'pc', sempre: true, cantoPadrao: true, dados: { MOD, LIB, CONC }, seed: SEED, hoje: 3, dias: """ + B.DIAS + """,
  contexto, semLaudo: 'Diga o nome do paciente, Doutora.',
  pacientes: () => lista().map(a => ({ code: a.code, nome: a.name, exames: a.exams, status: a.status, log: a.log || [] })),
  focar: (code, ex) => { const a = lista().find(x => x.code === code); if (!a) return false; host.setState({ foco: { at: code, ex: ex || a.exams[0] } }); return ['Atendendo', 'Laudo'].includes(a.status) ? 'ok' : 'comecar'; },
  comecar: code => { MZ.gravar('econ.atend', atend().map(x => x.code === code ? { ...x, status: 'Atendendo' } : x)); agendar(); },
  onAgenda: () => agendar(), mudou: () => agendar(),
  decidir: (acao, ids, quem, vistos, revisar) => { const c = contexto(); const r = MZ.decidirGuardado(c.key, MOD, acao, ids, quem, vistos, revisar); agendar(); return r; },
  finalizarExame: (key, quem) => { MZ.registrar(key, { acao: 'finalizar', est: 'Laudo', txt: 'Exame confirmado pela médica', ...quem }); const c = contexto(); if (c) A.revisar(c.L, c.exame); agendar(); },
  imprimir: (key, i) => imprimirTeste(key, i, { onde: 'pc', origem: 'voz' }) });
function imprimirTeste(key, i, quem) { const t = MZ.ler('econ.teste.imp') || {}; t[key] = 'solicitado'; MZ.gravar('econ.teste.imp', t); MZ.gravar('econ.teste.impSel', i); agendar();
  setTimeout(() => { const t2 = MZ.ler('econ.teste.imp') || {}; t2[key] = 'enviado'; MZ.gravar('econ.teste.imp', t2); MZ.registrar(key, { acao: 'imprimir', est: 'Laudo', txt: 'Enviado à ' + MZ.IMPRESSORAS[i], ...quem }); agendar(); }, 1200); }
host.state.mz.palco = true; host.state.mz.modo = 'canto';
function valores() {
  const recomecar = () => { if (!confirm('Apagar as sugestões, o histórico e os laudos deste teste?')) return; Object.keys(localStorage).filter(k => k.startsWith('econ.')).forEach(k => localStorage.removeItem(k)); location.reload(); };
  const v0 = A.vals(""" + EXEMPLOS + """), ctx = contexto();
  const v = { ...v0, tRecomecar: recomecar };
  if (!ctx) return { ...v, tSemLaudo: true };
  const props = MZ.propostasDe(ctx.key), pronto = !!A.exameConfirmado(ctx.key), imp = (MZ.ler('econ.teste.imp') || {})[ctx.key] || 'preparado', sel = MZ.ler('econ.teste.impSel') || 0;
  return { ...v, tSemLaudo: false, tTemPend: props.length > 0, tConfTodas: () => { MZ.decidirGuardado(ctx.key, MOD, 'confirmar', props.map(x => x.id), PC); agendar(); },
    tPronto: pronto, tImpTxt: MZ.IMPRESSAO[imp], tImpNota: imp === 'enviado', tFolha: MZ.textoImpressao(ctx.L).join('\\n'),
    tImps: MZ.IMPRESSORAS.map((nome, i) => ({ nome, pick: () => { MZ.gravar('econ.teste.impSel', i); agendar(); }, style: (i === sel ? 'background:#0B6B6A;color:#fff;border:1px solid #0B6B6A;' : 'background:#fff;border:1px solid #B9CCCB;color:#12302F;') + '""" + CHIP.replace(' ', '') + """' })),
    tImprimir: () => { if (imp !== 'solicitado') imprimirTeste(ctx.key, sel, PC); },
    tReabrir: () => { MZ.registrar(ctx.key, { acao: 'reabrir', est: 'Laudo', txt: 'Laudo reaberto para correção', ...PC }); agendar(); } };
}
tela = MiniDC.montar(document.getElementById('app'), """ + json.dumps(TELA) + """, valores);
tela.desenhar();
try { window.speechSynthesis.onvoiceschanged = () => {}; } catch (e) {}
// aviso: aberta direto do arquivo, ou fora do Edge, a página não tem a voz da Francisca e o microfone pede permissão toda hora
(function () {
  const arquivo = location.protocol === 'file:', edge = navigator.userAgent.includes('Edg/'), av = document.getElementById('aviso'), msgs = [];
  if (arquivo) msgs.push('Esta página foi aberta <b>direto do arquivo</b>: o navegador vai pedir o microfone toda hora e pode dar erro de voz.');
  if (!edge) msgs.push('Este navegador <b>não tem a voz da Francisca</b> (ela só existe no Microsoft Edge).');
  if (msgs.length) { av.innerHTML = msgs.join(' ') + ' Feche esta janela e abra pelo <b>abrir-marina.bat</b>, na pasta econcenter › docs › marina: ele abre no Edge, em http://localhost:8765.'; av.style.display = 'block'; }
  setTimeout(() => { try { const v = A.voz(); if (v && !/francisca/i.test(v.name) && edge) { av.innerHTML = 'A voz da Francisca ainda não carregou neste Edge. Confira se o Edge está atualizado e conectado à internet (as vozes naturais vêm da Microsoft).'; av.style.display = 'block'; } } catch (e) {} }, 2500);
})();
</script></body></html>"""
out = os.path.join(D, 'Marina-teste-de-voz.html')
open(out, 'w', encoding='utf-8').write(pagina)
print('ok', len(pagina))
