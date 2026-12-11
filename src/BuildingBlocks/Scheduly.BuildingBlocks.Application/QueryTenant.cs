namespace Scheduly.BuildingBlocks.Application;

public interface IQueryTenant
{
    Guid BusinessId { get; }

    void Use(Guid businessId);
}

public sealed class QueryTenant : IQueryTenant
{
    public Guid BusinessId { get; private set; }

    public void Use(Guid businessId) => BusinessId = businessId;
}
