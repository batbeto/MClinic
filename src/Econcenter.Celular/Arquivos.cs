using Android.App;
using Android.Content;
using Android.Database;
using Android.OS;
using Uri = Android.Net.Uri;

namespace Econcenter.Celular;

/// <summary>
/// PDF do laudo no celular: fica só na área do app (some sozinho em 1 dia) e abre no leitor de PDF do Android,
/// que também imprime. Nada vai para a pasta Downloads (é dado de paciente).
/// </summary>
[ContentProvider(new[] { Arquivos.Autoridade }, Exported = false, GrantUriPermissions = true)]
public sealed class Arquivos : ContentProvider
{
    public const string Autoridade = "br.com.econcenter.celular.arquivos";

    private static Java.IO.File Pasta(Context c)
    {
        var d = new Java.IO.File(c.CacheDir, "laudos");
        d.Mkdirs();
        return d;
    }

    internal static void Limpar(Context c)
    {
        foreach (var f in Pasta(c).ListFiles() ?? [])
            if (Java.Lang.JavaSystem.CurrentTimeMillis() - f.LastModified() > 24L * 3600 * 1000) f.Delete();
    }

    internal static string AbrirPdf(Activity a, string nome, string base64)
    {
        byte[] bytes;
        try { bytes = Convert.FromBase64String(base64.Replace('-', '+').Replace('_', '/').PadRight((base64.Length + 3) / 4 * 4, '=')); }
        catch (FormatException) { return """{"erro":"pdf"}"""; }
        var limpo = new string(nome.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.' or ' ' ? ch : '_').ToArray()).Trim();
        if (!limpo.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) limpo += ".pdf";
        var arq = new Java.IO.File(Pasta(a), limpo);
        File.WriteAllBytes(arq.AbsolutePath, bytes);
        var uri = Uri.Parse($"content://{Autoridade}/{Uri.Encode(limpo)}");
        var i = new Intent(Intent.ActionView);
        i.SetDataAndType(uri, "application/pdf");
        i.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
        try { a.StartActivity(Intent.CreateChooser(i, "Abrir o laudo")); return "{}"; }
        catch (ActivityNotFoundException) { return """{"erro":"Não há leitor de PDF no celular."}"""; }
    }

    private Java.IO.File? Arquivo(Uri uri)
    {
        var nome = uri.LastPathSegment;
        if (Context is null || string.IsNullOrEmpty(nome) || nome.Contains('/') || nome.Contains("..")) return null;
        var f = new Java.IO.File(Pasta(Context), nome);
        return f.Exists() ? f : null;
    }

    public override bool OnCreate() => true;

    public override ParcelFileDescriptor? OpenFile(Uri uri, string mode) =>
        Arquivo(uri) is { } f ? ParcelFileDescriptor.Open(f, ParcelFileMode.ReadOnly) : throw new Java.IO.FileNotFoundException();

    public override ICursor? Query(Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder)
    {
        if (Arquivo(uri) is not { } f) return null;
        var c = new MatrixCursor(["_display_name", "_size"]);
        c.AddRow(new Java.Lang.Object[] { new Java.Lang.String(f.Name), new Java.Lang.Long(f.Length()) });
        return c;
    }

    public override string? GetType(Uri uri) => "application/pdf";
    public override Uri? Insert(Uri uri, ContentValues? values) => null;
    public override int Delete(Uri uri, string? selection, string[]? selectionArgs) => 0;
    public override int Update(Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) => 0;
}
