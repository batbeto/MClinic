using Npgsql;

namespace Econcenter.Dados.Repositorios;

/// <summary>Atalhos para comandos parametrizados (nunca concatenar valores no SQL).</summary>
internal static class Sql
{
    public static NpgsqlCommand Cmd(NpgsqlConnection con, string sql, params (string Nome, object? Valor)[] p) =>
        Cmd(con, null, sql, p);

    public static NpgsqlCommand Cmd(NpgsqlConnection con, NpgsqlTransaction? tx, string sql, params (string Nome, object? Valor)[] p)
    {
        var c = new NpgsqlCommand(sql, con, tx);
        foreach (var (nome, valor) in p)
        {
            if (valor is NpgsqlParameter par)   // parâmetro já tipado (ex.: jsonb)
            {
                par.ParameterName = nome;
                c.Parameters.Add(par);
            }
            else c.Parameters.AddWithValue(nome, valor ?? DBNull.Value);
        }
        return c;
    }

    public static async Task<int> ExecAsync(NpgsqlConnection con, NpgsqlTransaction? tx, string sql, CancellationToken ct,
                                            params (string, object?)[] p)
    {
        await using var c = Cmd(con, tx, sql, p);
        return await c.ExecuteNonQueryAsync(ct);
    }

    public static async Task<T?> ScalarAsync<T>(NpgsqlConnection con, NpgsqlTransaction? tx, string sql, CancellationToken ct,
                                                params (string, object?)[] p)
    {
        await using var c = Cmd(con, tx, sql, p);
        var r = await c.ExecuteScalarAsync(ct);
        return r is null or DBNull ? default : (T)Convert.ChangeType(r, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
    }

    /// <summary>Texto vazio vira NULL no banco.</summary>
    public static object? Nulo(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    public static bool EhUnico(PostgresException ex) => ex.SqlState == PostgresErrorCodes.UniqueViolation;
}

/// <summary>Leitura de colunas que podem ser NULL.</summary>
public static class Leitor
{
    public static string? Texto(this NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    public static DateTime? DataHora(this NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDateTime(i);
    public static TimeOnly? Hora(this NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetFieldValue<TimeOnly>(i);
}

/// <summary>Desativar / Ativar (o "excluir" do sistema). Só tabelas de cadastro conhecidas.</summary>
public static class Linhas
{
    private static readonly HashSet<string> Permitidas =
    [
        "usuarios", "perfis", "exames", "exame_estruturas", "excecoes_agenda", "horarios_trabalho",
        "pacientes", "medicos", "convenios", "estacoes",
        "estruturas", "estrutura_frases", "estrutura_frase_vinculos", "conclusoes_modelo", "exame_modelos", "modelo_linhas", "despesas",
        "formas_pagamento", "atendimento_pagamentos",
    ];

    /// <summary>Retorna a nova versao_linha. Lança <see cref="ConflitoEdicaoException"/> se outro computador mexeu antes.</summary>
    public static async Task<int> AlternarAtivoAsync(BancoEconcenter banco, string tabela, long id, int versao, bool ativo,
                                                     CancellationToken ct = default)
    {
        if (!Permitidas.Contains(tabela)) throw new ArgumentException($"Tabela {tabela} não pode ser desativada por aqui.");
        await using var con = await banco.AbrirAsync(ct);
        // Nome da tabela vem da lista fixa acima, nunca da tela.
        var nova = await Sql.ScalarAsync<int?>(con, null,
            $"UPDATE econ.{tabela} SET ativo = @a WHERE id = @id AND versao_linha = @v RETURNING versao_linha", ct,
            ("a", ativo), ("id", id), ("v", versao));
        return nova ?? throw new ConflitoEdicaoException(tabela, id);
    }
}
