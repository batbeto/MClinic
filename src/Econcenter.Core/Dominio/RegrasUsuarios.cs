using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Econcenter.Core.Dominio;

/// <summary>Regras de acesso ajustáveis em Usuários → Segurança (tabela econ.configuracoes).</summary>
public sealed record PoliticaAcesso
{
    public int TentativasBloqueio { get; init; } = 5;
    public int BloqueioMinutos { get; init; } = 15;
    public int SenhaMinima { get; init; } = 8;
    /// <summary>0 = nunca pedir troca.</summary>
    public int TrocaSenhaDias { get; init; }
    public bool AvisarSessaoDupla { get; init; } = true;

    public const string ChaveTentativas = "seguranca.tentativas_bloqueio";
    public const string ChaveBloqueioMinutos = "seguranca.bloqueio_minutos";
    public const string ChaveSenhaMinima = "seguranca.senha_minima";
    public const string ChaveTrocaDias = "seguranca.troca_senha_dias";
    public const string ChaveAvisarDupla = "seguranca.avisar_sessao_dupla";

    public static readonly int[] OpcoesTentativas = [3, 5, 10];
    public static readonly int[] OpcoesSenhaMinima = [8, 10, 12];
    public static readonly int[] OpcoesTrocaDias = [0, 90, 180];

    public static PoliticaAcesso De(IReadOnlyDictionary<string, string?> cfg)
    {
        int I(string k, int padrao, int min, int max) =>
            cfg.TryGetValue(k, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max ? n : padrao;
        bool B(string k, bool padrao) => cfg.TryGetValue(k, out var v) && bool.TryParse(v, out var b) ? b : padrao;
        return new()
        {
            TentativasBloqueio = I(ChaveTentativas, 5, 1, 50),
            BloqueioMinutos = I(ChaveBloqueioMinutos, 15, 1, 1440),
            SenhaMinima = I(ChaveSenhaMinima, 8, 4, 64),
            TrocaSenhaDias = I(ChaveTrocaDias, 0, 0, 3650),
            AvisarSessaoDupla = B(ChaveAvisarDupla, true),
        };
    }

    public IReadOnlyDictionary<string, string> ParaGravar() => new Dictionary<string, string>
    {
        [ChaveTentativas] = TentativasBloqueio.ToString(CultureInfo.InvariantCulture),
        [ChaveBloqueioMinutos] = BloqueioMinutos.ToString(CultureInfo.InvariantCulture),
        [ChaveSenhaMinima] = SenhaMinima.ToString(CultureInfo.InvariantCulture),
        [ChaveTrocaDias] = TrocaSenhaDias.ToString(CultureInfo.InvariantCulture),
        [ChaveAvisarDupla] = AvisarSessaoDupla ? "true" : "false",
    };

    /// <summary>A senha passou do prazo de troca?</summary>
    public bool SenhaVencida(DateTimeOffset? alteradaEm, DateTimeOffset agora) =>
        TrocaSenhaDias > 0 && (alteradaEm is null || alteradaEm.Value.AddDays(TrocaSenhaDias) <= agora);
}

public static partial class RegrasUsuarios
{
    public const long AdministradorPrincipalId = 0;

    public static string? ValidarSenha(string? senha, int minimo)
    {
        if (string.IsNullOrEmpty(senha)) return "Digite a senha.";
        if (senha.Length < minimo) return $"A senha precisa ter pelo menos {minimo} caracteres.";
        if (senha.Trim().Length == 0) return "A senha não pode ser só espaços.";
        return null;
    }

    /// <summary>Usuário para entrar: letras minúsculas, números, ponto, hífen ou sublinhado.</summary>
    public static string? ValidarLogin(string? login)
    {
        var l = login?.Trim() ?? "";
        if (l.Length == 0) return "Preencha o usuário para entrar.";
        if (l.Length is < 3 or > 40) return "O usuário precisa ter de 3 a 40 caracteres.";
        if (!RegexLogin().IsMatch(l)) return "Use só letras sem acento, números, ponto ou hífen (ex.: ana.recepcao).";
        return null;
    }

    public static string NormalizarLogin(string login) => login.Trim().ToLowerInvariant();

    /// <summary>Senha provisória fácil de ditar (sem 0/O, 1/l), mostrada uma única vez ao administrador.</summary>
    public static string GerarSenhaProvisoria(int tamanho = 10)
    {
        const string chars = "abcdefghjkmnpqrstuvwxyz23456789";
        return RandomNumberGenerator.GetString(chars, tamanho);
    }

    /// <summary>Pode desativar este usuário? Se não puder, <paramref name="motivo"/> diz o porquê.</summary>
    public static bool PodeDesativar(long usuarioId, long perfilId, long usuarioLogadoId, int administradoresAtivos, out string motivo)
    {
        motivo = "";
        if (usuarioId == AdministradorPrincipalId) motivo = "O administrador principal não pode ser desativado.";
        else if (usuarioId == usuarioLogadoId) motivo = "Você não pode desativar o seu próprio usuário.";
        else if (perfilId == Permissoes.PerfilAdministradorId && administradoresAtivos <= 1)
            motivo = "É preciso ter pelo menos um administrador ativo.";
        return motivo.Length == 0;
    }

    /// <summary>Pode trocar o perfil deste usuário para <paramref name="novoPerfilId"/>?</summary>
    public static bool PodeTrocarPerfil(long usuarioId, long perfilAtual, long novoPerfilId, int administradoresAtivos, out string motivo)
    {
        motivo = "";
        if (perfilAtual == novoPerfilId) return true;
        if (usuarioId == AdministradorPrincipalId) motivo = "O administrador principal continua com o perfil Administrador.";
        else if (perfilAtual == Permissoes.PerfilAdministradorId && administradoresAtivos <= 1)
            motivo = "É preciso ter pelo menos um administrador ativo.";
        return motivo.Length == 0;
    }

    /// <summary>
    /// Caixa de permissão travada na tela: o perfil fixo (Administrador) sempre pode tudo,
    /// e "Usuários e perfis" fica só com o Administrador.
    /// </summary>
    public static bool PermissaoTravada(string chave, bool perfilFixo) => perfilFixo || chave == Permissoes.CfgUsuarios;

    /// <summary>Remove o que nenhum perfil comum pode ter, antes de gravar.</summary>
    public static IReadOnlySet<string> Sanear(IEnumerable<string> marcadas, bool perfilFixo) =>
        perfilFixo
            ? Permissoes.Todas.ToHashSet()
            : marcadas.Where(k => Permissoes.Todas.Contains(k) && k != Permissoes.CfgUsuarios).ToHashSet();

    [GeneratedRegex("^[a-z0-9._-]+$")]
    private static partial Regex RegexLogin();
}
