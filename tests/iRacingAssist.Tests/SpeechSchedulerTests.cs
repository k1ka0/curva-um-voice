using iRacingAssist.Core.Alerts;

namespace iRacingAssist.Tests;

public class SpeechSchedulerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 25, 12, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Critico_FalaMesmoComOPilotoOcupado()
    {
        var scheduler = new SpeechScheduler();
        scheduler.Enqueue("Combustível para mais uma volta.", AlertSeverity.Critical, T0);

        var message = scheduler.TryDequeue(T0, driverBusy: true, synthesizerBusy: false);

        Assert.NotNull(message);
        Assert.Equal(AlertSeverity.Critical, message!.Severity);
        Assert.Equal(0, scheduler.PendingCount);
    }

    [Fact]
    public void Importante_EsperaOPilotoSairDaFreada()
    {
        var scheduler = new SpeechScheduler();
        scheduler.Enqueue("Bandeira amarela.", AlertSeverity.Important, T0);

        Assert.Null(scheduler.TryDequeue(T0, driverBusy: true, synthesizerBusy: false));
        var message = scheduler.TryDequeue(T0.AddSeconds(1), driverBusy: false, synthesizerBusy: false);
        Assert.NotNull(message);
    }

    [Fact]
    public void SintetizadorOcupado_NaoDevolveNada()
    {
        var scheduler = new SpeechScheduler();
        scheduler.Enqueue("Bandeira amarela.", AlertSeverity.Important, T0);

        Assert.Null(scheduler.TryDequeue(T0, driverBusy: false, synthesizerBusy: true));
    }

    [Fact]
    public void RespeitaIntervaloMinimoEntreFalas()
    {
        var scheduler = new SpeechScheduler();
        scheduler.Enqueue("Primeiro.", AlertSeverity.Important, T0);
        scheduler.Enqueue("Segundo.", AlertSeverity.Critical, T0);
        Assert.Equal("Segundo.", scheduler.TryDequeue(T0, false, false)!.Text);

        Assert.Null(scheduler.TryDequeue(T0.AddSeconds(1), false, false));
        Assert.Equal("Primeiro.", scheduler.TryDequeue(T0.AddSeconds(3), false, false)!.Text);
    }

    [Fact]
    public void CriticoFuraOIntervaloMinimo()
    {
        var scheduler = new SpeechScheduler();
        scheduler.Enqueue("Primeiro.", AlertSeverity.Important, T0);
        scheduler.Enqueue("Segundo.", AlertSeverity.Critical, T0);
        scheduler.TryDequeue(T0, false, false);

        Assert.Null(scheduler.TryDequeue(T0.AddSeconds(1), false, false));   // o "Primeiro" e importante: respeita a pausa
        Assert.NotNull(scheduler.TryDequeue(T0.AddSeconds(3), false, false));
    }

    [Fact]
    public void InformativoSoFalaSemNadaMaisPendente()
    {
        var scheduler = new SpeechScheduler();
        scheduler.Enqueue("Você está em quinto.", AlertSeverity.Info, T0);
        scheduler.Enqueue("Bandeira amarela.", AlertSeverity.Important, T0);

        var busiest = scheduler.TryDequeue(T0, driverBusy: true, synthesizerBusy: false);
        Assert.Null(busiest);

        var free = scheduler.TryDequeue(T0, driverBusy: false, synthesizerBusy: false);
        Assert.Equal(AlertSeverity.Important, free!.Severity);   // importante sai antes
    }

    [Fact]
    public void InformativoRespeitaIntervaloProprio()
    {
        var scheduler = new SpeechScheduler();
        scheduler.Enqueue("Primeiro informativo.", AlertSeverity.Info, T0);
        Assert.NotNull(scheduler.TryDequeue(T0, false, false));

        scheduler.Enqueue("Segundo informativo.", AlertSeverity.Info, T0.AddSeconds(3));
        Assert.Null(scheduler.TryDequeue(T0.AddSeconds(3), false, false));   // menos de 10 s do informativo anterior
        Assert.NotNull(scheduler.TryDequeue(T0.AddSeconds(12), false, false));
    }

    [Fact]
    public void MensagemVencida_NaoFala()
    {
        var scheduler = new SpeechScheduler();
        scheduler.Enqueue("Bandeira amarela.", AlertSeverity.Important, T0);

        Assert.Null(scheduler.TryDequeue(T0.AddSeconds(40), false, false));
        Assert.Equal(0, scheduler.PendingCount);
    }

    [Fact]
    public void CriticoNaoVence()
    {
        var scheduler = new SpeechScheduler();
        scheduler.Enqueue("Bandeira preta.", AlertSeverity.Critical, T0);

        Assert.NotNull(scheduler.TryDequeue(T0.AddSeconds(120), false, false));
    }

    [Fact]
    public void TextoRepetido_NaoDuplica()
    {
        var scheduler = new SpeechScheduler();
        scheduler.Enqueue("Bandeira amarela.", AlertSeverity.Important, T0);
        scheduler.Enqueue("Bandeira amarela.", AlertSeverity.Important, T0.AddSeconds(1));

        Assert.Equal(1, scheduler.PendingCount);
    }
}
