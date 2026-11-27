using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Econcenter.Core.Configuracao;
using Econcenter.Dados;
using Npgsql;

namespace Econcenter.Implantador;

/// <summary>
/// Assistente de 6 passos do protótipo ImplantadorBanco: Início · PostgreSQL · Banco e rede · Administrador · Instalação · Pronto.
/// "Atualizar estrutura" pula direto para a instalação (com cópia de segurança antes).
/// </summary>
public sealed class JanelaAssistente : Window
{
    private static readonly Brush Escuro = Pincel("#0F3B3A"), Primaria = Pincel("#0B6B6A"), Texto = Pincel("#12302F"), Suave = Pincel("#4F6463"),
        Borda = Pincel("#DDE5E4"), FundoClaro = Pincel("#F1F8F7"), Alerta = Pincel("#7A3A06"), FundoAlerta = Pincel("#FDF1E3"), Ok = Pincel("#0B5554");
    private static readonly string[] Nomes = ["Início", "PostgreSQL", "Banco e rede", "Administrador", "Instalação", "Pronto"];

    private readonly StackPanel _navegacao = new() { Margin = new Thickness(0, 18, 0, 0) };
    private readonly StackPanel _conteudo = new();
    private readonly Button _voltar = Botao("Voltar", false), _avancar = Botao("Avançar", true);
    private int _passo;
    private bool _atualizar, _rodando, _terminou;
    private Implantacao? _implantacao;
    private readonly List<PostgresInstalado> _instalados = PostgresLocal.Detectar();

    // campos
    private readonly PasswordBox _senhaPg = Senha(), _senhaPg2 = Senha(), _senhaAdmin = Senha(), _senhaAdmin2 = Senha(), _senhaTecnica = Senha();
    private readonly TextBox _porta = Campo("5432"), _pastaDados = Campo(@"C:\Econcenter\BancoDeDados"), _banco = Campo("econcenter"),
        _pastaArquivos = Campo(@"C:\Econcenter\Arquivos"), _adminNome = Campo(""), _adminLogin = Campo("admin");
    private readonly CheckBox _rede = Caixa("Aceitar conexões só dos computadores da rede da clínica"),
        _firewall = Caixa("Liberar o banco no firewall do Windows (só rede interna)"),
        _compartilhar = Caixa(@"Compartilhar a pasta dos laudos como \\" + Environment.MachineName + @"\Econcenter"),
        _copias = Caixa("Fazer as cópias de segurança do banco neste computador");

