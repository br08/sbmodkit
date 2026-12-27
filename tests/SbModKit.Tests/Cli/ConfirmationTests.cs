using SbModKit.Cli;

namespace SbModKit.Tests.Cli;

/// <summary>A confirmação da linha de comando: sem ela, ou com o jogo aberto, nada muda na pasta do jogo.</summary>
public class ConfirmationTests
{
    private const string Code = "a1b2c3";

    [Theory]
    [InlineData(Code, false, true)]
    [InlineData(Code, true, false)]
    [InlineData("outro", false, false)]
    public async Task O_codigo_do_plano_so_vale_com_o_jogo_fechado(string given, bool isGameRunning, bool expected) =>
        Assert.Equal(expected, await Confirmation.IsGivenAsync(given, Code, "", ask: null, () => Task.FromResult(isGameRunning)));

    [Fact]
    public async Task Sem_terminal_e_sem_codigo_nada_e_confirmado() =>
        Assert.False(await Confirmation.IsGivenAsync(null, Code, "", ask: null, () => Task.FromResult(false)));

    [Fact]
    public async Task Com_o_jogo_aberto_pergunta_de_novo_e_olha_outra_vez()
    {
        var answers = new Queue<string>(["sim", "SIM ", "sim"]);
        var running = new Queue<bool>([true, true, false]);

        Assert.True(await Confirmation.IsGivenAsync(null, Code, "", answers.Dequeue, () => Task.FromResult(running.Dequeue())));
        Assert.Empty(answers);
        Assert.Empty(running);
    }

    [Theory]
    [InlineData("")]
    [InlineData("não")]
    public async Task Da_para_desistir_depois_do_aviso(string answer)
    {
        var answers = new Queue<string>(["sim", answer]);

        Assert.False(await Confirmation.IsGivenAsync(null, Code, "", answers.Dequeue, () => Task.FromResult(true)));
        Assert.Empty(answers);
    }
}
