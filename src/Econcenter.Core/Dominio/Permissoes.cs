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
    public const string FinNotaFiscal = "fin_nf";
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

    public const long PerfilAdministradorId = 0;
}

/// <summary>Usuário logado nesta estação.</summary>
public sealed record UsuarioLogado(long Id, string Codigo, string Nome, long PerfilId, string PerfilNome,
                                   IReadOnlySet<string> Permissoes, string Estacao)
{
    public bool EhAdministrador => PerfilId == Dominio.Permissoes.PerfilAdministradorId;
    public bool Pode(string permissao) => EhAdministrador || Permissoes.Contains(permissao);
}
