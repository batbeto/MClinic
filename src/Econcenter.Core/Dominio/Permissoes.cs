namespace Econcenter.Core.Dominio;

/// <summary>
/// Chaves de permissão. Iguais à tabela econ.permissoes (V002).
/// O perfil Administrador (id 0) é fixo e tem todas.
/// Só quem tem CfgUsuarios gerencia usuários — na prática, só o Administrador.
/// </summary>
public static class Permissoes
{
    // Agenda
    public const string AgVer = "ag_ver";
    public const string AgMarcar = "ag_marcar";
    public const string AgRemover = "ag_remover";
    public const string AgUrgencia = "ag_urg";
    // Pacientes
    public const string PacVer = "pac_ver";
    public const string PacCadastrar = "pac_cad";
    public const string PacDesativar = "pac_desat";
    // Laudos
    public const string LdPreencher = "ld_preencher";
    public const string LdAssinar = "ld_assinar";
    public const string LdEnviar = "ld_enviar";
    public const string LdRetificar = "ld_retificar";
    // Cadastros
    public const string ExCadastro = "ex_cad";
    public const string MedCadastro = "med_cad";
    // Financeiro
    public const string FinCaixa = "fin_caixa";
    public const string FinVer = "fin_ver";
    public const string FinDespesas = "fin_desp";
    // Convênios
    public const string CvGuias = "cv_guias";
    public const string CvFaturamento = "cv_fat";
    public const string CvCadastro = "cv_cad";
    // Configurações
    public const string CfgClinica = "cfg_clinica";
    public const string CfgHorario = "cfg_horario";
    public const string CfgSensiveis = "cfg_sens";
    public const string CfgAssinatura = "cfg_ass";
    public const string CfgUsuarios = "cfg_users";
    /// <summary>Configurações › Formas de pagamento (V007; só Administrador por padrão).</summary>
    public const string CfgPagamentos = "cfg_pagto";
    /// <summary>Painel de atendimento do WhatsApp (V010; Administrador e Recepção).</summary>
    public const string WaAtender = "wa_atender";
    /// <summary>Usar a Marina (voz) no PC e no celular (V013; Administrador e Médica).</summary>
    public const string MarinaUsar = "marina_usar";

    public const long PerfilAdministradorId = 0;

    /// <summary>
    /// As 27 chaves em uso, na ordem da tabela econ.permissoes. "fin_nf" ficou inativa na V004:
    /// a nota fiscal é emitida manualmente, fora do sistema.
    /// </summary>
    public static readonly IReadOnlyList<string> Todas =
    [
        AgVer, AgMarcar, AgRemover, AgUrgencia,
        PacVer, PacCadastrar, PacDesativar,
        LdPreencher, LdAssinar, LdEnviar, LdRetificar,
        ExCadastro, MedCadastro,
        FinCaixa, FinVer, FinDespesas,
        CvGuias, CvFaturamento, CvCadastro,
        CfgClinica, CfgHorario, CfgSensiveis, CfgAssinatura, CfgUsuarios, CfgPagamentos,
        WaAtender, MarinaUsar,
    ];

    /// <summary>Grupos com chave sensível ganham o selo "sensível" na tela de perfis.</summary>
    public static readonly IReadOnlySet<string> Sensiveis = new HashSet<string> { CfgSensiveis, CfgAssinatura, CfgUsuarios };

    /// <summary>Vê o menu Configurações se puder ao menos uma das abas.</summary>
    public static bool VeConfiguracoes(UsuarioLogado u) =>
        u.EhAdministrador || u.Pode(CfgClinica) || u.Pode(CfgHorario) || u.Pode(CfgPagamentos);

    /// <summary>Menu Convênios: guias, faturamento ou cadastro.</summary>
    public static bool VeConvenios(UsuarioLogado u) => u.Pode(CvGuias) || u.Pode(CvFaturamento) || u.Pode(CvCadastro);

    /// <summary>Menu Financeiro: caixa, relatório ou despesas.</summary>
    public static bool VeFinanceiro(UsuarioLogado u) => u.Pode(FinCaixa) || u.Pode(FinVer) || u.Pode(FinDespesas);
}

/// <summary>Usuário logado nesta estação.</summary>
public sealed record UsuarioLogado(long Id, string Codigo, string Nome, long PerfilId, string PerfilNome,
                                   IReadOnlySet<string> Permissoes, string Estacao)
{
    public bool EhAdministrador => PerfilId == Dominio.Permissoes.PerfilAdministradorId;
    public bool Pode(string permissao) => EhAdministrador || Permissoes.Contains(permissao);
}
