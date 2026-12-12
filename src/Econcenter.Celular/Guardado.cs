using System.Text.Json;
using Android.Content;
using Econcenter.Core.Celular;

namespace Econcenter.Celular;

/// <summary>
/// O que o app lembra (só dentro dele, na área privada do Android): o acesso do QR code (token e chave da cifra, os mesmos
/// que a página guarda), o certificado da clínica, o PC que atendeu por último e os outros PCs abertos.
/// </summary>
internal sealed class Guardado(ISharedPreferences p)
{
    public Pareamento.Leitura? Acesso =>
        p.GetString("base", null) is { } b && p.GetString("token", null) is { } t && p.GetString("chave", null) is { } c
            ? new Pareamento.Leitura(b, t, c, p.GetString("impressao", null)) : null;

    public bool Pareado => Acesso is not null;

    public byte[]? CertificadoClinica => p.GetString("ca", null) is { Length: > 0 } s ? Convert.FromBase64String(s) : null;

    public string? Atual
    {
        get => p.GetString("atual", null);
        set => p.Edit()!.PutString("atual", value)!.Apply();
    }

    public void Salvar(Pareamento.Leitura l, byte[]? ca)
    {
        var e = p.Edit()!.Clear()!
            .PutString("base", l.Base)!.PutString("token", l.Token)!.PutString("chave", l.Chave)!.PutString("atual", l.Base)!;
        if (ca is not null && l.ImpressaoCa is not null) e.PutString("ca", Convert.ToBase64String(ca))!.PutString("impressao", l.ImpressaoCa);
        e.Apply();
    }

    /// <summary>PCs para tentar, na ordem: o último que atendeu, o do QR code e os outros abertos que a página informou.</summary>
    public List<string> Enderecos()
    {
        var l = new List<string>();
        void Por(string? e) { if (!string.IsNullOrEmpty(e) && e.StartsWith("https://", StringComparison.Ordinal) && !l.Contains(e.TrimEnd('/'))) l.Add(e.TrimEnd('/')); }
        Por(Atual); Por(Acesso?.Base);
        foreach (var o in (p.GetString("outros", "") ?? "").Split('\n')) Por(o);
        return l;
    }

    /// <summary>Recebe o localStorage "econ.celular.outros" da página (vem como texto JSON de um texto JSON).</summary>
    public void GuardarOutros(string? valorJs)
    {
        try
        {
            if (string.IsNullOrEmpty(valorJs)) return;
            using var d = JsonDocument.Parse(valorJs);
            if (d.RootElement.ValueKind != JsonValueKind.String) return;
            using var lista = JsonDocument.Parse(d.RootElement.GetString() ?? "[]");
            var outros = lista.RootElement.EnumerateArray()
                .Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : null)
                .Where(x => x is not null && x.StartsWith("https://", StringComparison.Ordinal)).Take(20);
            p.Edit()!.PutString("outros", string.Join('\n', outros))!.Apply();
        }
        catch (JsonException) { }
        catch (InvalidOperationException) { }
    }
}
