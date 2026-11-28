# Proposta aguardando aprovação — laudo estruturado, financeiro por período, despesas, sem nota fiscal e sem imagens

Testado em PostgreSQL 16 por cima de V001–V003 (as do PC), inclusive como `econcenter_app`.

- `V004__laudo_estruturado_financeiro.sql` — estrutura: modelos por exame, catálogo de estruturas,
  biblioteca de frases (palavras-chave) com vínculo da mesma frase a várias estruturas, linhas do modelo com campos ({c1}: número/texto/escolha),
  linhas do laudo (desligar só na impressão, considerações em qualquer posição), versões imutáveis
  do texto do laudo para comparação; financeiro (vw_receita_itens / por dia / por exame,
  funções receita_resumo e receita_por_exame com de/até); despesas com situação PAGO/EM ABERTO;
  fin_nf desativada; imagens e NFS-e desligadas em configuracoes. Nada é apagado.
- `V005__modelos_da_medica.sql` — gerado de LAUDOS.zip: 531 frases de 21 estruturas, 211 conclusões,
  43 modelos (17 exames + 10 exames novos com preço 0), 575 linhas (33 marcadas "revisar" por terem a/b/c).
- `gerar_v005.py` + `parse.py` — o importador (converter .doc/.docx para .txt com LibreOffice antes).

Depois da aprovação: mover V004/V005 para database/migrations, subir VersaoEsperada para 5,
REVOKE UPDATE ON econ.laudo_versoes no papeis_e_permissoes.sql, tirar a aba Imagens do app,
atualizar Permissoes.cs, skill econcenter-regras, ROADMAP e testes; compilar, testar, commit e push.
