namespace Econcenter.Core.Dominio;

/// <summary>Um bloco contínuo de trabalho num dia da semana (0 = domingo, igual ao banco).</summary>
public sealed record BlocoHorario(int DiaSemana, TimeOnly Inicio, TimeOnly Fim);

/// <summary>Bloco já gravado no banco (para a trava otimista).</summary>
public sealed record BlocoGravado(long Id, int VersaoLinha, BlocoHorario Bloco);

/// <summary>
/// Como a tela "Horário de trabalho" mostra um dia: trabalha ou não, início, fim e um intervalo opcional.
/// Com intervalo, o dia vira dois blocos no banco (ex.: 08:00–12:00 e 13:00–17:00).
/// </summary>
public sealed record DiaTrabalho(int DiaSemana, bool Trabalha, TimeOnly Inicio, TimeOnly Fim,
                                 TimeOnly? PausaInicio = null, TimeOnly? PausaFim = null)
{
    public bool TemPausa => PausaInicio is not null && PausaFim is not null;

    public IReadOnlyList<BlocoHorario> Blocos()
    {
        if (!Trabalha) return [];
        return TemPausa
            ? [new(DiaSemana, Inicio, PausaInicio!.Value), new(DiaSemana, PausaFim!.Value, Fim)]
            : [new(DiaSemana, Inicio, Fim)];
    }

    /// <summary>Mensagem para a tela, ou null se estiver tudo certo.</summary>
    public string? Validar()
    {
        if (!Trabalha) return null;
        var nome = GradeSemanal.NomeDia(DiaSemana);
        if (Fim <= Inicio) return $"{nome}: o fim precisa ser depois do início.";
        if (TemPausa && !(Inicio < PausaInicio && PausaInicio < PausaFim && PausaFim < Fim))
            return $"{nome}: o intervalo precisa ficar dentro do expediente.";
        return null;
    }
}

public sealed record PlanoHorario(
    IReadOnlyList<(BlocoGravado Atual, BlocoHorario Novo)> Atualizar,
    IReadOnlyList<BlocoGravado> Desativar,
    IReadOnlyList<BlocoHorario> Inserir)
{
    public bool Vazio => Atualizar.Count == 0 && Desativar.Count == 0 && Inserir.Count == 0;
}

public sealed record OpcaoPausa(string Rotulo, TimeOnly? Inicio, TimeOnly? Fim);

public static class GradeSemanal
{
    /// <summary>Ordem da tela, como no protótipo: segunda a domingo.</summary>
    public static readonly int[] OrdemTela = [1, 2, 3, 4, 5, 6, 0];

    private static readonly string[] Nomes = ["Domingo", "Segunda", "Terça", "Quarta", "Quinta", "Sexta", "Sábado"];
    private static readonly string[] Curtos = ["Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb"];

    public static string NomeDia(int diaSemana) => Nomes[diaSemana];
    public static string NomeCurto(int diaSemana) => Curtos[diaSemana];

    public static readonly TimeOnly PrimeiraHora = new(7, 0);
    public static readonly TimeOnly UltimaHora = new(20, 0);

    /// <summary>Horários oferecidos nos seletores (de 30 em 30 minutos, 07:00 a 20:00).</summary>
    public static IReadOnlyList<TimeOnly> HorariosDisponiveis()
    {
        var r = new List<TimeOnly>();
        for (var t = PrimeiraHora; t <= UltimaHora; t = t.AddMinutes(30))
        {
            r.Add(t);
            if (t == UltimaHora) break;
        }
        return r;
    }

    public static IReadOnlyList<OpcaoPausa> OpcoesPausa(DiaTrabalho? atual = null)
    {
        var r = new List<OpcaoPausa>
        {
            new("sem intervalo", null, null),
            new("12:00 às 13:00", new(12, 0), new(13, 0)),
            new("12:30 às 13:30", new(12, 30), new(13, 30)),
        };
        if (atual is { TemPausa: true } && !r.Any(o => o.Inicio == atual.PausaInicio && o.Fim == atual.PausaFim))
            r.Add(new($"{atual.PausaInicio:HH\\:mm} às {atual.PausaFim:HH\\:mm}", atual.PausaInicio, atual.PausaFim));
        return r;
    }