    public JanelaAssistente()
    {
        Title = "Implantador do Banco de Dados";
        Width = 980; Height = 680; MinWidth = 860; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 14;
        Foreground = Texto;
        if (_instalados.FirstOrDefault() is { } pg) _porta.Text = pg.Porta.ToString();

        var lateral = new StackPanel { Background = Pincel("#F4F7F7") };
        lateral.Children.Add(new TextBlock { Text = "Banco de dados", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Escuro, Margin = new Thickness(20, 24, 20, 4) });
        lateral.Children.Add(new TextBlock { Text = "Rode só no computador principal (servidor).", TextWrapping = TextWrapping.Wrap, Foreground = Suave, FontSize = 13, Margin = new Thickness(20, 0, 20, 0) });
        _navegacao.Margin = new Thickness(12, 18, 12, 0);
        lateral.Children.Add(_navegacao);

        var rodape = new DockPanel { Margin = new Thickness(36, 12, 36, 20), LastChildFill = false };
        rodape.Children.Add(new TextBlock { Text = $"Versão da estrutura: {BancoEconcenter.VersaoEsperada}", Foreground = Suave, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        var botoes = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(botoes, Dock.Right);
        botoes.Children.Add(_voltar);
        botoes.Children.Add(_avancar);
        rodape.Children.Add(botoes);
        _voltar.Click += (_, _) => Ir(-1);
        _avancar.Click += async (_, _) => await AvancarAsync();

        var principal = new DockPanel();
        DockPanel.SetDock(rodape, Dock.Bottom);
        principal.Children.Add(rodape);
        principal.Children.Add(new ScrollViewer { Content = _conteudo, Padding = new Thickness(36, 28, 36, 12), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        grade.ColumnDefinitions.Add(new ColumnDefinition());
        grade.Children.Add(lateral);
        Grid.SetColumn(principal, 1);
        grade.Children.Add(principal);
        Content = grade;
        Mostrar();
    }

    private List<int> Fluxo => _atualizar ? [0, 4, 5] : [0, 1, 2, 3, 4, 5];

    // ------------------------------------------------------------------ telas

    private void Mostrar()
    {
        _navegacao.Children.Clear();
        var fluxo = Fluxo;
        var pos = fluxo.IndexOf(_passo);
        for (var i = 0; i < fluxo.Count; i++)
        {
            var atual = fluxo[i] == _passo;
            var bolinha = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 10, 0),
                Background = i < pos ? Pincel("#5BD08A") : atual ? Escuro : Pincel("#DDE5E4"),
                Child = new TextBlock { Text = (i + 1).ToString(), FontSize = 12, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center, Foreground = atual ? Brushes.White : Escuro },
            };
            var linha = new StackPanel { Orientation = Orientation.Horizontal };
            linha.Children.Add(bolinha);
            linha.Children.Add(new TextBlock { Text = Nomes[fluxo[i]], VerticalAlignment = VerticalAlignment.Center, FontWeight = atual ? FontWeights.Bold : FontWeights.Normal });
            _navegacao.Children.Add(new Border { Child = linha, Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(6), Background = atual ? Pincel("#E3F1F0") : Brushes.Transparent });
        }

        _conteudo.Children.Clear();
        switch (_passo)
        {
            case 0: Inicio(); break;
            case 1: Postgres(); break;
            case 2: BancoERede(); break;
            case 3: Administrador(); break;
            case 4: Instalacao(); break;
            case 5: Pronto(); break;
        }
        _voltar.IsEnabled = pos > 0 && !_rodando && _passo != 5 && !(_passo == 4 && _terminou);
        _avancar.Content = _passo switch
        {
            5 => "Concluir",
            4 => _terminou ? "Avançar" : _rodando ? "Instalando…" : (_atualizar ? "Atualizar" : "Instalar"),
            3 => "Instalar",
            0 when _atualizar => "Atualizar",
            _ => "Avançar",
        };
        _avancar.IsEnabled = !_rodando;
    }

    private void Inicio()
    {
        Titulo("Preparar o banco de dados da clínica");
        Paragrafo("Este programa instala o PostgreSQL (se precisar), cria o banco com toda a estrutura e deixa o servidor pronto para os outros computadores. " +
                  "Ele não instala o aplicativo da recepção nem da médica: isso é feito pelo Instalador do Cliente em cada computador.");
        Opcao("Nova instalação", "Primeira vez: instala o PostgreSQL (se precisar) e cria o banco do zero.", !_atualizar, () => { _atualizar = false; Mostrar(); });
        Opcao("Atualizar estrutura do banco", "Quando sai uma versão nova do sistema. Faz cópia de segurança antes e não perde nenhum dado.", _atualizar,
            () => { _atualizar = true; Mostrar(); });
        if (_atualizar)
        {
            var g = Grade2();
            Rotulado(g, "Senha do administrador do PostgreSQL (postgres)", _senhaPg, 0, 0);
            Rotulado(g, "Porta", _porta, 0, 1);
            Rotulado(g, "Nome do banco", _banco, 1, 0);
            _conteudo.Children.Add(g);
        }
    }

    private void Postgres()
    {
        Titulo("PostgreSQL");
        var g = Grade2();
        if (_instalados.FirstOrDefault() is { } pg)
        {
            Aviso($"PostgreSQL {pg.Versao} encontrado neste computador (porta {pg.Porta}). Ele será usado.", false);
            Rotulado(g, "Senha do administrador do banco (postgres)", _senhaPg, 0, 0);
            Rotulado(g, "Porta", _porta, 0, 1);
        }
        else
        {
            var inst = PostgresLocal.InstaladorJunto();
            Aviso(inst is null
                ? "PostgreSQL não foi encontrado neste computador e o instalador dele não veio junto (pasta redist). Coloque o instalador oficial do PostgreSQL 16 (postgresql-16.x-windows-x64.exe) na pasta redist ao lado deste programa e abra de novo."
                : "PostgreSQL não foi encontrado neste computador. Ele será instalado agora (vem junto com este implantador).", inst is null);
            Rotulado(g, "Senha do administrador do banco", _senhaPg, 0, 0, "Guarde em lugar seguro. Só é usada para manutenção.");
            Rotulado(g, "Repita a senha", _senhaPg2, 0, 1);
            Rotulado(g, "Pasta dos dados do banco", _pastaDados, 1, 0, "Fora da pasta do Google Drive, de propósito.");
            Rotulado(g, "Porta", _porta, 1, 1);
        }
        _conteudo.Children.Add(g);
    }

    private void BancoERede()
    {
        Titulo("Banco e rede da clínica");
        var g = Grade2();
        Rotulado(g, "Nome do banco", _banco, 0, 0);
        Rotulado(g, "Nome deste computador na rede", Campo(Environment.MachineName, somenteLeitura: true), 0, 1);
        Rotulado(g, $@"Pasta dos laudos em PDF (será compartilhada como \\{Environment.MachineName}\Econcenter)", _pastaArquivos, 1, 0);
        _conteudo.Children.Add(g);
        foreach (var c in new[] { _rede, _firewall, _compartilhar, _copias }) _conteudo.Children.Add(c);
        Paragrafo("O banco em uso fica fora da pasta compartilhada; as cópias de segurança vão cifradas (crie a senha das cópias depois em Integrações).", 13);
    }

    private void Administrador()
    {
        Titulo("Primeiro administrador do sistema");
        Paragrafo("É quem vai entrar primeiro e cadastrar os outros usuários (recepção, médica, auxiliar).");
        var g = Grade2();
        Rotulado(g, "Nome", _adminNome, 0, 0);
        Rotulado(g, "Usuário", _adminLogin, 0, 1);
        Rotulado(g, "Senha (mínimo 8 caracteres)", _senhaAdmin, 1, 0);
        Rotulado(g, "Repita a senha", _senhaAdmin2, 1, 1);
        Rotulado(g, "Senha técnica (corrigir a conexão quando o banco estiver fora do ar)", _senhaTecnica, 2, 0);
        _conteudo.Children.Add(g);
    }

    private readonly List<(TextBlock Marca, TextBlock Texto)> _linhasTarefa = [];
    private readonly ProgressBar _barra = new() { Height = 8, Margin = new Thickness(0, 6, 0, 16), Foreground = Primaria, Background = Borda, BorderThickness = new Thickness(0) };
    private readonly TextBlock _tituloInstalacao = new() { FontSize = 24, FontWeight = FontWeights.Bold, Foreground = Escuro };
    private readonly TextBlock _erro = new() { TextWrapping = TextWrapping.Wrap, Foreground = Alerta, Margin = new Thickness(0, 12, 0, 0) };

    private void Instalacao()
    {
        _conteudo.Children.Add(_tituloInstalacao);
        _conteudo.Children.Add(_barra);
        _implantacao ??= new Implantacao(Opcoes());
        var tarefas = _implantacao.Tarefas();
        if (_linhasTarefa.Count != tarefas.Count)
        {
            _linhasTarefa.Clear();
            foreach (var t in tarefas) _linhasTarefa.Add((new TextBlock { Width = 22, FontWeight = FontWeights.Bold }, new TextBlock { Text = t.Titulo, TextWrapping = TextWrapping.Wrap, Foreground = Pincel("#8A9796") }));
        }
        foreach (var (m, t) in _linhasTarefa)
        {
            // cada vez que a tela redesenha, marca e texto saem da linha antiga e entram numa nova
            (m.Parent as Panel)?.Children.Remove(m);
            (t.Parent as Panel)?.Children.Remove(t);
            var l = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
            l.Children.Add(m);
            l.Children.Add(t);
            _conteudo.Children.Add(l);
        }
        _conteudo.Children.Add(_erro);
        _barra.Maximum = tarefas.Count;
        if (!_rodando && !_terminou) _tituloInstalacao.Text = _atualizar ? "Pronto para atualizar" : "Pronto para instalar";
    }

    private void Pronto()
    {
        Titulo(_atualizar ? "Banco atualizado" : "Banco pronto");
        var imp = _implantacao!;
        Paragrafo(_atualizar
            ? $"A estrutura do banco {_banco.Text.Trim()} foi atualizada (versão {imp.VersaoAntes} → {imp.VersaoDepois}). Os computadores continuam ligados ao servidor."
            : $"O banco {_banco.Text.Trim()} está no ar no computador {Environment.MachineName}. Agora instale o aplicativo nos outros computadores com o Instalador do Cliente.");
        if (imp.CopiaAntesArquivo is { } c) Paragrafo($"Cópia feita antes da atualização: {c}", 13);
        if (imp.ConfigsGravados.Count > 0)
            Aviso($"config.ini gerado em: {string.Join("  e  ", imp.ConfigsGravados)}. Leve o arquivo da pasta Instaladores por pendrive para cada computador (ou coloque junto do Instalador do Cliente). Guarde com cuidado: ele dá acesso ao banco.", false);
        Aviso("Deixe este computador ligado durante o expediente: todos os outros dependem dele.", true);
    }

    // ------------------------------------------------------------------ navegação

    private void Ir(int d)
    {
        var f = Fluxo;
        _passo = f[Math.Clamp(f.IndexOf(_passo) + d, 0, f.Count - 1)];
        Mostrar();
    }

    private async Task AvancarAsync()
    {
        try
        {
            switch (_passo)
            {
                case 0 when _atualizar:
                    await TestarConexaoAsync(exigirBanco: true);
                    break;
                case 1:
                    if (_instalados.Count == 0)
                    {
                        if (PostgresLocal.InstaladorJunto() is null) throw new InvalidOperationException("Falta o instalador do PostgreSQL na pasta redist.");
                        if (_senhaPg.Password.Length < 8) throw new InvalidOperationException("A senha do banco precisa ter pelo menos 8 caracteres.");
                        if (_senhaPg.Password != _senhaPg2.Password) throw new InvalidOperationException("As duas senhas do banco não são iguais.");
                    }
                    else await TestarConexaoAsync(exigirBanco: false);
                    break;
                case 2:
                    if (!System.Text.RegularExpressions.Regex.IsMatch(_banco.Text.Trim(), "^[a-z_][a-z0-9_]{0,40}$"))
                        throw new InvalidOperationException("Nome do banco: só letras minúsculas, números e _ (ex.: econcenter).");
                    break;
                case 3:
                    if (string.IsNullOrWhiteSpace(_adminNome.Text) || string.IsNullOrWhiteSpace(_adminLogin.Text)) throw new InvalidOperationException("Preencha o nome e o usuário.");
                    if (_senhaAdmin.Password.Length < 8) throw new InvalidOperationException("A senha do administrador precisa ter pelo menos 8 caracteres.");
                    if (_senhaAdmin.Password != _senhaAdmin2.Password) throw new InvalidOperationException("As duas senhas do administrador não são iguais.");
                    if (_senhaTecnica.Password.Length < 8) throw new InvalidOperationException("Crie a senha técnica (pelo menos 8 caracteres).");
                    break;
                case 4:
                    if (_terminou) { Ir(1); return; }
                    await InstalarAsync();
                    return;
                case 5:
                    Close();
                    return;
            }
            _implantacao = null;   // opções podem ter mudado
            Ir(1);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NpgsqlException)
        {
            MessageBox.Show(this, Amigavel(ex), "Implantador do Banco", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task TestarConexaoAsync(bool exigirBanco)
    {
        if (_senhaPg.Password.Length == 0) throw new InvalidOperationException("Digite a senha do administrador do PostgreSQL (postgres).");
        if (!int.TryParse(_porta.Text, out var porta)) throw new InvalidOperationException("Confira a porta (ex.: 5432).");
        await using var con = new NpgsqlConnection(new NpgsqlConnectionStringBuilder
        {
            Host = "localhost", Port = porta, Username = "postgres", Password = _senhaPg.Password, Database = "postgres", Timeout = 10,
        }.ConnectionString);
        await con.OpenAsync();
        if (!exigirBanco) return;
        await using var c = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @b", con);
        c.Parameters.AddWithValue("b", _banco.Text.Trim());
        if (await c.ExecuteScalarAsync() is null) throw new InvalidOperationException($"O banco {_banco.Text.Trim()} não existe neste servidor: escolha \"Nova instalação\".");
    }

    private OpcoesImplantacao Opcoes()
    {
        var instaladores = Path.Combine(@"C:\Econcenter", "Instaladores", "config.ini");
        return new OpcoesImplantacao
        {
            Atualizar = _atualizar, Porta = int.TryParse(_porta.Text, out var p) ? p : 5432, SenhaPostgres = _senhaPg.Password, Banco = _banco.Text.Trim(),
            InstalarPostgres = !_atualizar && _instalados.Count == 0, InstaladorPostgres = PostgresLocal.InstaladorJunto(), PastaDadosPostgres = _pastaDados.Text.Trim(),
            AdminNome = _adminNome.Text.Trim(), AdminLogin = _adminLogin.Text.Trim(), AdminSenha = _senhaAdmin.Password, SenhaTecnica = _senhaTecnica.Password,
            Servidor = Environment.MachineName, SaidasConfig = [ConfigIni.CaminhoPadrao, instaladores],
            ConfigurarRede = _rede.IsChecked == true, LiberarFirewall = _firewall.IsChecked == true, CompartilharPasta = _compartilhar.IsChecked == true,
            PastaArquivosLocal = _pastaArquivos.Text.Trim(), CopiasNesteComputador = _copias.IsChecked == true,
        };
    }

    private async Task InstalarAsync()
    {
        _implantacao ??= new Implantacao(Opcoes());
        var tarefas = _implantacao.Tarefas();
        (_rodando, _erro.Text) = (true, "");
        Mostrar();
        var feitas = 0;
        var atual = -1;
        try
        {
            await _implantacao.ExecutarAsync(new Progress<(int Indice, bool Concluida, string? Detalhe)>(p =>
            {
                var (m, t) = _linhasTarefa[p.Indice];
                if (!p.Concluida)
                {
                    atual = p.Indice;
                    (m.Text, m.Foreground, t.Foreground, t.FontWeight) = ("…", Alerta, Texto, FontWeights.SemiBold);
                    _tituloInstalacao.Text = $"{(_atualizar ? "Atualizando a estrutura…" : "Instalando…")} ({feitas} de {tarefas.Count})";
                }
                else
                {
                    feitas++;
                    (m.Text, m.Foreground, t.FontWeight) = ("✓", Ok, FontWeights.Normal);
                    t.Text = tarefas[p.Indice].Titulo + (p.Detalhe is null ? "" : $" — {p.Detalhe}");
                    _barra.Value = feitas;
                }
            }));
            (_terminou, _tituloInstalacao.Text) = (true, "Tudo certo");
        }
        catch (Exception ex) when (ex is InvalidOperationException or NpgsqlException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            if (atual >= 0) (_linhasTarefa[atual].Marca.Text, _linhasTarefa[atual].Marca.Foreground) = ("✖", Alerta);
            _tituloInstalacao.Text = "Parou num passo";
            _erro.Text = Amigavel(ex) + "\nCorrija e clique de novo em \"" + (_atualizar ? "Atualizar" : "Instalar") + "\": o que já foi feito não é refeito.";
        }
        finally
        {
            _rodando = false;
            Mostrar();
        }
    }

    private static string Amigavel(Exception ex) => ex switch
    {
        PostgresException { SqlState: "28P01" } => "Senha do PostgreSQL errada.",
        NpgsqlException { InnerException: System.Net.Sockets.SocketException } => "O PostgreSQL não respondeu nesta porta. Confira se o serviço está ligado e a porta.",
        _ => ex.Message,
    };

    // ------------------------------------------------------------------ peças visuais

    private static SolidColorBrush Pincel(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    private static Button Botao(string texto, bool primario) => new()
    {
        Content = texto, MinWidth = 120, Height = 40, Margin = new Thickness(10, 0, 0, 0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand,
        Background = primario ? Primaria : Brushes.White, Foreground = primario ? Brushes.White : Escuro, BorderBrush = primario ? Primaria : Pincel("#B9CCCB"),
    };

    private static TextBox Campo(string valor, bool somenteLeitura = false) =>
        new() { Text = valor, IsReadOnly = somenteLeitura, Padding = new Thickness(8, 6, 8, 6), BorderBrush = Pincel("#B9CCCB"), Background = somenteLeitura ? Pincel("#F4F7F7") : Brushes.White };

    private static PasswordBox Senha() => new() { Padding = new Thickness(8, 6, 8, 6), BorderBrush = Pincel("#B9CCCB") };

    private static CheckBox Caixa(string texto) => new() { Content = texto, IsChecked = true, Margin = new Thickness(0, 6, 0, 6) };

    private void Titulo(string t) => _conteudo.Children.Add(new TextBlock { Text = t, FontSize = 24, FontWeight = FontWeights.Bold, Foreground = Escuro, Margin = new Thickness(0, 0, 0, 12) });

    private void Paragrafo(string t, double tamanho = 15) =>
        _conteudo.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, FontSize = tamanho, Foreground = tamanho < 15 ? Suave : Texto, Margin = new Thickness(0, 0, 0, 14), LineHeight = 22 });

    private void Aviso(string t, bool alerta) => _conteudo.Children.Add(new Border
    {
        Background = alerta ? FundoAlerta : FundoClaro, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 14),
        Child = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = alerta ? Alerta : Ok, FontWeight = FontWeights.SemiBold },
    });

    private void Opcao(string titulo, string desc, bool marcada, Action escolher)
    {
        var p = new StackPanel();
        p.Children.Add(new TextBlock { Text = titulo, FontWeight = FontWeights.Bold, FontSize = 15 });
        p.Children.Add(new TextBlock { Text = desc, TextWrapping = TextWrapping.Wrap, Foreground = Suave, Margin = new Thickness(0, 4, 0, 0) });
        var b = new Button
        {
            Content = p, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 10),
            Background = marcada ? FundoClaro : Brushes.White, BorderBrush = marcada ? Primaria : Borda, BorderThickness = new Thickness(marcada ? 2 : 1),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        System.Windows.Automation.AutomationProperties.SetName(b, titulo + (marcada ? " (escolhida)" : ""));
        b.Click += (_, _) => escolher();
        _conteudo.Children.Add(b);
    }

    private static Grid Grade2()
    {
        var g = new Grid { Margin = new Thickness(0, 4, 0, 10) };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition());
        return g;
    }

    private static void Rotulado(Grid g, string rotulo, Control campo, int linha, int coluna, string? ajuda = null)
    {
        while (g.RowDefinitions.Count <= linha) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        (campo.Parent as Panel)?.Children.Remove(campo);
        var p = new StackPanel { Margin = new Thickness(coluna == 0 ? 0 : 8, 0, coluna == 0 ? 8 : 0, 12) };
        var r = new TextBlock { Text = rotulo, FontWeight = FontWeights.SemiBold, FontSize = 13.5, Margin = new Thickness(0, 0, 0, 5), TextWrapping = TextWrapping.Wrap };
        p.Children.Add(r);
        p.Children.Add(campo);
        System.Windows.Automation.AutomationProperties.SetName(campo, rotulo);
        if (ajuda is not null) p.Children.Add(new TextBlock { Text = ajuda, FontSize = 12.5, Foreground = Suave, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
        Grid.SetRow(p, linha);
        Grid.SetColumn(p, coluna);
        g.Children.Add(p);
    }
}
