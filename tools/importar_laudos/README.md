# Importar os modelos de laudo da médica

Gera a migração `V005__modelos_da_medica.sql` a partir dos arquivos Word da médica
(pastas **Palavras-Chave**, **CONCLUSÃO** e **LAUDOS NORMAIS**).

1. Converta os `.doc`/`.docx` para `.txt` (UTF-8) com o LibreOffice, mantendo as pastas:
   ```powershell
   soffice --headless --convert-to "txt:Text (encoded):UTF8" --outdir <pasta_txt>\Palavras-Chave <pasta_word>\Palavras-Chave\*.doc*
   ```
   (repita para `CONCLUSÃO` e `LAUDOS NORMAIS`; a pasta dos laudos normais deve se chamar `LAUDOS_NORMAIS`).
2. Gere o SQL:
   ```powershell
   python gerar_v005.py <pasta_txt> <saida.sql>
   ```
3. `parse.py` é o leitor usado pelo gerador (campos `$`/`#` viram `{c1}`, `{c2}`…; "a/b/c" marca a linha para revisar).

A V005 já aplicada **não se edita**: para mudar os modelos depois, gere o SQL e transforme o
que mudou numa migração nova (V00N).
