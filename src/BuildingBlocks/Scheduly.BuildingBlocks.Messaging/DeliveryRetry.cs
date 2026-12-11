namespace Scheduly.BuildingBlocks.Messaging;

public static class DeliveryRetry
{
    public const int Budget = 3;

    public static bool ShouldDeadLetter(int completedAttempts) => completedAttempts >= Budget;

    public static TimeSpan Delay(int completedAttempts)
    {
        var milliseconds = 200d * Math.Pow(2, Math.Max(0, completedAttempts - 1));
        return TimeSpan.FromMilliseconds(Math.Min(30_000d, milliseconds));
    }

    public static int ReadAttempt(IDictionary<string, object?>? headers)
    {
        if (headers is null || !headers.TryGetValue("x-retry-count", out var value) || value is null)
        {
            return 0;
        }

        return value switch
        {
            byte number => number,
            short number => number,
            int number => number,
            long number => (int)number,
            byte[] bytes when int.TryParse(System.Text.Encoding.UTF8.GetString(bytes), out var parsed) => parsed,
            string text when int.TryParse(text, out var parsed) => parsed,
            _ => 0,
        };
    }
}
