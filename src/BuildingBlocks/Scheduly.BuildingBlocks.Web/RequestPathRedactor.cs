namespace Scheduly.BuildingBlocks.Web;

public static class RequestPathRedactor
{
    private const string Marker = "/api/public/appointments/";

    public static string Redact(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "/";
        }

        var index = path.IndexOf(Marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return path;
        }

        var start = index + Marker.Length;
        if (start >= path.Length)
        {
            return path;
        }

        var end = path.IndexOf('/', start);
        if (end < 0)
        {
            end = path.Length;
        }

        return string.Concat(path.AsSpan(0, start), "{token}", path.AsSpan(end));
    }
}
