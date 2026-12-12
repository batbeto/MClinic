# Gera a página do celular da Dra. (Parte 10) IGUAL à tela do celular do protótipo aprovado (Marina.dc.html):
#   src/Econcenter.Nuvem/Celular/celular.html   (embutida no serviço na nuvem, servida em /c)
# Leva tudo junto (uma página só, sem arquivo de fora): o modelo da tela (Celular.tpl.html montado pelo build2.py),
# motor.js e kit.js (os mesmos do PC), ponte.js e tela.js (do app), mini-dc.js e celular.js (cifra + correio),
# e a voz da Dora (Parte 08: voz/ort.wasm.min.js e voz.js; léxico, voz e glue copiados para Celular/voz/).
# android.js: microfone, voz e PDF do Android quando a página roda dentro do app (src/Econcenter.Celular); fora dele não faz nada.
# Rodar depois de mudar a tela do celular, o kit, a ponte ou o celular.js:  python docs/marina/build_celular_app.py
# Não regrava as telas do protótipo (o build2.py roda numa pasta temporária).
import json, os, re, sys, tempfile
D = os.path.dirname(os.path.abspath(__file__))
RAIZ = os.path.normpath(os.path.join(D, '..', '..'))
APP = os.path.join(RAIZ, 'src', 'Econcenter.Desktop', 'wwwroot', 'js', 'marina')
CEL = os.path.join(RAIZ, 'src', 'Econcenter.Nuvem', 'Celular')
SAIDA = sys.argv[1] if len(sys.argv) > 1 else os.path.join(CEL, 'celular.html')
rd = lambda f: open(f, encoding='utf-8').read().replace('\r\n', '\n')

fonte = rd(os.path.join(D, 'build2.py'))
linha = next(l for l in fonte.split('\n') if l.startswith('P = '))
with tempfile.TemporaryDirectory() as tmp:
    B = {'__file__': os.path.join(D, 'build2.py'), '__name__': 'build2_celular'}
    sys.path.insert(0, D)
    exec(compile(fonte.replace(linha, 'P = ' + repr(tmp)), 'build2.py', 'exec'), B)
cel = B['cel']

def entre(s, a, b):
    i = s.index(a) + len(a); return s[i:s.index(b, i)]
helmet = entre(cel, '<helmet>', '</helmet>')
modelo = entre(cel, '</helmet>', '</x-dc>').strip()
# o protótipo desenha um celular de 390×844; aqui é a tela inteira do aparelho
fixo = 'width: 390px; height: 844px; margin: 0 auto;'
assert modelo.count(fixo) == 1, 'a raiz da tela do celular mudou no Celular.tpl.html'
modelo = modelo.replace(fixo, 'width: 100%; max-width: 640px; height: 100vh; height: 100dvh; margin: 0 auto;')
modelo = modelo.replace('Olá, Dra. Creuzelina', 'Olá, Doutora')   # nada de nome fixo da cliente
css = ''.join(re.findall(r'<style>(.*?)</style>', helmet, re.S))
fontes = ''.join(re.findall(r'<link[^>]+>', helmet))

def js(caminho):
    s = rd(caminho)
    assert '</script' not in s.lower(), caminho
    return s

scripts = [js(os.path.join(D, 'motor.js')), js(os.path.join(D, 'kit.js')), js(os.path.join(APP, 'ponte.js')), js(os.path.join(APP, 'tela.js')),
           js(os.path.join(D, 'mini-dc.js')), js(os.path.join(D, 'voz', 'ort.wasm.min.js')), js(os.path.join(D, 'voz.js')), js(os.path.join(CEL, 'android.js')), js(os.path.join(CEL, 'celular.js'))]
# Parte 08: os arquivos pequenos da voz da Dora vão embutidos no serviço (o modelo e o motor ele baixa uma vez)
import shutil
os.makedirs(os.path.join(CEL, 'voz'), exist_ok=True)
for n in ('ort-wasm-simd-threaded.mjs', 'lexico.json', 'pf_dora.bin'):
    shutil.copyfile(os.path.join(D, 'voz', n), os.path.join(CEL, 'voz', n))
dados = json.dumps({'html': modelo, 'css': ''}, ensure_ascii=False).replace('</', '<\\/')
html = f'''<!doctype html>
<!-- GERADO por docs/marina/build_celular_app.py a partir do protótipo aprovado (Celular.tpl.html) — não editar aqui. -->
<html lang="pt-BR">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<meta name="robots" content="noindex">
<meta name="theme-color" content="#0F3B3A">
<title>Marina</title>
{fontes}
<style>{css}
html,body{{height:100%;overscroll-behavior:none}}
#cel-aviso{{position:fixed;left:8px;right:8px;top:8px;z-index:2147483600;background:#FFF8E1;color:#3D2E00;border:1px solid #E8C96A;border-radius:12px;padding:10px 12px;font:14px/1.4 Inter,system-ui,sans-serif;box-shadow:0 6px 20px rgba(0,0,0,.2);display:flex;gap:10px;align-items:center;flex-wrap:wrap}}
#cel-aviso[hidden]{{display:none}}
.cel-botao{{display:inline-block;padding:10px 14px;border-radius:10px;background:#0B6B6A;color:#fff;font-weight:700;text-decoration:none;min-height:24px}}
</style>
</head>
<body>
<div id="cel-aviso" role="status" hidden></div>
<div id="app"></div>
<script>
{chr(10).join(scripts)}
var EconCelularTela = {dados};
EconCelular.iniciar({{ MZ: MZ, MarinaAssistente: MarinaAssistente, EconMarinaPonte: EconMarinaPonte, EconMarinaTela: EconMarinaTela, MiniDC: MiniDC,
  modelo: EconCelularTela, el: document.getElementById('app'), avisoEl: document.getElementById('cel-aviso') }});
</script>
</body>
</html>
'''
os.makedirs(os.path.dirname(SAIDA), exist_ok=True)
open(SAIDA, 'w', encoding='utf-8', newline='\n').write(html)
print('ok', SAIDA, len(html), 'bytes')
