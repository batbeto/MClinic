namespace Econcenter.Core;

/// <summary>Códigos mostrados em "▸ Mais informações" na tela de login.</summary>
public static class ErrosConexaoCodigos
{
    public const string ConfigAusente  = "ERRO-CFG-01";
    public const string ConfigInvalido = "ERRO-CFG-02";
    public const string RedeNome       = "ERRO-REDE-01";
    public const string PortaRecusada  = "ERRO-BD-02";
    public const string Autenticacao   = "ERRO-BD-03";
    public const string BancoAusente   = "ERRO-BD-04";
    public const string VersaoBanco    = "ERRO-BD-05";
    public const string Desconhecido   = "ERRO-BD-99";

    /// <summary>Como resolver, em linguagem simples (mesmos textos do protótipo aprovado).</summary>
    public static string ComoResolver(string codigo) => codigo switch
    {
        ConfigAusente  => "Rode o Instalador do Cliente de novo neste computador ou peça ao administrador uma cópia do config.ini.",
        ConfigInvalido => "O config.ini está com algum valor inválido. O administrador pode corrigir em Configurar conexão.",
        RedeNome       => "Confira se o computador principal está ligado e se este computador está na mesma rede (cabo ou Wi-Fi da clínica).",
        PortaRecusada  => "Confira se o serviço do PostgreSQL está ligado no SERVIDOR e se o firewall do Windows libera o banco.",
        Autenticacao   => "A senha do banco mudou. Gere um config.ini novo no Implantador do Banco e copie para este computador.",
        BancoAusente   => "Rode o Implantador do Banco no SERVIDOR para criar o banco.",
        VersaoBanco    => "Rode o Implantador do Banco no SERVIDOR e escolha \"Atualizar estrutura\". Os dados não são perdidos.",
        _              => "Anote o código e avise o administrador.",
    };
}

public enum EtapaTeste
{
    LerConfig = 1,
    EncontrarServidor = 2,
    AbrirPorta = 3,
    Autenticar = 4,
    VerificarVersao = 5,
}

public sealed record ResultadoEtapa(EtapaTeste Etapa, string Titulo, bool Ok, string? Codigo = null, string? Detalhe = null)
{
    public string? ComoResolver => Codigo is null ? null : ErrosConexaoCodigos.ComoResolver(Codigo);
}

public sealed record ResultadoTeste(IReadOnlyList<ResultadoEtapa> Etapas)
{
    public bool Ok => Etapas.Count == 5 && Etapas.All(e => e.Ok);
    public ResultadoEtapa? Falha => Etapas.FirstOrDefault(e => !e.Ok);
    /// <summary>Mensagem que todo usuário vê. Detalhes só em "Mais informações".</summary>
    public const string MensagemSimples = "Não foi possível conectar ao servidor. Avise o administrador.";
}
