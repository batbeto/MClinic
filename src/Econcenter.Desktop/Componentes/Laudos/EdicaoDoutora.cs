using Econcenter.Dados.Marina;

namespace Econcenter.Desktop.Componentes.Laudos;

/// <summary>Qual botão da Doutora abriu a caixa de edição (Parte 05).</summary>
public enum ModoEdicao
{
    /// <summary>"+" numa linha: entra logo depois dela.</summary>
    IncluirDepois,
    /// <summary>"+" no cabeçalho da estrutura: entra no fim dela.</summary>
    IncluirNoFim,
    /// <summary>"✎" numa linha.</summary>
    Editar,
    /// <summary>"+ Estrutura" (depois desta) ou "+" do topo (no começo do laudo).</summary>
    Estrutura,
    ConclusaoAcrescentar,
    ConclusaoEditar,
}

/// <summary>O que a Doutora escolheu na caixa: uma linha (digitada ou frase do banco, com os campos) ou o nome de uma estrutura.</summary>
public sealed record EscolhaEdicao(LinhaNova? Nova, long? FraseId, string? NomeEstrutura);

/// <summary>"Marcar como revisada" / "desmarcar" numa estrutura (Parte 06).</summary>
public sealed record RevisaoEstrutura(Econcenter.Dados.Repositorios.EstruturaLaudoEdicao Estrutura, bool Revisada);
