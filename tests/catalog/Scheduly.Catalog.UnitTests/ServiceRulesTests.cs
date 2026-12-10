using Scheduly.Catalog.Domain;

namespace Scheduly.Catalog.UnitTests;

public sealed class ServiceRulesTests
{
    [Fact]
    public void FlexibleGrid_RejectsDurationOffStep()
    {
        var created = ServiceOffering.TryCreate(
            Guid.NewGuid(),
            "Color",
            null,
            DurationMode.Flexible,
            null,
            45,
            120,
            15,
            0,
            0,
            PriceMode.PerStep,
            1500,
            "SEK",
            true,
            out var service,
            out var error);

        Assert.True(created, error);
        Assert.NotNull(service);
        Assert.False(service!.TryAcceptDuration(50, out var rejected));
        Assert.Contains("grid", rejected, StringComparison.OrdinalIgnoreCase);
        Assert.True(service.TryAcceptDuration(60, out _));
    }

    [Fact]
    public void FixedService_RejectsMissingDuration()
    {
        var created = ServiceOffering.TryCreate(
            Guid.NewGuid(),
            "Haircut",
            null,
            DurationMode.Fixed,
            null,
            null,
            null,
            null,
            0,
            0,
            PriceMode.Fixed,
            2500,
            "SEK",
            true,
            out _,
            out var error);

        Assert.False(created);
        Assert.Contains("duration", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PriceMode_RejectsMissingPerStepAmount()
    {
        var created = ServiceOffering.TryCreate(
            Guid.NewGuid(),
            "Color",
            null,
            DurationMode.Flexible,
            null,
            45,
            120,
            15,
            0,
            0,
            PriceMode.PerStep,
            null,
            "SEK",
            true,
            out _,
            out var error);

        Assert.False(created);
        Assert.Contains("per-step", error, StringComparison.OrdinalIgnoreCase);
    }
}
