using Econcenter.Core;
using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Desktop.Servicos;
using Microsoft.AspNetCore.Components;

namespace Econcenter.Desktop.Componentes.Base;

public enum TipoAviso { Ok, Erro, Alerta }

/// <summary>Mensagem no topo da tela, com "Desfazer" opcional.</summary>
public sealed record AvisoTela(string Texto, TipoAviso Tipo = TipoAviso.Ok, Func<Task>? Desfazer = null);

/// <summary>
/// Base das telas: trata do mesmo jeito em todo lugar os erros de regra,
/// o conflito de edição entre computadores e a queda do servidor.
/// </summary>
public abstract class PaginaBase : ComponentBase
{
    public const string MensagemConflito = "Este cadastro foi alterado em outro computador. Os dados foram recarregados; confira e faça a mudança de novo.";

    [Inject] protected Sessao Sessao { get; set; } = default!;

    protected AvisoTela? Aviso { get; set; }
    protected bool Ocupado { get; private set; }

    protected BancoEconcenter Banco => Sessao.Banco ?? throw new InvalidOperationException("Sem conexão.");
    protected UsuarioLogado Usuario => Sessao.Usuario!;

    /// <summary>Recarrega os dados da tela (chamado também depois de um conflito de edição).</summary>
    protected abstract Task CarregarAsync();

    protected override async Task OnInitializedAsync()
    {
        await Sessao.AtualizarPermissoesAsync();
        await Executar(CarregarAsync);
    }

    /// <summary>Roda a ação; em caso de erro mostra a mensagem certa. Retorna true se deu certo.</summary>
    protected async Task<bool> Executar(Func<Task> acao, string? sucesso = null, Func<Task>? desfazer = null)
    {
        if (Ocupado) return false;
        Ocupado = true;
        try
        {
            await acao();
            if (sucesso is not null) Aviso = new(sucesso, TipoAviso.Ok, desfazer);
            return true;
        }
        catch (RegraNegocioException ex)
        {
            Aviso = new(ex.Message, TipoAviso.Alerta);
        }
        catch (ConflitoEdicaoException)
        {
            Aviso = new(MensagemConflito, TipoAviso.Alerta);
            try { await CarregarAsync(); } catch (Exception ex) when (Sessao.EhFalhaConexao(ex)) { }
        }
        catch (Exception ex) when (Sessao.EhFalhaConexao(ex))
        {
            Aviso = new(ResultadoTeste.MensagemSimples, TipoAviso.Erro);
        }
        finally
        {
            Ocupado = false;
            StateHasChanged();
        }
        return false;
    }

    protected Task DesfazerAsync()
    {
        var d = Aviso?.Desfazer;
        Aviso = null;
        return d is null ? Task.CompletedTask : Executar(d, "Desfeito.");
    }

    protected static string Data(DateTime? utc) => utc is null ? "ainda não entrou" : Quando(utc.Value);

    /// <summary>"hoje 08:02", "ontem 17:40" ou "24/11 09:15".</summary>
    protected static string Quando(DateTime utc)
    {
        var l = utc.Kind == DateTimeKind.Utc ? utc.ToLocalTime() : utc;
        var dias = (DateTime.Today - l.Date).Days;
        return dias switch { 0 => $"hoje {l:HH:mm}", 1 => $"ontem {l:HH:mm}", _ => l.ToString("dd/MM/yyyy HH:mm") };
    }
}
