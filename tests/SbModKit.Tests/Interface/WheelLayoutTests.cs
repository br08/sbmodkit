using SbModKit.App.ViewModels;

namespace SbModKit.Tests.Interface;

/// <summary>Como os conflitos de uma tabela se dividem em rodas, e o lugar de cada um nelas.</summary>
public class WheelLayoutTests
{
    [Fact]
    public void Muitos_conflitos_viram_varias_rodas()
    {
        // Trinta conflitos de sete golpes, embaralhados: nenhuma família tem mais de doze.
        var conflicts = Enumerable.Range(0, 30).Select(i => $"{"ABCDEFG"[i * 11 % 7]}{i}").ToList();

        var wheels = WheelLayout.Split(conflicts, c => c[..1]);

        Assert.Equal(3, wheels.Count);
        Assert.All(wheels, w => Assert.InRange(w.Count, 1, WheelLayout.Limit));
        Assert.Equal(conflicts.Order(StringComparer.Ordinal), wheels.SelectMany(w => w).Order(StringComparer.Ordinal));
        // Os do mesmo golpe ficam juntos, e a linha entre eles não passa por outro.
        Assert.All(wheels, w => Assert.Equal(w.Select(c => c[0]).Distinct().Count(), 1 + w.Zip(w.Skip(1)).Count(p => p.First[0] != p.Second[0])));
        Assert.All(conflicts.GroupBy(c => c[0]), family => Assert.Single(wheels, w => w.Any(c => c[0] == family.Key)));
        Assert.All(wheels, w => AssertApart(w.Count));
    }

    [Fact]
    public void Uma_familia_maior_que_a_roda_se_divide()
    {
        var wheels = WheelLayout.Split([.. Enumerable.Range(0, 14)], _ => "A");

        Assert.Equal([12, 2], wheels.Select(w => w.Count));
        Assert.Equal(Enumerable.Range(0, 14), wheels.SelectMany(w => w));
    }

    /// <summary>Na menor roda, com a maior quantidade, os hexágonos não encostam um no outro nem saem dela.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(WheelLayout.Limit)]
    public void Os_conflitos_nao_se_sobrepoem_na_menor_roda(int count) => AssertApart(count);

    private static void AssertApart(int count)
    {
        var places = Enumerable.Range(0, count).Select(i => WheelLayout.PlaceOf(i, count, WheelLayout.Smallest)).ToList();
        Assert.All(places, p => Assert.True(Math.Sqrt((p.X * p.X) + (p.Y * p.Y)) + (WheelLayout.Cell / 2) < WheelLayout.Smallest / 2));
        for (var i = 0; i < count; i++)
        {
            for (var j = i + 1; j < count; j++)
            {
                var distance = Math.Sqrt(Math.Pow(places[i].X - places[j].X, 2) + Math.Pow(places[i].Y - places[j].Y, 2));
                Assert.True(distance >= WheelLayout.Cell, $"Com {count}, o {i} e o {j} ficam a {distance:0.0}.");
            }
        }
    }
}
