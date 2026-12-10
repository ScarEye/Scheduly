using Scheduly.BuildingBlocks.Application;
using Scheduly.Identity.Application.Accounts;

namespace Scheduly.Identity.Application.Sessions;

public sealed class Logout(IRefreshTokenStore refreshTokens, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            var stored = await refreshTokens.FindByHashAsync(SecretTokens.Hash(refreshToken.Trim()), cancellationToken);
            if (stored is not null)
            {
                stored.Revoke(time.GetUtcNow());
                await refreshTokens.SaveChangesAsync(cancellationToken);
            }
        }

        return Result.Success();
    }
}
