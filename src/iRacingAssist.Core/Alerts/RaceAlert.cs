namespace iRacingAssist.Core.Alerts;

public enum AlertSeverity
{
    /// <summary>So quando nao houver mensagens mais urgentes e o piloto estiver tranquilo.</summary>
    Info,

    /// <summary>Comunicar em momento apropriado (fora de freada/curva).</summary>
    Important,

    /// <summary>Imediato, mesmo em freada/curva.</summary>
    Critical,
}

public sealed record RaceAlert(string Key, AlertSeverity Severity, string Text);
