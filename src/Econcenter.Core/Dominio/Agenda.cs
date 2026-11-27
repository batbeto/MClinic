using System.Globalization;
using System.Text;

namespace Econcenter.Core.Dominio;

/// <summary>
/// Status do atendimento (coluna atendimentos.status, V007 — aprovado em 27/11/2026).
/// Confirmação (recepção, à mão): Agendado · Confirmado · Sem resposta · Cancelado.
/// Atendimento: Aguardando · Atendendo · Laudo · Finalizou — anda sozinho com o trabalho nos laudos (só para a frente).
/// </summary>
public static class StatusAtendimento
{
    public const string Agendado = "agendado";
    public const string Confirmado = "confirmado";
    public const string SemResposta = "sem_resposta";
    public const string Cancelado = "cancelado";
    public const string Aguardando = "aguardando";
    public const string Atendendo = "atendendo";
    public const string Laudo = "laudo";
    public const string Finalizado = "finalizado";
    /// <summary>Status antigo, ainda aceito pelo banco; não aparece no seletor.</summary>
    public const string Faltou = "faltou";

    /// <summary>Grupo "Confirmação" do seletor da Agenda.</summary>
    public static readonly (string Valor, string Rotulo)[] Confirmacao =
        [(Agendado, "Agendado"), (Confirmado, "Confirmado"), (SemResposta, "Sem resposta"), (Cancelado, "Cancelado")];

    /// <summary>Grupo "Atendimento" do seletor da Agenda (mesma ordem do fluxo do dia).</summary>
    public static readonly (string Valor, string Rotulo)[] Atendimento =
        [(Aguardando, "Aguardando"), (Atendendo, "Atendendo"), (Laudo, "Laudo"), (Finalizado, "Finalizou")];

    /// <summary>Todos os status que a recepção pode escolher à mão (Cancelado tem botão próprio, com Desfazer).</summary>
    public static readonly (string Valor, string Rotulo)[] Todos =
        [.. Confirmacao.Where(s => s.Valor != Cancelado), .. Atendimento];

    /// <summary>
    /// Status que aparecem na fila "A laudar hoje" da tela de Laudos. Finalizou sai da fila (fica na Agenda e no Início)
    /// e aparece só em "Finalizados hoje", para rever ou retificar.
    /// </summary>
    public static readonly string[] NaFilaDeLaudos = [Aguardando, Atendendo, Laudo];

    public static string Rotulo(string valor) => valor switch
    {
        Faltou => "Faltou",
        _ => Confirmacao.Concat(Atendimento).FirstOrDefault(t => t.Valor == valor).Rotulo ?? valor,
    };

    /// <summary>Classe do selo de status (mesmas cores do protótipo).</summary>
    public static string Classe(string valor) => valor switch
    {
        Agendado => "st-agendado",
        Confirmado => "st-confirmado",
        SemResposta => "st-sem-resposta",
        Aguardando => "st-aguardando",
        Atendendo => "st-atendendo",
        Laudo => "st-laudo",
        Finalizado => "st-finalizou",
        _ => "st-cinza",
    };

    /// <summary>Posição no fluxo do dia (igual a econ.ordem_status): o avanço automático nunca volta.</summary>
    public static int Ordem(string valor) => valor switch
    {
        Aguardando => 1,
        Atendendo => 2,
        Laudo => 3,
        Finalizado => 4,
        _ => 0,
    };

    /// <summary>Só avança: Aguardando → Atendendo → Laudo → Finalizou (cancelado/faltou não andam).</summary>
    public static bool PodeAvancar(string atual, string novo) =>
        atual is not (Cancelado or Faltou) && Ordem(novo) > Ordem(atual);

    /// <summary>A pessoa já chegou (está no fluxo do atendimento).</summary>
    public static bool Realizado(string valor) => Ordem(valor) > 0;

    /// <summary>Convênio não tem "Registrar pagamento": é cobrado depois.</summary>
    public static bool PodeRegistrarPagamento(string formaPagamento, string status) =>
        formaPagamento == "particular" && status is not (Cancelado or Faltou);
}

/// <summary>Pago total, parcial (falta) ou a mais, comparando o que foi pago com o valor dos exames.</summary>
public sealed record SituacaoPagamento(string Rotulo, string Classe, decimal Falta)
{
    public bool Parcial => Falta > 0;

    public static SituacaoPagamento De(decimal total, decimal pago)
    {
        if (pago <= 0) return new("Não pago", "pago-pendente", total);
        if (pago < total) return new($"Pago parcial · falta R$ {Dinheiro.Formatar(total - pago)}", "pago-parcial", total - pago);
        if (pago > total) return new($"Pago a mais · R$ {Dinheiro.Formatar(pago - total)} acima do valor", "pago-parcial", 0);
        return new("Pago total", "pago-ok", 0);
    }

