namespace SbModKit.App.ViewModels;

/// <summary>Como os conflitos se dividem em rodas e onde cada um fica nela.</summary>
public static class WheelLayout
{
    /// <summary>Quantos conflitos cabem numa roda.</summary>
    public const int Limit = 12;

    /// <summary>Quantos pontos uma roda mostra. O número certo de mudanças fica no centro.</summary>
    public const int MostDots = 24;

    /// <summary>O lado do quadrado em que cabe um hexágono, com o anel do escolhido.</summary>
    public const double Cell = 52;

    /// <summary>O menor lado de uma roda.</summary>
    public const double Smallest = 340;

    /// <summary>A que distância do centro ficam os hexágonos, em partes do raio.</summary>
    public const double Orbit = 0.66;

    /// <summary>O círculo do meio, com o nome da tabela.</summary>
    public const double Hub = 0.4;

    /// <summary>
    /// Divide uma tabela no menor número de rodas de até <see cref="Limit"/>. Os da mesma família ficam juntos, se couberem numa roda
    /// que ainda tem lugar para todos; se não, ocupam o que sobra nas outras.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<T>> Split<T>(IReadOnlyList<T> items, Func<T, string> familyOf)
    {
        var families = items.GroupBy(familyOf, StringComparer.OrdinalIgnoreCase).Select((f, order) => (Items: f.ToList(), Order: order)).ToList();
        var wheels = Enumerable.Range(0, (items.Count + Limit - 1) / Limit).Select(_ => new List<(T Item, int Order)>()).ToList();
        // As maiores primeiro: as pequenas cabem no que elas deixam.
        foreach (var (members, order) in families.OrderByDescending(f => f.Items.Count))
        {
            var rest = members.AsEnumerable();
            while (rest.Any())
            {
                var wheel = wheels.Find(w => w.Count + rest.Count() <= Limit) ?? wheels.MinBy(w => w.Count)!;
                var room = Limit - wheel.Count;
                wheel.AddRange(rest.Take(room).Select(i => (i, order)));
                rest = rest.Skip(room);
            }
        }
        return [.. wheels.OrderBy(w => w.Min(i => i.Order)).Select(w => w.OrderBy(i => i.Order).Select(i => i.Item).ToList())];
    }

    /// <summary>Para que lado fica um de vários, em radianos. O primeiro fica no alto, e os outros seguem no sentido do relógio.</summary>
    public static double AngleOf(int index, int count) => 2 * Math.PI * index / count;

    /// <summary>O centro de um hexágono, a partir do centro da roda.</summary>
    /// <param name="side">O lado do quadrado da roda.</param>
    public static (double X, double Y) PlaceOf(int index, int count, double side)
    {
        var (angle, reach) = (AngleOf(index, count), side / 2 * Orbit);
        return (Math.Sin(angle) * reach, -Math.Cos(angle) * reach);
    }
}
