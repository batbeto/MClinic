# Gera docs/marina/voz/lexico.json: as palavras dos laudos e da Marina → fonemas do Kokoro (pt-BR), com o espeak-ng.
# Só para quem desenvolve (precisa de: pip install kokoro-onnx). O app usa o json pronto; palavras que não estão aqui
# (nomes, palavras novas) passam pelas regras do português em voz.js.
# Rodar depois de mudar frases.json / modelos.json / conclusoes.json / kit.js / motor.js / a base de conhecimento:
#   python docs/marina/gerar_lexico_voz.py
import json, os, re
D = os.path.dirname(os.path.abspath(__file__)); R = os.path.normpath(os.path.join(D, '..', '..'))
fontes = [os.path.join(D, f) for f in ('frases.json', 'modelos.json', 'conclusoes.json', 'kit.js', 'motor.js')] + [os.path.join(R, 'database', 'conhecimento', 'base-conhecimento.json')]
texto = ''
for f in fontes:
    if os.path.exists(f):
        s = open(f, encoding='utf-8').read()
        texto += re.sub(r'\\u([0-9a-fA-F]{4})', lambda m: chr(int(m.group(1), 16)), s) + '\n'
extras = open(os.path.join(D, 'voz', 'palavras-extras.txt'), encoding='utf-8').read().split()
palavras = {w.lower() for w in re.findall(r"[A-Za-zÀ-ÖØ-öø-ÿ]+", texto)} | {w.lower() for w in extras}
palavras = sorted(w for w in palavras if len(w) > 1 and re.search(r'[aeiouáàâãéêíóôõú]', w))
import espeakng_loader
from phonemizer import phonemize
from phonemizer.backend.espeak.wrapper import EspeakWrapper
from kokoro_onnx.config import DEFAULT_VOCAB
EspeakWrapper.set_data_path(espeakng_loader.get_data_path()); EspeakWrapper.set_library(espeakng_loader.get_library_path())
fon = phonemize(palavras, language='pt-br', with_stress=True, preserve_punctuation=True, njobs=2)
lex = {w: ''.join(c for c in p.strip() if c in DEFAULT_VOCAB) for w, p in zip(palavras, fon)}
json.dump(lex, open(os.path.join(D, 'voz', 'lexico.json'), 'w', encoding='utf-8'), ensure_ascii=False, separators=(',', ':'), sort_keys=True)
print('ok', len(lex), 'palavras')
