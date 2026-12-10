namespace Scheduly.Business.Domain;

public static class SlugRules
{
    public const int MinimumLength = 3;
    public const int MaximumLength = 63;

    public static readonly string[] Reserved =
    [
        "admin",
        "api",
        "app",
        "www",
        "dashboard",
        "public",
        "identity",
        "auth",
        "assets",
    ];

    public static bool TryNormalize(string? input, out string slug, out string error)
    {
        slug = string.Empty;
        if (string.IsNullOrWhiteSpace(input))
        {
            error = "Slug is required.";
            return false;
        }

        slug = input.Trim().ToLowerInvariant();
        if (slug.Length < MinimumLength || slug.Length > MaximumLength)
        {
            error = $"Slug must be {MinimumLength} to {MaximumLength} characters.";
            return false;
        }

        if (!IsShapeValid(slug))
        {
            error = "Slug may contain lowercase letters, digits, and single hyphens.";
            return false;
        }

        if (Reserved.Contains(slug, StringComparer.Ordinal))
        {
            error = "Slug is reserved.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool IsShapeValid(string slug)
    {
        var previousHyphen = false;
        foreach (var character in slug)
        {
            var allowed = character is >= 'a' and <= 'z' or >= '0' and <= '9' || character == '-';
            if (!allowed)
            {
                return false;
            }

            if (character == '-')
            {
                if (previousHyphen)
                {
                    return false;
                }

                previousHyphen = true;
            }
            else
            {
                previousHyphen = false;
            }
        }

        return slug[0] != '-' && slug[^1] != '-';
    }
}
