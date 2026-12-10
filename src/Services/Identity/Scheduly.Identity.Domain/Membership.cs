namespace Scheduly.Identity.Domain;

public sealed class Membership
{
    private Membership()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid? BusinessId { get; private set; }

    public MembershipRole Role { get; private set; }

    public MembershipStatus Status { get; private set; }

    public static Membership Create(Guid userId, Guid? businessId, MembershipRole role)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User id is required.", nameof(userId));
        }

        if (role == MembershipRole.PlatformAdmin && businessId is not null)
        {
            throw new ArgumentException("A platform admin membership has no business.", nameof(businessId));
        }

        if (role != MembershipRole.PlatformAdmin && businessId is null)
        {
            throw new ArgumentException("A tenant membership requires a business.", nameof(businessId));
        }

        return new Membership
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BusinessId = businessId,
            Role = role,
            Status = MembershipStatus.Active,
        };
    }
}
