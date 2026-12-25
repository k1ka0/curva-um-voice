using iRacingAssist.Core.Config;

namespace iRacingAssist.Tests;

public class PttBindingTests
{
    [Fact]
    public void Padrao_EhCtrlShiftE()
    {
        var binding = PttBinding.Default;

        Assert.Equal(PttKind.Key, binding.Kind);
        Assert.Equal(0x45, binding.VirtualKey);
        Assert.True(binding.Ctrl);
        Assert.True(binding.Shift);
        Assert.Equal("Ctrl+Shift+E", binding.Display);
    }

    [Fact]
    public void TeclaSimples_VaiEVolta()
    {
        var binding = PttBinding.Key(0x79, "F10");

        var parsed = PttBinding.Parse(binding.Serialize());

        Assert.Equal(binding, parsed);
        Assert.Equal("F10", parsed.Display);
        Assert.True(parsed.MatchesKey(0x79, false, false, false, false));
        Assert.False(parsed.MatchesKey(0x79, true, false, false, false));   // Ctrl junto nao casa
    }

    [Fact]
    public void CombinacaoComModificadores_VaiEVolta()
    {
        var binding = PttBinding.Key(0x45, "E", ctrl: true, shift: true, alt: true, win: false);

        var parsed = PttBinding.Parse(binding.Serialize());

        Assert.Equal(binding, parsed);
        Assert.Equal("Ctrl+Shift+Alt+E", parsed.Display);
        Assert.False(parsed.MatchesKey(0x45, true, true, false, false));
    }

    [Fact]
    public void BotaoDoVolante_VaiEVolta()
    {
        var binding = PttBinding.Joystick("Logitech G29 Driving Force Racing Wheel", 0, 5);

        var parsed = PttBinding.Parse(binding.Serialize());

        Assert.Equal(PttKind.Joystick, parsed.Kind);
        Assert.Equal(0, parsed.JoystickIndex);
        Assert.Equal(5, parsed.Button);
        Assert.Equal("Logitech G29 Driving Force Racing Wheel", parsed.JoystickName);
        Assert.Equal("Botão 6 — Logitech G29 Driving Force Racing Wheel", parsed.Display);
        Assert.False(parsed.MatchesKey(0x45, true, true, false, false));
    }

    [Fact]
    public void NomeDoVolanteComBarra_NaoQuebraASerializacao()
    {
        var binding = PttBinding.Joystick("Wheel | Pro", 1, 0);

        var parsed = PttBinding.Parse(binding.Serialize());

        Assert.Equal(PttKind.Joystick, parsed.Kind);
        Assert.Equal(0, parsed.Button);
        Assert.Equal("Wheel   Pro", parsed.JoystickName);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("lixo")]
    [InlineData("key|abc|E|")]
    [InlineData("joy|x|1|Nada")]
    [InlineData("outro|1|2|3")]
    public void EntradasInvalidas_ViramNenhuma(string? raw)
    {
        var parsed = PttBinding.Parse(raw);

        Assert.Equal(PttKind.None, parsed.Kind);
        Assert.Equal("não definido", parsed.Display);
        Assert.Equal("", parsed.Serialize());
    }
}
