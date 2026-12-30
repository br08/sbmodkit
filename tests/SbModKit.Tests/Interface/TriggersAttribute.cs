using System.Reflection;
using Xunit.v3;

namespace SbModKit.Tests.Interface;

/// <summary>
/// Diz que o teste aciona, na janela, estas partes de uma tela: um comando, um evento ou uma marca de estado, com o nome
/// que têm no layout. No fim do teste, falha se alguma não foi acionada: chamar o comando pelo modelo não conta.
/// Se o teste confere mesmo o que o clique fez, ou a aparência da marca, só quem o lê sabe.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal sealed class TriggersAttribute(string view, params string[] names) : BeforeAfterTestAttribute
{
    public IEnumerable<string> Parts => names.Select(n => LayoutParts.Key(view, n));

    public override void Before(MethodInfo methodUnderTest, IXunitTest test) => Triggered.Start(test.UniqueID);

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        var seen = Triggered.Of(test.UniqueID);
        var missing = Parts.Where(p => !seen.Contains(p)).ToList();
        Assert.True(missing.Count == 0, $"O teste diz que aciona, mas não acionou na janela: {string.Join(", ", missing)}. Acionou: {string.Join(", ", seen.Order(StringComparer.Ordinal))}");
    }
}
