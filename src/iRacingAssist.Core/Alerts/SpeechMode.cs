namespace iRacingAssist.Core.Alerts;

/// <summary>Como o engenheiro fala por iniciativa propria (alerts e avisos do scheduler).</summary>
public enum SpeechMode
{
    /// <summary>Normal: critico na hora, importante fora de freada/curva, informativo no silencio.</summary>
    Normal,

    /// <summary>Silencio: so avisos criticos (se permitido em Configuracao); o resto e descartado.</summary>
    Mute,

    /// <summary>So nas retas: importante/informativo esperam o carro estar em linha reta; critico fala na hora.</summary>
    StraightsOnly,
}
