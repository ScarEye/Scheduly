namespace Scheduly.Catalog.Domain;

public enum DurationMode
{
    Fixed = 1,
    Flexible = 2,
}

public enum PriceMode
{
    Fixed = 1,
    PerStep = 2,
}

public sealed class ServiceAssignment
{
    private ServiceAssignment()
    {
    }

    public Guid Id { get; private set; }

    public Guid ServiceId { get; private set; }

    public Guid BusinessId { get; private set; }

    public Guid EmployeeId { get; private set; }

    public static ServiceAssignment Create(Guid serviceId, Guid businessId, Guid employeeId)
    {
        return new ServiceAssignment
        {
            Id = Guid.NewGuid(),
            ServiceId = serviceId,
            BusinessId = businessId,
            EmployeeId = employeeId,
        };
    }
}

public sealed class ServiceOffering
{
    private readonly List<ServiceAssignment> _assignments = [];

    private ServiceOffering()
    {
    }

    public Guid Id { get; private set; }

    public Guid BusinessId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public DurationMode DurationMode { get; private set; }

    public int? DurationMinutes { get; private set; }

    public int? MinMinutes { get; private set; }

    public int? MaxMinutes { get; private set; }

    public int? StepMinutes { get; private set; }

    public int BufferBeforeMinutes { get; private set; }

    public int BufferAfterMinutes { get; private set; }

    public PriceMode PriceMode { get; private set; }

