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

    [Fact]
    public void Tenant_databases_register_a_global_filter()
    {
        string[] files =
        [
            "src/Services/Business/Scheduly.Business.Infrastructure/Persistence/SchedulyBusinessDbContext.cs",
            "src/Services/Employee/Scheduly.Employee.Infrastructure/Persistence/SchedulyEmployeeDbContext.cs",
            "src/Services/Catalog/Scheduly.Catalog.Infrastructure/Persistence/SchedulyCatalogDbContext.cs",
            "src/Services/Appointment/Scheduly.Appointment.Infrastructure/Persistence/SchedulyAppointmentDbContext.cs",
            "src/Services/Availability/Scheduly.Availability.Infrastructure/Persistence/SchedulyAvailabilityDbContext.cs",
            "src/Services/Notification/Scheduly.Notification.Infrastructure/Persistence/SchedulyNotificationDbContext.cs",
        ];

        foreach (var relative in files)
        {
            var text = File.ReadAllText(Path.Combine(FindRepositoryRoot(), relative));
            Assert.Contains("HasQueryFilter", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Checked_in_settings_do_not_point_at_a_production_host()
    {
        var root = FindRepositoryRoot();
        var gitignore = File.ReadAllText(Path.Combine(root, ".gitignore"));
        Assert.Contains(".env", gitignore, StringComparison.Ordinal);

        foreach (var file in Directory.GetFiles(Path.Combine(root, "src"), "appsettings*.json", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("database.windows.net", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("vault.azure.net", text, StringComparison.OrdinalIgnoreCase);
        }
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
