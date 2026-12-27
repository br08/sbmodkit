using System.Collections.Concurrent;

namespace SbModKit.Tests.Support;

/// <summary>
/// Centenas de instalações sorteadas, várias ao mesmo tempo. No Windows, uma depois da outra levaria minutos: cada operação
/// num caminho com <c>~</c>, como o de <c>~mods</c>, vai ao disco para ver se é um nome curto.
/// </summary>
internal static class RandomInstalls
{
    /// <summary>Um limite só para todos os testes que sorteiam, que rodam juntos: sobra processador para os das telas.</summary>
    private static readonly ParallelOptions Options = new()
    {
        TaskScheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, Math.Max(2, Environment.ProcessorCount)).ConcurrentScheduler,
    };

    /// <typeparam name="T">A classe do teste: cada uma tem a sua pasta, e uma instalação não vê a outra.</typeparam>
    /// <param name="run">Sorteia a instalação desta semente e a testa. Nulo se não havia nada a mudar nela.</param>
    /// <returns>O que houve em cada uma em que algo mudou, sem ordem.</returns>
    public static IReadOnlyCollection<TCase> Run<T, TCase>(int count, Func<T, int, TCase?> run)
        where T : IDisposable, new()
        where TCase : struct
    {
        var cases = new ConcurrentBag<TCase>();
        Parallel.For(0, count, Options, () => new T(), (seed, _, test) =>
        {
            try
            {
                if (run(test, seed) is { } found) cases.Add(found);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"Semente {seed}: {e.Message}", e);
            }
            return test;
        }, test => test.Dispose());
        return cases;
    }
}
