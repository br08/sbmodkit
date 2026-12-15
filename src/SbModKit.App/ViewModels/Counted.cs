namespace SbModKit.App.ViewModels;

internal static class Counted
{
    /// <summary>"1 mod", "3 mods".</summary>
    public static string Of(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
