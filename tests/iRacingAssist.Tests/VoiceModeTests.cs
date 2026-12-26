using iRacingAssist.Core.Alerts;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Config;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Tests;

/// <summary>Modo de voz (silencio / so nas retas / normal): comandos, fila de fala e deteccao de reta.</summary>
public class VoiceModeTests
{
    [Theory]
    [InlineData("silêncio", VoiceCommand.Mute)]
    [InlineData("para de falar", VoiceCommand.Mute)]
    [InlineData("cala a boca", VoiceCommand.Mute)]
    [InlineData("fica quieto", VoiceCommand.Mute)]
    [InlineData("não fala mais", VoiceCommand.Mute)]
    [InlineData("desliga a voz", VoiceCommand.Mute)]
    [InlineData("fala só nas retas", VoiceCommand.StraightsOnly)]
    [InlineData("só nas retas", VoiceCommand.StraightsOnly)]
    [InlineData("fala somente nas retas", VoiceCommand.StraightsOnly)]
    [InlineData("volta a falar", VoiceCommand.Normal)]
    [InlineData("pode falar", VoiceCommand.Normal)]
    [InlineData("fala normal", VoiceCommand.Normal)]
    [InlineData("desmuta", VoiceCommand.Normal)]
    [InlineData("mostra a legenda", VoiceCommand.ShowOverlay)]
    [InlineData("liga a legenda", VoiceCommand.ShowOverlay)]
    [InlineData("mostra o overlay", VoiceCommand.ShowOverlay)]
    [InlineData("esconde a legenda", VoiceCommand.HideOverlay)]
    [InlineData("tira a legenda", VoiceCommand.HideOverlay)]
    [InlineData("desliga a legenda", VoiceCommand.HideOverlay)]
    public void ComandosDeVoz(string text, VoiceCommand expected)
    {
        Assert.Equal(expected, VoiceCommandParser.Parse(text));
    }

    [Theory]
    [InlineData("quanto combustível eu tenho")]
    [InlineData("coloca 30 litros no box")]
    [InlineData("mudou o carro na curva")]
    [InlineData("")]
    public void NaoEhComandoDeVoz(string text)
    {
        Assert.Equal(VoiceCommand.None, VoiceCommandParser.Parse(text));
    }

    [Fact]
    public void CatalogoTemOsComandosDeVoz()
    {
        var data = CommandCatalog.Build();
        Assert.Equal(3, data.VoiceCommands.Count);
        Assert.Equal(3, data.VoiceCommands.Count(v => VoiceCommandParser.Parse(v.Phrase) != VoiceCommand.None));
    }

    [Fact]
    public void NoSilencioSoPassaCritico()
    {
        var scheduler = new SpeechScheduler();
        var t = DateTimeOffset.Now;
        scheduler.Enqueue("Combustível para mais duas voltas.", AlertSeverity.Important, t);
        scheduler.Enqueue("Você completou a meta.", AlertSeverity.Info, t);
        scheduler.Enqueue("Carro parado à frente!", AlertSeverity.Critical, t);

        var message = scheduler.TryDequeue(t.AddSeconds(1), false, false, SpeechMode.Mute, isStraight: true);

        Assert.NotNull(message);
        Assert.Equal("Carro parado à frente!", message!.Text);
        Assert.Equal(0, scheduler.PendingCount);   // importante/info foram descartados
    }

    [Fact]
    public void NoSilencioSemAvisosCriticosNaoFalaNada()
    {
        var scheduler = new SpeechScheduler();
        var t = DateTimeOffset.Now;
        scheduler.Enqueue("Carro parado à frente!", AlertSeverity.Critical, t);
        scheduler.Enqueue("Combustível para mais duas voltas.", AlertSeverity.Important, t);

        var message = scheduler.TryDequeue(t.AddSeconds(1), false, false, SpeechMode.Mute, isStraight: true, criticalAllowedInMute: false);

        Assert.Null(message);
        Assert.Equal(0, scheduler.PendingCount);
    }

