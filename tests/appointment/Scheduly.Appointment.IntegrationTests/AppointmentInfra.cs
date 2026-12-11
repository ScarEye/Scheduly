using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Scheduly.Appointment.Application;
using Scheduly.BuildingBlocks.Application;
using Testcontainers.PostgreSql;

namespace Scheduly.Appointment.IntegrationTests;

public sealed class AppointmentInfra : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;

    public AppointmentApiFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await _postgres.StartAsync();
        Factory = new AppointmentApiFactory(_postgres.GetConnectionString());
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }
}

public sealed class BookingWorld
{
    public Guid BusinessId { get; } = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    public Guid OtherBusinessId { get; } = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    public Guid ServiceId { get; } = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    public Guid EmployeeId { get; } = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    public Guid OtherEmployeeId { get; } = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");

    public Guid OwnerId { get; } = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public string DurationMode { get; set; } = "Fixed";

    public int? DurationMinutes { get; set; } = 30;

    public int? MinimumMinutes { get; set; }

    public int? MaximumMinutes { get; set; }

    public int? StepMinutes { get; set; }

    public int BufferBefore { get; set; }

    public int BufferAfter { get; set; } = 15;

    public int CancelCutoffHours { get; set; } = 24;

    public int NoticeMinutes { get; set; }

    public bool Suspended { get; set; }

    public IReadOnlyList<Guid> Candidates { get; set; } = [];

    public bool HoldOverlap { get; set; }

    public Barrier? Barrier { get; set; }

    public int OverlapEntries;

    public void Reset()
    {
        DurationMode = "Fixed";
        DurationMinutes = 30;
        MinimumMinutes = null;
        MaximumMinutes = null;
        StepMinutes = null;
        BufferBefore = 0;
        BufferAfter = 15;
        CancelCutoffHours = 24;
        NoticeMinutes = 0;
        Suspended = false;
        Candidates = [];
        HoldOverlap = false;
        Barrier = null;
        OverlapEntries = 0;
    }
}

public sealed class FakeFacts(BookingWorld world) : IBookingFacts
{
    public Task<Result<BusinessSnapshot>> GetBusinessAsync(Guid businessId, CancellationToken cancellationToken)
    {
        var suspended = businessId == world.BusinessId && world.Suspended;
        var snapshot = new BusinessSnapshot(
            businessId,
            "Europe/Stockholm",
            suspended ? "Suspended" : "Active",
            !suspended,
            world.NoticeMinutes,
            60,
            15,
            world.CancelCutoffHours,
            24);
        return Task.FromResult(Result<BusinessSnapshot>.Success(snapshot));
    }

    public Task<Result<ServiceSnapshot>> GetServiceAsync(Guid businessId, Guid serviceId, CancellationToken cancellationToken)
    {
        var snapshot = new ServiceSnapshot(
            serviceId,
            "Haircut",
            true,
            world.DurationMode,
            world.DurationMinutes,
            world.MinimumMinutes,
            world.MaximumMinutes,
            world.StepMinutes,
            world.BufferBefore,
            world.BufferAfter,
            "Fixed",
            2500,
            "SEK",
            [world.EmployeeId, world.OtherEmployeeId]);
        return Task.FromResult(Result<ServiceSnapshot>.Success(snapshot));
    }

    public Task<Result<EmployeeSnapshot>> GetEmployeeAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        var name = employeeId == world.OtherEmployeeId ? "Bea" : "Ada";
        return Task.FromResult(Result<EmployeeSnapshot>.Success(new EmployeeSnapshot(employeeId, name, true, employeeId == world.EmployeeId ? world.OwnerId : null)));
    }

    public Task<Result<IReadOnlyList<EmployeeSnapshot>>> ListEmployeesAsync(Guid businessId, CancellationToken cancellationToken)
    {
        IReadOnlyList<EmployeeSnapshot> rows =
        [
            new(world.EmployeeId, "Ada", true, world.OwnerId),
            new(world.OtherEmployeeId, "Bea", true, null),
        ];
        return Task.FromResult(Result<IReadOnlyList<EmployeeSnapshot>>.Success(rows));
    }

    public Task<Result<IReadOnlyList<Guid>>> CandidateEmployeesAsync(
        Guid businessId,
        Guid serviceId,
        DateOnly date,
        int durationMinutes,
        DateTimeOffset start,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<Guid>>.Success(world.Candidates));
}

public sealed class TestOverlapGate(BookingWorld world) : IBookingOverlapGate
{
    public Task WaitAsync(CancellationToken cancellationToken)
    {
        if (world.HoldOverlap && world.Barrier is Barrier barrier)
        {
            var entry = Interlocked.Increment(ref world.OverlapEntries);
            if (entry <= barrier.ParticipantCount)
            {
                barrier.SignalAndWait(TimeSpan.FromSeconds(20), cancellationToken);
            }
        }

        return Task.CompletedTask;
    }
}

public sealed class AppointmentApiFactory : WebApplicationFactory<Program>
{
    public const string SigningKey = "dev-only-scheduly-signing-key-32b!";

    private readonly string _database;
    private readonly string? _rabbit;

    public AppointmentApiFactory(string database, string? rabbit = null)
    {
        _database = database;
        _rabbit = rabbit;
    }

    public BookingWorld World { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(WebHostDefaults.EnvironmentKey, "Testing");
        builder.UseSetting("ConnectionStrings:Database", _database);
        if (!string.IsNullOrWhiteSpace(_rabbit))
        {
            builder.UseSetting("ConnectionStrings:RabbitMQ", _rabbit);
        }
        builder.UseSetting("Jwt:Issuer", "scheduly-identity");
        builder.UseSetting("Jwt:Audience", "scheduly-api");
        builder.UseSetting("Jwt:InternalAudience", "scheduly-internal");
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("Identity:BaseUrl", "http://identity.test/");
        builder.UseSetting("Identity:ClientId", "appointment");
        builder.UseSetting("Identity:ClientSecret", "local-only-appointment-secret");
        builder.UseSetting("Business:BaseUrl", "http://business.test/");
        builder.UseSetting("Employee:BaseUrl", "http://employee.test/");
        builder.UseSetting("Catalog:BaseUrl", "http://catalog.test/");
        builder.UseSetting("Availability:BaseUrl", "http://availability.test/");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(new FixedTime(new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero)));
            services.RemoveAll<IBookingOverlapGate>();
            services.AddSingleton<IBookingOverlapGate>(new TestOverlapGate(World));
            services.RemoveAll<IBookingFacts>();
            services.AddSingleton(World);
            services.AddSingleton<IBookingFacts, FakeFacts>();
        });
    }

    private sealed class FixedTime(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}

public static class TestJwt
{
    public static string User(Guid userId, Guid businessId, string role) =>
        Write(
            [
                new Claim("sub", userId.ToString()),
                new Claim("business_id", businessId.ToString()),
                new Claim("role", role),
            ],
            "scheduly-api");

    public static string Internal(string scope) =>
        Write([new Claim("sub", "appointment"), new Claim("scope", scope)], "scheduly-internal");

    private static string Write(IEnumerable<Claim> claims, string audience)
    {
        var token = new JwtSecurityToken(
            issuer: "scheduly-identity",
            audience: audience,
            claims: claims,
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(AppointmentApiFactory.SigningKey)),
                SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
