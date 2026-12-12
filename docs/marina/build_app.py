# Gera, para o app (tela Laudos), o canto da Marina IGUAL ao do protótipo aprovado — Parte 07.
#   src/Econcenter.Desktop/wwwroot/js/marina/canto.js   modelo (WIDGET) e CSS (MZ_CSS) de build2.py
#   src/Econcenter.Desktop/wwwroot/js/marina/mini-dc.js cópia de docs/marina/mini-dc.js
# Rodar depois de mudar o canto no protótipo:  python docs/marina/build_app.py
# Só lê a parte de cima do build2.py (até o WIDGET): não regrava as telas do protótipo.
import json, os, sys
D = os.path.dirname(os.path.abspath(__file__))
SAIDA = sys.argv[1] if len(sys.argv) > 1 else os.path.join(D, '..', '..', 'src', 'Econcenter.Desktop', 'wwwroot', 'js', 'marina')
sys.path.insert(0, D)
fonte = open(os.path.join(D, 'build2.py'), encoding='utf-8').read()
parte = fonte[:fonte.index('\ndef prop_html')]
B = {'__file__': os.path.join(D, 'build2.py'), '__name__': 'build2_parte'}
exec(compile(parte, 'build2.py (parte de cima)', 'exec'), B)

css = B['MZ_CSS'].replace('<style>', '').replace('</style>', '').strip()
# no app o laudo já está na tela (Blazor): o "📋 Laudo" do canto fica escondido, como na página de teste
botao = '<button type="button" onClick="{{mzAbrirResumo}}"'
assert botao in B['WIDGET'], 'o botão 📋 Laudo mudou no build2.py'
html = B['WIDGET'].replace(botao, '<button type="button" hidden onClick="{{mzAbrirResumo}}"').strip()

js = ('// GERADO por docs/marina/build_app.py a partir do protótipo (build2.py: WIDGET e MZ_CSS) — não editar aqui.\n'
      '// O canto da Marina na tela Laudos: o mini-dc desenha este modelo com os valores do kit (tela.js).\n'
      'var EconMarinaCanto = ' + json.dumps({'css': css, 'html': html}, ensure_ascii=False).replace('</', '<\\/') + ';\n'
      "if (typeof module !== 'undefined' && module.exports) module.exports = EconMarinaCanto;\n")
os.makedirs(SAIDA, exist_ok=True)
open(os.path.join(SAIDA, 'canto.js'), 'w', encoding='utf-8', newline='\n').write(js)
mini = open(os.path.join(D, 'mini-dc.js'), encoding='utf-8').read().replace('\r\n', '\n')
open(os.path.join(SAIDA, 'mini-dc.js'), 'w', encoding='utf-8', newline='\n').write(
    '// CÓPIA de docs/marina/mini-dc.js para o app (Parte 07) — não editar aqui: mude em docs/marina e rode build_app.py.\n' + mini)
print('ok', SAIDA, len(js), 'bytes')