    [Fact]
    public void SoNasRetasSeguraImportanteAteARetaECriticoFalaNaHora()
    {
        var scheduler = new SpeechScheduler();
        var t = DateTimeOffset.Now;
        scheduler.Enqueue("Carro lento à frente, 120 metros.", AlertSeverity.Important, t);

        Assert.Null(scheduler.TryDequeue(t.AddSeconds(1), false, false, SpeechMode.StraightsOnly, isStraight: false));
        var onStraight = scheduler.TryDequeue(t.AddSeconds(1.5), false, false, SpeechMode.StraightsOnly, isStraight: true);
        Assert.Equal("Carro lento à frente, 120 metros.", onStraight!.Text);

        var critical = new SpeechScheduler();
        critical.Enqueue("Carro à esquerda.", AlertSeverity.Critical, t);
        var spoken = critical.TryDequeue(t.AddSeconds(0.5), driverBusy: true, false, SpeechMode.StraightsOnly, isStraight: false);
        Assert.Equal("Carro à esquerda.", spoken!.Text);   // critico fura o "so nas retas" e a curva/freada

        var info = new SpeechScheduler();
        info.Enqueue("Tudo limpo.", AlertSeverity.Info, t);
        Assert.Null(info.TryDequeue(t.AddSeconds(1), false, false, SpeechMode.StraightsOnly, isStraight: false));
    }

    [Fact]
    public void ModoNormalContinuaIgual()
    {
        var scheduler = new SpeechScheduler();
        var t = DateTimeOffset.Now;
        scheduler.Enqueue("Combustível para mais duas voltas.", AlertSeverity.Important, t);

        // importante em curva/freada espera; fora dela fala
        Assert.Null(scheduler.TryDequeue(t.AddSeconds(1), driverBusy: true, false));
        Assert.NotNull(scheduler.TryDequeue(t.AddSeconds(1.5), driverBusy: false, false));
    }

    private static TelemetrySnapshot Car(
        double steering = 0.02, double throttle = 1.0, double speed = 230,
        bool onTrack = true, bool onPitRoad = false) =>
        TestData.Race(lap: 5) with
        {
            Mode = SourceMode.Demo,
            OnTrack = onTrack,
            OnPitRoad = onPitRoad,
            SteeringRad = steering,
            Throttle = throttle,
            SpeedKmh = speed,
        };

    [Fact]
    public void Reta_PrecisaDeUmSegundoRetoComAcelerador()
    {
        var detector = new StraightDetector();
        var t0 = DateTimeOffset.Now;

        Assert.False(detector.Update(Car(), t0));
        Assert.False(detector.Update(Car(), t0.AddSeconds(0.5)));
        Assert.True(detector.Update(Car(), t0.AddSeconds(1.0)));
        Assert.True(detector.IsStraight);
    }

    [Fact]
    public void Reta_HistereseECurva()
    {
        var detector = new StraightDetector();
        var t0 = DateTimeOffset.Now;
        detector.Update(Car(), t0);
        Assert.True(detector.Update(Car(), t0.AddSeconds(1.0)));

        // volante um pouco virado (0,09) ainda conta como reta (histerese), acelerador parcial tambem
        Assert.True(detector.Update(Car(steering: 0.09, throttle: 0.70, speed: 200), t0.AddSeconds(1.5)));

        // curva de verdade: sai
        Assert.False(detector.Update(Car(steering: 0.25), t0.AddSeconds(2)));
        // para voltar a contar, precisa de 1 s reto de novo
        Assert.False(detector.Update(Car(), t0.AddSeconds(2.5)));
        Assert.False(detector.Update(Car(), t0.AddSeconds(3.2)));
        Assert.True(detector.Update(Car(), t0.AddSeconds(3.6)));
    }

    [Fact]
    public void Reta_NaoValeNoBoxForaDaPistaOuDevagar()
    {
        var detector = new StraightDetector();
        var t0 = DateTimeOffset.Now;

        detector.Update(Car(), t0);
        Assert.False(detector.Update(Car(onPitRoad: true), t0.AddSeconds(1.0)));
        Assert.False(detector.IsStraight);

        detector.Update(Car(), t0.AddSeconds(2));
        Assert.False(detector.Update(Car(speed: 60), t0.AddSeconds(3.5)));
        Assert.False(detector.Update(Car(onTrack: false), t0.AddSeconds(4)));
        Assert.False(detector.Update(Car(throttle: 0.2), t0.AddSeconds(5.5)));
    }

    [Fact]
    public void ConfiguracaoPadrao_MantemCriticosNoSilencio()
    {
        Assert.True(new AppConfig().CriticalAlertsInSilence);
    }
}