    /// <summary>Monta os 7 dias da tela a partir dos blocos ativos do banco.</summary>
    public static IReadOnlyList<DiaTrabalho> DeBlocos(IEnumerable<BlocoHorario> blocos)
    {
        var porDia = blocos.GroupBy(b => b.DiaSemana).ToDictionary(g => g.Key, g => g.OrderBy(b => b.Inicio).ToList());
        return OrdemTela.Select(d =>
        {
            if (!porDia.TryGetValue(d, out var lista) || lista.Count == 0)
                return new DiaTrabalho(d, false, new(8, 0), new(12, 0));
            var primeiro = lista[0];
            var ultimo = lista[^1];
            return lista.Count == 1
                ? new DiaTrabalho(d, true, primeiro.Inicio, primeiro.Fim)
                : new DiaTrabalho(d, true, primeiro.Inicio, ultimo.Fim, primeiro.Fim, lista[1].Inicio);
        }).ToList();
    }

    /// <summary>Botão "Seg a sex, 8h às 17h" (com intervalo do almoço).</summary>
    public static IReadOnlyList<DiaTrabalho> PresetComercial(IReadOnlyList<DiaTrabalho> atual) =>
        atual.Select(d => d.DiaSemana is >= 1 and <= 5
            ? new DiaTrabalho(d.DiaSemana, true, new(8, 0), new(17, 0), new(12, 0), new(13, 0))
            : d with { Trabalha = false }).ToList();

    /// <summary>Botão "Copiar segunda para dias úteis".</summary>
    public static IReadOnlyList<DiaTrabalho> CopiarSegunda(IReadOnlyList<DiaTrabalho> atual)
    {
        var seg = atual.First(d => d.DiaSemana == 1);
        return atual.Select(d => d.DiaSemana is >= 2 and <= 5 ? seg with { DiaSemana = d.DiaSemana } : d).ToList();
    }

    /// <summary>Primeira mensagem de erro da semana, ou null.</summary>
    public static string? Validar(IEnumerable<DiaTrabalho> semana) =>
        semana.Select(d => d.Validar()).FirstOrDefault(m => m is not null);

    /// <summary>
    /// O que gravar para a semana ficar como na tela, sem apagar nada:
    /// reaproveita as linhas do mesmo dia (UPDATE), desativa as que sobram e insere as que faltam.
    /// </summary>
    public static PlanoHorario Planejar(IEnumerable<BlocoGravado> existentes, IEnumerable<DiaTrabalho> desejado)
    {
        var atualizar = new List<(BlocoGravado, BlocoHorario)>();
        var desativar = new List<BlocoGravado>();
        var inserir = new List<BlocoHorario>();
        var porDia = existentes.GroupBy(e => e.Bloco.DiaSemana)
                               .ToDictionary(g => g.Key, g => g.OrderBy(e => e.Bloco.Inicio).ToList());

        foreach (var dia in desejado)
        {
            var novos = dia.Blocos();
            var atuais = porDia.GetValueOrDefault(dia.DiaSemana) ?? [];
            for (var i = 0; i < Math.Max(novos.Count, atuais.Count); i++)
            {
                if (i < novos.Count && i < atuais.Count)
                {
                    if (atuais[i].Bloco != novos[i]) atualizar.Add((atuais[i], novos[i]));
                }
                else if (i < atuais.Count) desativar.Add(atuais[i]);
                else inserir.Add(novos[i]);
            }
        }
        return new(atualizar, desativar, inserir);
    }

    /// <summary>Segunda-feira da semana de <paramref name="data"/> (a grade mostra a semana atual).</summary>
    public static DateOnly SegundaDaSemana(DateOnly data) =>
        data.AddDays(-(((int)data.DayOfWeek + 6) % 7));
}

/// <summary>Tipos de exceção da agenda (tela "Exceções e urgências").</summary>
public static class TiposExcecao
{
    public const string Urgencia = "urgencia";
    public const string DiaExtra = "horario_extra";
    public const string Fechado = "fechado";

    public static readonly (string Valor, string Rotulo)[] Todos =
    [
        (Urgencia, "Urgência / plantão"),
        (DiaExtra, "Dia extra"),
        (Fechado, "Fechado"),
    ];

    public static string Rotulo(string valor) => Todos.FirstOrDefault(t => t.Valor == valor).Rotulo ?? valor;

    public static string? Validar(string tipo, DateOnly? data, TimeOnly? inicio, TimeOnly? fim)
    {
        if (data is null) return "Escolha a data.";
        if (Todos.All(t => t.Valor != tipo)) return "Escolha o tipo.";
        if (tipo != Fechado && (inicio is null || fim is null || fim <= inicio))
            return "O horário \"Até\" precisa ser depois do \"Das\".";
        return null;
    }
}
