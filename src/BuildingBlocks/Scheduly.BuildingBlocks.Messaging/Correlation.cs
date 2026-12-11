namespace Scheduly.BuildingBlocks.Messaging;

public static class Correlation
{
    private static readonly AsyncLocal<string?> CurrentId = new();

    public static string? Current => CurrentId.Value;

    public static void Set(string? value) => CurrentId.Value = value;
}
