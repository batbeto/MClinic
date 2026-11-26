namespace Econcenter.Core.Dominio;

/// <summary>
/// Regra do sistema que impediu a gravação. A mensagem já é para a tela:
/// curta, em português, dizendo o que fazer. Ex.: "Já existe um usuário com esse login."
/// </summary>
public sealed class RegraNegocioException(string mensagem) : Exception(mensagem);
