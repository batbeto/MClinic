namespace Biblioteca.Base.Dominio;

/// <summary>
/// Erro de regra de negócio: a mensagem já está pronta para o usuário final (curta, diz o que fazer).
/// Erros técnicos usam outras exceções e não vão crus para a tela.
/// </summary>
public class RegraNegocioException(string mensagem) : Exception(mensagem);
