namespace Scheduly.Identity.Domain;

public sealed class EmployeeInvitation
{
    private EmployeeInvitation()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid BusinessId { get; private set; }

    public string Email { get; private set; } = string.Empty;

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static EmployeeInvitation Issue(
        Guid userId,
        Guid businessId,
        string email,
        string tokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        if (userId == Guid.Empty || businessId == Guid.Empty)
        {
            throw new ArgumentException("User and business are required.");
        }

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(tokenHash))
        {
            throw new ArgumentException("Email and token are required.");
        }

        if (expiresAt <= createdAt)
        {
            throw new ArgumentException("Invitation expiry must be after it is issued.");
        }

        return new EmployeeInvitation
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BusinessId = businessId,
            Email = email.Trim().ToLowerInvariant(),
            TokenHash = tokenHash,
            CreatedAt = createdAt,
            ExpiresAt = expiresAt,
        };
    }

    public void Consume(DateTimeOffset now)
    {
        ConsumedAt = now;
    }
}
