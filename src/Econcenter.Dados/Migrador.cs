using System.Reflection;
using System.Text.RegularExpressions;
using Npgsql;

namespace Econcenter.Dados;

/// <summary>
/// Aplica os scripts database/migrations/V###__*.sql (embutidos nesta DLL) na ordem,
/// cada um numa transação. Usado SOMENTE pelo Implantador do Banco.
/// Nunca apaga dados: atualizar a estrutura preserva tudo.
/// </summary>
public static partial class Migrador
{
    public sealed record Migracao(int Versao, string Nome, string Sql);

    public static IReadOnlyList<Migracao> Disponiveis()
    {
        var asm = typeof(Migrador).Assembly;
        return asm.GetManifestResourceNames()
            .Select(n => (n, m: RegexMigracao().Match(n)))
            .Where(x => x.m.Success)
            .Select(x => new Migracao(int.Parse(x.m.Groups[1].Value), x.m.Groups[2].Value, LerRecurso(asm, x.n)))
            .OrderBy(m => m.Versao)
            .ToList();
    }

    public static async Task<bool> PapelAppExisteAsync(NpgsqlConnection con, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand("SELECT 1 FROM pg_roles WHERE rolname = 'econcenter_app'", con);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>
    /// Versão da estrutura (0 = banco vazio). Em duas consultas: o PostgreSQL confere as tabelas citadas
    /// antes de executar, então um CASE com a tabela ainda inexistente falharia num banco novo.
    /// </summary>
    public static async Task<int> VersaoAtualAsync(NpgsqlConnection con, CancellationToken ct = default)
    {
        await using (var existe = new NpgsqlCommand("SELECT to_regclass('econ.versao_banco') IS NOT NULL", con))
            if (!(bool)(await existe.ExecuteScalarAsync(ct))!) return 0;
        await using var cmd = new NpgsqlCommand("SELECT coalesce(max(versao), 0) FROM econ.versao_banco", con);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>Aplica o que falta. Retorna as migrações aplicadas (para mostrar no assistente).</summary>
    public static async Task<IReadOnlyList<Migracao>> AtualizarAsync(
        NpgsqlConnection conDono, IProgress<string>? progresso = null, CancellationToken ct = default)
    {
        var atual = await VersaoAtualAsync(conDono, ct);
        var pendentes = Disponiveis().Where(m => m.Versao > atual).ToList();
        foreach (var m in pendentes)
        {
            progresso?.Report($"Aplicando V{m.Versao:D3} — {m.Nome.Replace('_', ' ')}…");
            await using var tx = await conDono.BeginTransactionAsync(ct);
            await using (var cmd = new NpgsqlCommand(m.Sql, conDono, tx) { CommandTimeout = 600 })
                await cmd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
        }
        return pendentes;
    }

    public const string LinhaSenha = "ALTER ROLE econcenter_app WITH PASSWORD :'senha_app' CONNECTION LIMIT 40;";

    /// <summary>
    /// Cria/atualiza os papéis econcenter_dono e econcenter_app e as permissões.
    /// senhaApp = null mantém a senha atual (modo Atualizar: os config.ini dos computadores continuam valendo).
    /// </summary>
    public static async Task AplicarPapeisAsync(NpgsqlConnection conSuper, string? senhaApp, CancellationToken ct = default)
    {
        var sql = LerRecurso(typeof(Migrador).Assembly, "Migracoes.papeis_e_permissoes.sql");
        if (!sql.Contains(LinhaSenha)) throw new InvalidOperationException("papeis_e_permissoes.sql fora do padrão esperado.");
        sql = sql.Replace(LinhaSenha, senhaApp is null
            ? "-- senha mantida"
            : LinhaSenha.Replace(":'senha_app'", LiteralSql(senhaApp)));
        await using var cmd = new NpgsqlCommand(sql, conSuper) { CommandTimeout = 120 };
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Literal SQL seguro (aspas duplicadas). Só para comandos que não aceitam parâmetro, como ALTER ROLE.</summary>
    public static string LiteralSql(string valor) => "'" + valor.Replace("'", "''") + "'";

    private static string LerRecurso(Assembly asm, string nome)
    {
        using var s = asm.GetManifestResourceStream(nome)
            ?? throw new InvalidOperationException($"Script {nome} não embutido na DLL.");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    [GeneratedRegex(@"^Migracoes\.V(\d{3})__(.+)\.sql$")]
    private static partial Regex RegexMigracao();
}
