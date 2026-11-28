namespace Econcenter.Core.Dominio;

/// <summary>Quem construiu o sistema (aparece no login e no rodapé do menu). Dados do CCMEI; o CPF não é mostrado.</summary>
public static class Desenvolvedor
{
    public const string Nome = "Adalberto Maia da Silva";
    public const string Cnpj = "65.479.772/0001-01";
    public const string Cidade = "Caicó/RN";

    public static string Credito => $"Desenvolvido por {Nome} · CNPJ {Cnpj} · {Cidade}";
}