    /// <summary>Dica embaixo do valor ao registrar: "Total" ou "Parcial: falta R$ 10,00".</summary>
    public static string Dica(decimal total, decimal jaPago, string? digitado)
    {
        if (!Dinheiro.TentarLer(digitado, out var v) || v <= 0) return $"Falta receber R$ {Dinheiro.Formatar(total - jaPago)}.";
        var resto = total - jaPago - v;
        return resto > 0 ? $"Pagamento parcial: depois deste ainda falta R$ {Dinheiro.Formatar(resto)}."
             : resto < 0 ? $"R$ {Dinheiro.Formatar(-resto)} acima do valor dos exames."
             : "Pagamento total: quita o atendimento.";
    }
}

/// <summary>Um horário da agenda já marcado (para montar as linhas do dia).</summary>
public sealed record MarcacaoNaAgenda(long Id, TimeOnly Hora);

/// <summary>Uma linha da agenda do dia: um horário de 20 min (com quem está marcado nele) ou um encaixe fora do horário.</summary>
public sealed record LinhaAgenda(TimeOnly Hora, IReadOnlyList<long> Atendimentos, bool Livre)
{
    /// <summary>"+ Livre — marcar" ou "+ Marcar mais alguém às 14:40".</summary>
    public string RotuloMarcar => Atendimentos.Count == 0 ? "+ Livre — marcar" : $"+ Marcar mais alguém às {Hora:HH\\:mm}";
}

/// <summary>
/// Regras da agenda (protótipo Agenda.dc.html): horários de 20 em 20 minutos só como referência —
/// a duração é estimativa e nunca impede marcar; várias pessoas no mesmo horário; urgência e fim de semana.
/// </summary>
public static class RegrasAgenda
{
    public const int IntervaloPadrao = 20;

    /// <summary>
    /// Horários oferecidos no dia: blocos de trabalho do dia da semana + exceções de urgência/dia extra.
    /// Exceção "fechado" na data fecha o dia (só encaixes de urgência).
    /// </summary>
    public static IReadOnlyList<TimeOnly> Horarios(IEnumerable<BlocoHorario> blocosDoDia,
                                                   IEnumerable<(string Tipo, TimeOnly? Inicio, TimeOnly? Fim)> excecoesDoDia,
                                                   int intervaloMin = IntervaloPadrao)
    {
        var excecoes = excecoesDoDia.ToList();
        if (excecoes.Any(e => e.Tipo == TiposExcecao.Fechado)) return [];
        var faixas = blocosDoDia.Select(b => (b.Inicio, b.Fim))
            .Concat(excecoes.Where(e => e.Inicio is not null && e.Fim is not null).Select(e => (e.Inicio!.Value, e.Fim!.Value)));
        var r = new SortedSet<TimeOnly>();
        foreach (var (ini, fim) in faixas)
            for (var t = ini; t < fim; t = t.AddMinutes(intervaloMin))
            {
                r.Add(t);
                if (t.AddMinutes(intervaloMin) <= t) break;   // virou a meia-noite
            }
        return [.. r];
    }

    /// <summary>
    /// Linhas do dia: cada horário com quem está marcado nele (vários no mesmo horário) e,
    /// no fim, os encaixes fora do expediente na ordem da hora.
    /// </summary>
    public static IReadOnlyList<LinhaAgenda> Linhas(IReadOnlyList<TimeOnly> horarios, IEnumerable<MarcacaoNaAgenda> marcacoes,
                                                   int intervaloMin = IntervaloPadrao)
    {
        var lista = marcacoes.OrderBy(m => m.Hora).ThenBy(m => m.Id).ToList();
        var usados = new HashSet<long>();
        var linhas = new List<LinhaAgenda>();
        foreach (var h in horarios)
        {
            var aqui = lista.Where(m => !usados.Contains(m.Id) && m.Hora >= h && (m.Hora - h).TotalMinutes < intervaloMin)
                            .Select(m => m.Id).ToList();
            usados.UnionWith(aqui);
            linhas.Add(new(h, aqui, true));
        }
        foreach (var m in lista.Where(m => !usados.Contains(m.Id)))
            linhas.Add(new(m.Hora, [m.Id], false));
        return linhas.OrderBy(l => l.Hora).ThenBy(l => l.Livre ? 0 : 1).ToList();
    }

    /// <summary>Horas do seletor do formulário: 07:00 a 20:00, de 10 em 10 minutos.</summary>
    public static IReadOnlyList<TimeOnly> HorasDoSeletor()
    {
        var r = new List<TimeOnly>();
        for (var m = 7 * 60; m <= 20 * 60; m += 10) r.Add(new TimeOnly(m / 60, m % 60));
        return r;
    }

    /// <summary>Duração estimada do atendimento (exame avulso conta 20 min). Só estimativa, nunca bloqueia.</summary>
    public static int DuracaoEstimada(IEnumerable<int?> duracoesDosExames) => duracoesDosExames.Sum(d => d ?? IntervaloPadrao);

