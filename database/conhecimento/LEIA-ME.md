# Base de conhecimento dos laudos

`base-conhecimento.json` é o conhecimento da Dra. que o **Implantador do Banco** leva para o banco da clínica:
exames (nome, TUSS, duração, preparo, conclusão normal), estruturas, palavras-chave (frases com os campos),
vínculos estrutura × frase, modelos de laudo com as linhas e as conclusões prontas.

**Nunca entra:** pacientes, atendimentos, laudos, financeiro, preços, convênios, médicos, usuários, agenda ou
configurações da clínica. Isso a clínica cadastra no uso.

- Vai embutido na DLL `Econcenter.Dados` (recurso `Conhecimento.base-conhecimento.json`).
- Instalação nova: o Implantador carrega depois de criar as tabelas. Atualização: acrescenta só o que for novo.
- Nunca apaga e nunca muda o que já existe (compara pelo nome, sem acento, e pelo texto; modelo que já existe fica como está).

## Gerar de novo (depois de a Dra. ajustar modelos e palavras-chave no banco de desenvolvimento)

```
Econcenter.Implantador.exe --host localhost --banco econcenter_dev --exportar-conhecimento database\conhecimento\base-conhecimento.json
```

Confira o arquivo (só conhecimento, nada de paciente) e gere o Implantador de novo.

Outras opções do Implantador: `--conhecimento outro.json` (usa outro pacote) e `--sem-conhecimento sim` (não carrega).
