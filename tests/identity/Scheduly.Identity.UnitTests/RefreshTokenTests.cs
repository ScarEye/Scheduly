using Scheduly.Identity.Domain;

namespace Scheduly.Identity.UnitTests;

public sealed class RefreshTokenTests
{
    [Fact]
    public void A_revoked_token_is_not_active_and_stays_revoked()
    {
        var now = DateTimeOffset.Parse("2026-12-10T12:00:00Z");
        var token = RefreshToken.Issue(Guid.NewGuid(), Guid.NewGuid(), null, "hash", now, now.AddDays(1));

        Assert.True(token.IsActive(now.AddMinutes(1)));

        token.Revoke(now.AddMinutes(2));
        token.Revoke(now.AddMinutes(3));

        Assert.True(token.WasRevoked);
        Assert.False(token.IsActive(now.AddMinutes(4)));
        Assert.Equal(now.AddMinutes(2), token.RevokedAt);
    }

    [Fact]
    public void Platform_admin_membership_has_no_business()
    {
        var membership = Membership.Create(Guid.NewGuid(), null, MembershipRole.PlatformAdmin);

        Assert.Null(membership.BusinessId);
        Assert.Equal(MembershipRole.PlatformAdmin, membership.Role);
        Assert.Throws<ArgumentException>(() => Membership.Create(Guid.NewGuid(), Guid.NewGuid(), MembershipRole.PlatformAdmin));
        Assert.Throws<ArgumentException>(() => Membership.Create(Guid.NewGuid(), null, MembershipRole.BusinessOwner));
    }
}
