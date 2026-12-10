using System.Globalization;

namespace Scheduly.Catalog.Domain;

public static class CurrencyCodes
{
    private static readonly Lazy<HashSet<string>> Known = new(Load);

    public static bool IsKnown(string code)
    {
        return code.Length == 3 && Known.Value.Contains(code.ToUpperInvariant());
    }

    private static HashSet<string> Load()
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            try
            {
                codes.Add(new RegionInfo(culture.Name).ISOCurrencySymbol);
            }
            catch (ArgumentException)
            {
            }
        }

        return codes;
    }
}
