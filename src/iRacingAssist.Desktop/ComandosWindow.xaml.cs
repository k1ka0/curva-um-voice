using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using iRacingAssist.Core.Commands;
using iRacingAssist.Desktop.Theme;

namespace iRacingAssist.Desktop;

/// <summary>Janela "Comandos válidos": lista tudo que dá para falar/digitar, com filtro.</summary>
public partial class ComandosWindow : Window
{
    private readonly CommandCatalogData _data;
    private int _total;

    public ComandosWindow(ChatMacroLibrary macros)
    {
        InitializeComponent();
        _data = CommandCatalog.Build(macros);
        _total = _data.Questions.Count + _data.BoxCommands.Count + _data.SdkCommands.Count + _data.AppCommands.Count + _data.VoiceCommands.Count + _data.CoachCommands.Count + _data.ChatCommands.Count;
        SourceInitialized += (_, _) => WindowTheme.ApplyDark(this);
        Render();
    }

    private void Filtro_TextChanged(object sender, TextChangedEventArgs e) => Render();

    private void Render()
    {
        Lista.Children.Clear();
        var term = Filtro.Text;
        var questions = CommandCatalog.Filter(_data.Questions, term);
        var box = CommandCatalog.Filter(_data.BoxCommands, term);
        var sdk = CommandCatalog.Filter(_data.SdkCommands, term);
        var app = CommandCatalog.Filter(_data.AppCommands, term);
        var voice = CommandCatalog.Filter(_data.VoiceCommands, term);
        var coach = CommandCatalog.Filter(_data.CoachCommands, term);
        var chat = CommandCatalog.Filter(_data.ChatCommands, term);
        var shown = questions.Count + box.Count + sdk.Count + app.Count + voice.Count + coach.Count + chat.Count;
        Contagem.Text = string.IsNullOrWhiteSpace(term) ? $"{shown} comandos" : $"{shown} de {_total} comandos";

        AddGroup("PERGUNTAS AO ENGENHEIRO", "respondidas com os números da sua telemetria", questions.Select(q => (q.Phrase, q.Description)));
        AddGroup("COMANDOS DE BOX", "marcam ou desmarcam serviços no box — o iRacing executa e o app confirma pela telemetria", box.Select(b => (b.Phrase, b.Description)));
        AddGroup("COMANDOS DO SIMULADOR (SDK)", "comandos oficiais do iRacing que não mexem no box nem no chat", sdk.Select(s => (s.Phrase, s.Description)));
        AddGroup("PLANO E LEGENDA (APP)", "aplica o plano no box e liga/desliga a legenda flutuante", app.Select(a => (a.Phrase, a.Description)));
        AddGroup("VOZ", "você decide quando ele fala", voice.Select(v => (v.Phrase, v.Description)));
        AddGroup("COACH (APP)", "corrigir ou silenciar curvas", coach.Select(c => (c.Phrase, c.Description)));
        AddGroup("CHAT", "disparam os atalhos AutoChatStr do seu app.ini", chat.Select(c => (c.Phrase, c.Description)));

        if (string.IsNullOrWhiteSpace(term))
        {
            AddGroup("O QUE O APP NÃO FAZ", "limites por escolha do projeto (e do Sporting Code)", _data.Limitations.Select(l => ("", l)));
        }

        if (shown == 0)
        {
            Lista.Children.Add(new TextBlock
            {
                Text = $"Nenhum comando encontrado para \"{term.Trim()}\".",
                Foreground = Brush("MutedBrush"),
                FontSize = 13,
                Margin = new Thickness(0, 14, 0, 0),
            });
        }
    }

    private void AddGroup(string title, string hint, IEnumerable<(string Phrase, string Description)> items)
    {
        var list = items.ToList();
        if (list.Count == 0) return;

        Lista.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = Brush("MutedBrush"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 18, 0, 0),
        });
        Lista.Children.Add(new TextBlock
        {
            Text = hint,
            Foreground = Brush("MutedBrush"),
            FontSize = 11.5,
            Opacity = 0.85,
            Margin = new Thickness(0, 2, 0, 6),
            TextWrapping = TextWrapping.Wrap,
        });
        Lista.Children.Add(new Border
        {
            Height = 1,
            Background = Brush("PanelBorderBrush"),
            Margin = new Thickness(0, 0, 0, 8),
        });

        foreach (var (phrase, description) in list)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            if (phrase.Length > 0)
            {
                var p = new TextBlock
                {
                    Text = phrase,
                    Foreground = Brush("TextBrush"),
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 12, 0),
                };
                Grid.SetColumn(p, 0);
                row.Children.Add(p);
            }

            var d = new TextBlock
            {
                Text = description,
                Foreground = Brush("MutedBrush"),
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
            };
            Grid.SetColumn(d, phrase.Length > 0 ? 1 : 0);
            if (phrase.Length == 0) Grid.SetColumnSpan(d, 2);
            row.Children.Add(d);

            Lista.Children.Add(row);
        }
    }

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];

    private void Fechar_Click(object sender, RoutedEventArgs e) => Close();
}
