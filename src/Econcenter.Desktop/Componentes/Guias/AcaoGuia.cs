using Econcenter.Dados.Repositorios;

namespace Econcenter.Desktop.Componentes.Guias;

/// <summary>
/// Ação escolhida numa guia. Tipo: senha, realizada, lote, tirar, paga, glosa, recurso.
/// Texto = senha / motivo da glosa / justificativa do recurso; Valor = valor glosado.
/// </summary>
public sealed class AcaoGuia(GuiaLista guia, string tipo)
{
    public GuiaLista Guia { get; } = guia;
    public string Tipo { get; } = tipo;
    public string? Texto { get; set; }
    public string? Valor { get; set; }
}
