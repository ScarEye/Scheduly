namespace Scheduly.BuildingBlocks.Web;

public static class MigrateCommand
{
    public static bool Requested(string[] args) =>
        args.Contains("--migrate", StringComparer.Ordinal);

    public static void Configure(string[] args)
    {
        if (Requested(args))
        {
            Environment.SetEnvironmentVariable("Database__ApplyMigrations", "true");
        }
    }
}
