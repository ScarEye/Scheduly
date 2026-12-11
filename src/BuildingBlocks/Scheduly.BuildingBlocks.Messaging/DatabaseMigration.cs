using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Scheduly.BuildingBlocks.Messaging;

public static class DatabaseMigration
{
    public const string ApplyMigrationsKey = "Database:ApplyMigrations";

    public static bool ShouldApply(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration[ApplyMigrationsKey];
        if (bool.TryParse(configured, out var apply))
        {
            return apply;
        }

        return environment.EnvironmentName is "Development" or "Docker" or "Testing";
    }
}
