using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Business.Application;
using Scheduly.Business.Infrastructure.Identity;
using Scheduly.Business.Infrastructure.Persistence;

namespace Scheduly.Business.Infrastructure;

public static class BusinessInfrastructure
{
    public static IServiceCollection AddBusinessInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Database is required.");
        }

        services.Configure<BookingPolicyDefaults>(configuration.GetSection("BookingPolicies"));
        services.AddSingleton(provider => provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<BookingPolicyDefaults>>().Value);
        services.AddDbContext<SchedulyBusinessDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IBusinessRepository, BusinessRepository>();
        services.AddScoped<IBusinessChangeLog, BusinessChangeLog>();
        services.AddOutboxDispatcher(configuration);
        services.AddHttpClient<IIdentityDirectory, IdentityDirectoryClient>((_, client) =>
        {
            var baseUrl = configuration["Identity:BaseUrl"];
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new InvalidOperationException("Identity:BaseUrl is required.");
            }

            if (!baseUrl.EndsWith('/'))
            {
                baseUrl += "/";
            }

            client.BaseAddress = new Uri(baseUrl);
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        return services;
    }

    public static async Task PrepareBusinessAsync(IServiceProvider services)
    {
        if (!DatabaseMigration.ShouldApply(services.GetRequiredService<IConfiguration>(), services.GetRequiredService<IHostEnvironment>()))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyBusinessDbContext>();
        await db.Database.MigrateAsync();
    }
}
