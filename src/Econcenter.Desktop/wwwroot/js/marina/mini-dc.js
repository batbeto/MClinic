// CÓPIA de docs/marina/mini-dc.js para o app (Parte 07) — não editar aqui: mude em docs/marina e rode build_app.py.
// mini-dc.js — desenha fora do quadro do protótipo as MESMAS telas (.dc.html) do protótipo.
// Entende só o que as telas da Marina usam: {{caminho}}, <sc-if value>, <sc-for list as>,
// onClick / onChange / onKeyDown / onKeyUp / onBlur, value e checked. Atualiza só o que mudou
// (as animações e o campo em que a pessoa está digitando não reiniciam).
// Uso: const tela = MiniDC.montar(document.getElementById('app'), templateHtml, () => vals);  tela.desenhar();
// PROTÓTIPO — candidato à biblioteca central (aguarda aprovação).
const MiniDC = (() => {
  const EV = { onclick: 'click', onchange: 'input', onkeydown: 'keydown', onkeyup: 'keyup', onblur: 'focusout' };
  const PROP = { value: 1, checked: 1 };
  const ler = (esc, cam) => cam.trim().split('.').reduce((o, k) => (o == null ? undefined : o[k]), esc);
  const so = s => s.match(/^\s*\{\{([^}]*)\}\}\s*$/);
  const texto = (esc, s) => s.replace(/\{\{([^}]*)\}\}/g, (_, c) => { const v = ler(esc, c); return v == null || v === false ? '' : String(v); });
  const valor = (esc, s) => { const m = so(s); return m ? ler(esc, m[1]) : texto(esc, s); };

  // modelo + valores → árvore virtual
  function arvore(no, esc, saida) {
    for (const n of no.childNodes) {
      if (n.nodeType === 3) { saida.push({ t: texto(esc, n.nodeValue) }); continue; }
      if (n.nodeType !== 1) continue;
      const tag = n.localName;
      if (tag === 'sc-if') { if (valor(esc, n.getAttribute('value') || '')) arvore(n, esc, saida); continue; }
      if (tag === 'sc-for') { const lista = valor(esc, n.getAttribute('list') || '') || [], as = n.getAttribute('as') || 'item';
        lista.forEach((it, i) => arvore(n, { ...esc, [as]: it, [as + 'Index']: i }, saida)); continue; }
      const v = { tag, ns: n.namespaceURI, a: {}, e: {}, p: {}, c: [] };
      for (const at of n.attributes) {
        const nome = at.name, low = nome.toLowerCase();
        if (low.startsWith('hint-')) continue;
        if (EV[low]) { const f = valor(esc, at.value); if (typeof f === 'function') v.e[EV[low]] = f; continue; }
        const val = valor(esc, at.value);
        if (PROP[low] && (tag === 'input' || tag === 'textarea')) { v.p[low] = low === 'checked' ? !!val : (val == null ? '' : String(val)); continue; }
        if (val === false || val == null) continue;
        v.a[nome] = val === true ? '' : String(val);
      }
      if (tag === 'template') continue;
      arvore(n.content || n, esc, v.c);
      saida.push(v);
    }
    return saida;
  }

  function criar(v) {
    if (v.t !== undefined) return document.createTextNode(v.t);
    const el = v.ns && v.ns !== 'http://www.w3.org/1999/xhtml' ? document.createElementNS(v.ns, v.tag) : document.createElement(v.tag);
    el._h = {};
    for (const k in v.a) el.setAttribute(k, v.a[k]);
    for (const k in v.e) ligar(el, k, v.e[k]);
    for (const k in v.p) el[k] = v.p[k];
    for (const c of v.c) el.appendChild(criar(c));
    return el;
  }
  function ligar(el, tipo, f) {
    if (!el._h) el._h = {};
    if (!(tipo in el._h)) el.addEventListener(tipo, ev => { const h = el._h[tipo]; if (h) h(ev); });
    el._h[tipo] = f;
  }
  function igualar(pai, velhos, novos) {
    const doms = Array.from(pai.childNodes);
    novos.forEach((nv, i) => {
      const vv = velhos[i], d = doms[i];
      if (!vv || !d) return pai.appendChild(criar(nv));
      if ((vv.t !== undefined) !== (nv.t !== undefined) || vv.tag !== nv.tag || vv.ns !== nv.ns) return pai.replaceChild(criar(nv), d);
      if (nv.t !== undefined) { if (vv.t !== nv.t) d.nodeValue = nv.t; return; }
      for (const k in vv.a) if (!(k in nv.a)) d.removeAttribute(k);
      for (const k in nv.a) if (vv.a[k] !== nv.a[k]) d.setAttribute(k, nv.a[k]);
      for (const k in vv.e) if (!(k in nv.e)) d._h[k] = null;
      for (const k in nv.e) ligar(d, k, nv.e[k]);
      for (const k in nv.p) if (d[k] !== nv.p[k]) d[k] = nv.p[k];
      igualar(d, vv.c, nv.c);
    });
    for (let i = doms.length - 1; i >= novos.length; i--) if (doms[i]) pai.removeChild(doms[i]);
  }
  function montar(raiz, html, valores) {
    const tpl = document.createElement('template'); tpl.innerHTML = html;
    let velha = [], agendado = false;
    raiz.textContent = '';
    const desenhar = () => { const nova = arvore(tpl.content, valores(), []); igualar(raiz, velha, nova); velha = nova; };
    return { desenhar, agendar: () => { if (!agendado) { agendado = true; requestAnimationFrame(() => { agendado = false; desenhar(); }); } } };
  }
  return { montar, arvore };
})();
if (typeof module !== 'undefined') module.exports = MiniDC;
