using System.Reflection;
using System.Xml.Linq;
using Xunit;

namespace Scheduly.ArchitectureTests;

public sealed class DependencyRulesTests
{
    private static readonly string[] DomainAssemblies =
    [
        "Scheduly.Identity.Domain",
        "Scheduly.Business.Domain",
        "Scheduly.Employee.Domain",
        "Scheduly.Catalog.Domain",
        "Scheduly.Availability.Domain",
        "Scheduly.Appointment.Domain",
        "Scheduly.Notification.Domain",
    ];

    public static TheoryData<string> DomainAssemblyNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in DomainAssemblies)
        {
            data.Add(name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(DomainAssemblyNames))]
    public void Domain_does_not_reference_infrastructure_or_aspnet(string assemblyName)
    {
        var assembly = Assembly.Load(assemblyName);
        var referenced = assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty).ToArray();

        Assert.DoesNotContain(referenced, name => name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        Assert.DoesNotContain(referenced, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assert.DoesNotContain(referenced, name => name.Contains("Infrastructure", StringComparison.Ordinal));
        Assert.DoesNotContain(referenced, name => name.Contains(".Api", StringComparison.Ordinal));
    }

    [Fact]
    public void Domain_projects_have_no_project_references()
    {
        foreach (var project in FindProjects("*.Domain.csproj"))
        {
            var references = ProjectReferences(project);
            Assert.Empty(references);
        }
    }

    [Fact]
    public void Services_do_not_reference_each_other()
    {
        var serviceRoot = Path.Combine(FindRepositoryRoot(), "src", "Services");
        var projects = Directory.GetFiles(serviceRoot, "*.csproj", SearchOption.AllDirectories);

        foreach (var project in projects)
        {
            var owner = ServiceName(project);
            foreach (var reference in ProjectReferences(project))
            {
                var normalized = reference.Replace('\\', '/');
                foreach (var other in DomainAssemblies.Select(name => name.Split('.')[1]))
                {
                    if (string.Equals(other, owner, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    Assert.DoesNotContain($"Scheduly.{other}.", normalized, StringComparison.Ordinal);
                }
            }
        }
    }

    [Fact]
    public void Gateway_routes_are_configuration()
    {
        var gateway = Path.Combine(FindRepositoryRoot(), "src", "ApiGateway", "Scheduly.ApiGateway", "appsettings.json");
        var json = File.ReadAllText(gateway);
        string[] paths =
        [
            "/api/identity/",
            "/api/businesses/",
            "/api/employees/",
            "/api/services/",
            "/api/availability/",
            "/api/appointments/",
            "/api/notifications/",
            "/api/admin/",
            "/api/public/",
        ];

        foreach (var path in paths)
        {
            Assert.Contains(path, json, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("/internal/", json, StringComparison.Ordinal);
    }

    private static IEnumerable<string> FindProjects(string pattern)
    {
        return Directory.GetFiles(Path.Combine(FindRepositoryRoot(), "src"), pattern, SearchOption.AllDirectories);
    }

    private static IEnumerable<string> ProjectReferences(string projectPath)
    {
        var document = XDocument.Load(projectPath);
        return document.Descendants()
            .Where(element => element.Name.LocalName == "ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? string.Empty)
            .Where(value => value.Length > 0);
    }

    private static string ServiceName(string projectPath)
    {
        var services = Path.Combine(FindRepositoryRoot(), "src", "Services");
        var relative = Path.GetRelativePath(services, projectPath);
        return relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
    }

    private static string FindRepositoryRoot()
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
}
