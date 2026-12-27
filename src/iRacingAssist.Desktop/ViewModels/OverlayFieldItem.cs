using iRacingAssist.Core.Config;
using iRacingAssist.Desktop.Services;

namespace iRacingAssist.Desktop.ViewModels;

/// <summary>Linha Ligado/Desligado de um campo da legenda na tela de Configuracao.</summary>
public sealed class OverlayFieldItem : ObservableObject
{
    private bool _on;

    public OverlayFieldItem(OverlayFieldSet.Field field, bool on)
    {
        Id = field.Id;
        Label = field.Title;
        _on = on;
        ToggleCommand = new RelayCommand(_ => On = !On);
    }

    public string Id { get; }
    public string Label { get; }
    public RelayCommand ToggleCommand { get; }

    public bool On
    {
        get => _on;
        set
        {
            if (Set(ref _on, value)) Raise(nameof(Text));
        }
    }

    public string Text => _on ? "Ligado" : "Desligado";
}