    /// <summary>Validação do "Marcar horário". Retorna a mensagem para a tela, ou null.</summary>
    public static string? ValidarMarcacao(bool pacienteNovo, long? pacienteId, string? nomeNovo, string? telefoneNovo,
                                          IReadOnlyCollection<(long? ExameId, string? Avulso)> exames, string formaPagamento, long? convenioId)
    {
        if (exames.Count == 0 || exames.All(e => e.ExameId is null && string.IsNullOrWhiteSpace(e.Avulso)))
            return "Escolha ou digite pelo menos um exame.";
        if (exames.Any(e => e.ExameId is null && string.IsNullOrWhiteSpace(e.Avulso)))
            return "Digite o nome do exame avulso ou tire a linha.";
        if (pacienteNovo && (string.IsNullOrWhiteSpace(nomeNovo) || string.IsNullOrWhiteSpace(telefoneNovo)))
            return "Para o paciente novo, preencha pelo menos nome e WhatsApp.";
        if (pacienteNovo && Pessoas.Digitos(telefoneNovo).Length < 8)
            return "Confira o WhatsApp do paciente (com DDD).";
        if (!pacienteNovo && pacienteId is null) return "Escolha o paciente na lista ou use \"Paciente novo\".";
        if (formaPagamento == "convenio" && convenioId is null) return "Escolha o convênio.";
        return null;
    }
}

/// <summary>Nomes, telefones e datas de pessoas (pacientes e médicos).</summary>
public static class Pessoas
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Digitos(string? texto) => new((texto ?? "").Where(char.IsDigit).ToArray());

    /// <summary>Mesmo telefone = mesmos 8 últimos dígitos (com ou sem DDD, 9 na frente, espaços ou traços).</summary>
    public static bool MesmoTelefone(string? a, string? b)
    {
        var x = Digitos(a);
        var y = Digitos(b);
        return x.Length >= 8 && y.Length >= 8 && x[^8..] == y[^8..];
    }

    /// <summary>Nome para comparar: sem acento, minúsculo, espaços simples.</summary>
    public static string NomeNormalizado(string? nome)
    {
        var d = (nome ?? "").Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return string.Join(' ', sb.ToString().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Nome digitado do jeito do cadastro: espaços simples e iniciais maiúsculas (de, da, do, dos, das, e minúsculos).</summary>
    public static string FormatarNome(string? nome)
    {
        string[] menores = ["de", "da", "do", "das", "dos", "e"];
        var partes = (nome ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select((p, i) => i > 0 && menores.Contains(p.ToLowerInvariant()) ? p.ToLowerInvariant()
                              : char.ToUpper(p[0], PtBr) + p[1..].ToLower(PtBr));
        return string.Join(' ', partes);
    }

    /// <summary>"dd/mm/aaaa" (ou com traço/ponto) → data. Recusa data no futuro.</summary>
    public static bool TentarLerData(string? texto, out DateOnly data)
    {
        data = default;
        if (string.IsNullOrWhiteSpace(texto)) return false;
        var t = texto.Trim().Replace('-', '/').Replace('.', '/');
        return DateOnly.TryParseExact(t, ["dd/MM/yyyy", "d/M/yyyy", "ddMMyyyy"], PtBr, DateTimeStyles.None, out data)
               && data <= DateOnly.FromDateTime(DateTime.Today) && data.Year > 1900;
    }

    public static int Idade(DateOnly nascimento, DateOnly hoje)
    {
        var anos = hoje.Year - nascimento.Year;
        if (hoje < nascimento.AddYears(anos)) anos--;
        return anos;
    }

    /// <summary>"(84) 9 9999-0000" a partir de 11 dígitos (ou 10). Outros formatos ficam como foram digitados.</summary>
    public static string FormatarTelefone(string? telefone)
    {
        var d = Digitos(telefone);
        return d.Length switch
        {
            11 => $"({d[..2]}) {d[2]} {d[3..7]}-{d[7..]}",
            10 => $"({d[..2]}) {d[2..6]}-{d[6..]}",
            _ => telefone?.Trim() ?? "",
        };
    }

    /// <summary>Link do WhatsApp (Brasil): https://wa.me/55DDDNUMERO. Null se o número estiver incompleto.</summary>
    public static string? LinkWhatsapp(string? telefone)
    {
        var d = Digitos(telefone);
        if (d.StartsWith("55") && d.Length >= 12) return $"https://wa.me/{d}";
        return d.Length is 10 or 11 ? $"https://wa.me/55{d}" : null;
    }
}

/// <summary>Médicos que encaminham: situação.</summary>
public static class SituacaoMedico
{
    public const string Parceiro = "parceiro";
    public const string Possivel = "possivel_parceiro";

    public static string Rotulo(string s) => s == Possivel ? "Possível parceiro" : "Parceiro";
}