    public int AmountMinor { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public IReadOnlyList<ServiceAssignment> Assignments => _assignments;

    public static bool TryCreate(
        Guid businessId,
        string name,
        string? description,
        DurationMode durationMode,
        int? durationMinutes,
        int? minMinutes,
        int? maxMinutes,
        int? stepMinutes,
        int bufferBeforeMinutes,
        int bufferAfterMinutes,
        PriceMode priceMode,
        int? amountMinor,
        string currency,
        bool isActive,
        out ServiceOffering? service,
        out string error)
    {
        service = null;
        if (!TryValidate(
                businessId,
                name,
                description,
                durationMode,
                durationMinutes,
                minMinutes,
                maxMinutes,
                stepMinutes,
                bufferBeforeMinutes,
                bufferAfterMinutes,
                priceMode,
                amountMinor,
                currency,
                out var cleanedName,
                out var cleanedDescription,
                out var cleanedCurrency,
                out var amount,
                out error))
        {
            return false;
        }

        service = new ServiceOffering
        {
            Id = Guid.NewGuid(),
            BusinessId = businessId,
            Name = cleanedName,
            Description = cleanedDescription,
            DurationMode = durationMode,
            DurationMinutes = durationMode == DurationMode.Fixed ? durationMinutes : null,
            MinMinutes = durationMode == DurationMode.Flexible ? minMinutes : null,
            MaxMinutes = durationMode == DurationMode.Flexible ? maxMinutes : null,
            StepMinutes = durationMode == DurationMode.Flexible ? stepMinutes : null,
            BufferBeforeMinutes = bufferBeforeMinutes,
            BufferAfterMinutes = bufferAfterMinutes,
            PriceMode = priceMode,
            AmountMinor = amount,
            Currency = cleanedCurrency,
            IsActive = isActive,
        };
        return true;
    }

    public bool TryUpdate(
        string name,
        string? description,
        DurationMode durationMode,
        int? durationMinutes,
        int? minMinutes,
        int? maxMinutes,
        int? stepMinutes,
        int bufferBeforeMinutes,
        int bufferAfterMinutes,
        PriceMode priceMode,
        int? amountMinor,
        string currency,
        bool isActive,
        out string error)
    {
        if (!TryValidate(
                BusinessId,
                name,
                description,
                durationMode,
                durationMinutes,
                minMinutes,
                maxMinutes,
                stepMinutes,
                bufferBeforeMinutes,
                bufferAfterMinutes,
                priceMode,
                amountMinor,
                currency,
                out var cleanedName,
                out var cleanedDescription,
                out var cleanedCurrency,
                out var amount,
                out error))
        {
            return false;
        }

        Name = cleanedName;
        Description = cleanedDescription;
        DurationMode = durationMode;
        DurationMinutes = durationMode == DurationMode.Fixed ? durationMinutes : null;
        MinMinutes = durationMode == DurationMode.Flexible ? minMinutes : null;
        MaxMinutes = durationMode == DurationMode.Flexible ? maxMinutes : null;
        StepMinutes = durationMode == DurationMode.Flexible ? stepMinutes : null;
        BufferBeforeMinutes = bufferBeforeMinutes;
        BufferAfterMinutes = bufferAfterMinutes;
        PriceMode = priceMode;
        AmountMinor = amount;
        Currency = cleanedCurrency;
        IsActive = isActive;
        return true;
    }

    public bool TryAcceptDuration(int minutes, out string error)
    {
        if (minutes <= 0)
        {
            error = "Duration must be positive.";
            return false;
        }

        if (DurationMode == DurationMode.Fixed)
        {
            if (DurationMinutes != minutes)
            {
                error = "Duration does not match the fixed service.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        if (MinMinutes is not int min || MaxMinutes is not int max || StepMinutes is not int step)
        {
            error = "Flexible duration is incomplete.";
            return false;
        }

        if (minutes < min || minutes > max || (minutes - min) % step != 0)
        {
            error = "Duration is not on the flexible grid.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public bool TryAssign(Guid employeeId, out string error)
    {
        if (employeeId == Guid.Empty)
        {
            error = "Employee is required.";
            return false;
        }

        if (_assignments.Any(assignment => assignment.EmployeeId == employeeId))
        {
            error = string.Empty;
            return true;
        }

        _assignments.Add(ServiceAssignment.Create(Id, BusinessId, employeeId));
        error = string.Empty;
        return true;
    }

    public void Unassign(Guid employeeId)
    {
        _assignments.RemoveAll(assignment => assignment.EmployeeId == employeeId);
    }

    private static bool TryValidate(
        Guid businessId,
        string name,
        string? description,
        DurationMode durationMode,
        int? durationMinutes,
        int? minMinutes,
        int? maxMinutes,
        int? stepMinutes,
        int bufferBeforeMinutes,
        int bufferAfterMinutes,
        PriceMode priceMode,
        int? amountMinor,
        string currency,
        out string cleanedName,
        out string? cleanedDescription,
        out string cleanedCurrency,
        out int amount,
        out string error)
    {
        cleanedName = name.Trim();
        cleanedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        cleanedCurrency = currency.Trim().ToUpperInvariant();
        amount = 0;

        if (businessId == Guid.Empty)
        {
            error = "Business is required.";
            return false;
        }

        if (cleanedName.Length is 0 or > 120)
        {
            error = "Name must be between 1 and 120 characters.";
            return false;
        }

        if (cleanedDescription is not null && cleanedDescription.Length > 2000)
        {
            error = "Description must be 2000 characters or fewer.";
            return false;
        }

        if (bufferBeforeMinutes < 0 || bufferAfterMinutes < 0)
        {
            error = "Buffers must be zero or positive.";
            return false;
        }

        if (!CurrencyCodes.IsKnown(cleanedCurrency))
        {
            error = "Currency must be a known ISO 4217 code.";
            return false;
        }

        if (amountMinor is null)
        {
            error = priceMode == PriceMode.PerStep
                ? "A per-step price is required."
                : "A price is required.";
            return false;
        }

        if (amountMinor < 0)
        {
            error = "Price must be a non-negative number of minor units.";
            return false;
        }

        amount = amountMinor.Value;
        if (durationMode == DurationMode.Fixed)
        {
            if (durationMinutes is null or <= 0)
            {
                error = "A fixed service requires a positive duration.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        if (minMinutes is null or <= 0 || maxMinutes is null || stepMinutes is null or <= 0)
        {
            error = "A flexible service requires a positive minimum, maximum, and step.";
            return false;
        }

        if (maxMinutes <= minMinutes)
        {
            error = "Maximum duration must be greater than minimum duration.";
            return false;
        }

        if ((maxMinutes.Value - minMinutes.Value) % stepMinutes.Value != 0)
        {
            error = "Step must divide the duration range.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
