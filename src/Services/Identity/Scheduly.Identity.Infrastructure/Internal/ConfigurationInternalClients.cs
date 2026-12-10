using Microsoft.Extensions.Configuration;
using Scheduly.Identity.Application.Internal;

namespace Scheduly.Identity.Infrastructure.Internal;

public sealed class ConfigurationInternalClients(IConfiguration configuration) : IInternalClients
{
    public InternalClient? Find(string clientId)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return null;
        }

        var section = configuration.GetSection($"InternalAuth:Clients:{clientId}");
        var secret = section["Secret"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            return null;
        }

        var scopes = section.GetSection("Scopes").GetChildren()
            .Select(child => child.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .ToArray();

        return new InternalClient(secret, scopes);
    }
}
