using iRacingAssist.Desktop.Services;

namespace iRacingAssist.Tests;

public class JoystickInputTests
{
    [Fact]
    public void ListaDeJoysticks_NaoLancaExcecao()
    {
        var joysticks = JoystickInput.List();

        Assert.NotNull(joysticks);
        Assert.All(joysticks, j => Assert.True(j.Index >= 0 && j.Name.Length > 0));
    }

    [Fact]
    public void LeituraDeBotoes_PosicaoInvalida_DevolveZero()
    {
        Assert.Equal(0u, JoystickInput.ReadButtons(15));
    }
}
