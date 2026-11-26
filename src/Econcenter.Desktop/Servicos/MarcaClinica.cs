using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Desktop.Servicos;

/// <summary>
/// Nome, logo e cor do menu da clínica, usados no menu e no login.
/// Até a clínica configurar: "Nome da Clínica" e o quadrado tracejado "LOGO".
/// </summary>
public sealed class MarcaClinica(Sessao sessao)
{
    public string Nome { get; private set; } = DadosClinica.NomeGenerico;
    public string CorMenu { get; private set; } = DadosClinica.CorPadrao;
    public string? LogoDataUrl { get; private set; }

    public event Action? AoMudar;

    /// <summary>Carrega do banco; se não conectar, mantém a marca genérica.</summary>
    public async Task CarregarAsync()
    {
        if (!sessao.TentarPreparar() || sessao.Banco is null) return;
        try
        {
            var (d, logo) = await ClinicaRepositorio.ObterAsync(sessao.Banco);
            Aplicar(d, logo);
        }
        catch (Exception ex) when (Sessao.EhFalhaConexao(ex)) { }
    }

    public void Aplicar(DadosClinica d, LogoClinica? logo)
    {
        Nome = string.IsNullOrWhiteSpace(d.Nome) ? DadosClinica.NomeGenerico : d.Nome;
        CorMenu = Cores.HexValido(d.CorMenu) ? d.CorMenu : DadosClinica.CorPadrao;
        LogoDataUrl = logo?.DataUrl;
        AoMudar?.Invoke();
    }

    /// <summary>Só a cor (prévia na aba Aparência antes de salvar).</summary>
    public void PreverCor(string cor)
    {
        if (!Cores.HexValido(cor)) return;
        CorMenu = cor;
        AoMudar?.Invoke();
    }
}
