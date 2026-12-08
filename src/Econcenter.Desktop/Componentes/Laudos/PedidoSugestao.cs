using Econcenter.Dados.Marina;

namespace Econcenter.Desktop.Componentes.Laudos;

/// <summary>O que a Doutora fez num cartão amarelo da Marina (ou na faixa, quando <see cref="Cartao"/> é null = todas).</summary>
public enum AcaoSugestao { Confirmar, ConfirmarEEnsinar, Rejeitar, Editar }

public sealed record PedidoSugestao(CartaoSugestao? Cartao, AcaoSugestao Acao, string? Texto = null);
