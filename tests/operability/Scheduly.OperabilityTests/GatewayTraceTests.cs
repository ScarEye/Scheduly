extern alias gateway;

using System.Diagnostics;
using Xunit;
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Scheduly.OperabilityTests;

public sealed class GatewayTraceTests : IClassFixture<GatewayTraceTests.GatewayFactory>
{
    private readonly GatewayFactory _factory;

    public GatewayTraceTests(GatewayFactory factory) => _factory = factory;

    [Fact]
    public async Task Gateway_request_is_a_span()
    {
        var traces = new List<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name.Contains("AspNetCore", StringComparison.Ordinal) || source.Name == "Scheduly",
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            SampleUsingParentId = static (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => traces.Add(activity.TraceId.ToHexString()),
        };
        ActivitySource.AddActivityListener(listener);

        using var client = _factory.CreateClient();
        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(traces, trace => trace.Length == 32 && trace != new string('0', 32));
    }

    public sealed class GatewayFactory : WebApplicationFactory<gateway::Program>
    {
    }
}
