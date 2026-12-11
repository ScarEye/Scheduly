using System.Text.RegularExpressions;
using Xunit;

namespace Scheduly.ArchitectureTests;

public sealed class EndpointCatalogTests
{
    private static readonly Regex RouteRegex = new(@"\[Route\(""([^""]*)""\)\]", RegexOptions.Compiled);

    private static readonly Regex HttpRegex = new(@"\[Http(Get|Post|Put|Delete|Patch)(?:\(""([^""]*)""\))?\]", RegexOptions.Compiled);

    private static readonly Regex MapRegex = new(@"\.Map(Get|Post|Put|Delete|Patch)\(""([^""]+)""", RegexOptions.Compiled);

    private static readonly Regex HealthRegex = new(@"MapHealthChecks\(""([^""]+)""", RegexOptions.Compiled);

    [Fact]
    public void Every_http_endpoint_is_classified()
    {
        var root = RepositoryRoot();
        var discovered = Discover(root);
        var catalog = ReadCatalog(root);
        var discoveredKeys = discovered.Select(endpoint => endpoint.Key).OrderBy(key => key, StringComparer.Ordinal).ToArray();
        var catalogKeys = catalog.Select(endpoint => endpoint.Key).OrderBy(key => key, StringComparer.Ordinal).ToArray();

        Assert.Equal(string.Join('\n', catalogKeys), string.Join('\n', discoveredKeys));
    }

    [Fact]
    public void Every_tenant_endpoint_names_a_test_that_exists()
    {
        var root = RepositoryRoot();
        var tests = string.Join(
            '\n',
            Directory.GetFiles(Path.Combine(root, "tests"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));

        foreach (var endpoint in ReadCatalog(root).Where(endpoint => endpoint.Class == "tenant"))
        {
            Assert.False(string.IsNullOrWhiteSpace(endpoint.Test), $"{endpoint.Key} has no isolation test.");
            var method = endpoint.Test!.Split('.')[^1];
            Assert.Contains(method, tests, StringComparison.Ordinal);
        }
    }

    private static IReadOnlyList<CatalogEntry> ReadCatalog(string root)
    {
        var path = Path.Combine(root, "tests", "architecture", "Scheduly.ArchitectureTests", "endpoints.txt");
        return File.ReadAllLines(path)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line =>
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                Assert.True(parts.Length is 3 or 4, line);
                return new CatalogEntry($"{parts[0]} {parts[1]}", parts[2], parts.Length == 4 ? parts[3] : null);
            })
            .ToArray();
    }

    private static IReadOnlyList<DiscoveredEndpoint> Discover(string root)
    {
        var found = new List<DiscoveredEndpoint>();
        var source = Path.Combine(root, "src");
        foreach (var file in Directory.GetFiles(source, "*Controller.cs", SearchOption.AllDirectories))
        {
            found.AddRange(ReadController(File.ReadAllText(file)));
        }

        foreach (var file in Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (Match match in MapRegex.Matches(text))
            {
                found.Add(new DiscoveredEndpoint(match.Groups[1].Value.ToUpperInvariant(), Normalize(match.Groups[2].Value)));
            }

            foreach (Match match in HealthRegex.Matches(text))
            {
                found.Add(new DiscoveredEndpoint("GET", Normalize(match.Groups[1].Value)));
            }
        }

        return found
            .GroupBy(endpoint => endpoint.Key)
            .Select(group => group.First())
            .OrderBy(endpoint => endpoint.Key, StringComparer.Ordinal)
            .ToArray();
    }

    private static IEnumerable<DiscoveredEndpoint> ReadController(string text)
    {
        string? pendingRoute = null;
        string? classRoute = null;
        var depth = 0;
        var lines = text.Split('\n');
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (depth == 0)
            {
                var route = RouteRegex.Match(line);
                if (route.Success)
                {
                    pendingRoute = route.Groups[1].Value;
                }

                if (line.Contains(" class ", StringComparison.Ordinal) && line.Contains("Controller", StringComparison.Ordinal))
                {
                    classRoute = pendingRoute;
                }
            }

            if (depth == 1 && classRoute is not null)
            {
                var http = HttpRegex.Match(line);
                if (http.Success)
                {
                    var method = http.Groups[1].Value.ToUpperInvariant();
                    var template = http.Groups[2].Success ? http.Groups[2].Value : string.Empty;
                    yield return new DiscoveredEndpoint(method, Combine(classRoute, template));
                }
            }

            var wasInside = depth > 0;
            depth += line.Count(character => character == '{');
            depth -= line.Count(character => character == '}');
            if (depth < 0)
            {
                depth = 0;
            }

            if (wasInside && depth == 0)
            {
                classRoute = null;
            }
        }
    }

    private static string Combine(string prefix, string template)
    {
        var left = prefix.Trim('/');
        var right = template.Trim('/');
        return Normalize(string.IsNullOrEmpty(right) ? left : $"{left}/{right}");
    }

    private static string Normalize(string path) => path.StartsWith('/') ? path : "/" + path;

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Scheduly.sln")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Scheduly.sln was not found.");
    }

    private sealed record DiscoveredEndpoint(string Method, string Path)
    {
        public string Key => $"{Method} {Path}";
    }

    private sealed record CatalogEntry(string Key, string Class, string? Test);
}
