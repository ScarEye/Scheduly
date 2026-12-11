using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Scheduly.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class IdentityFlowTests(IdentityInfra infra)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Register_verify_login_refresh_and_reuse_detection()
    {
        using var client = infra.Factory.CreateClient();
        var email = $"owner-{Guid.NewGuid():N}@example.com";
        const string password = "ChangeMe123!";

        var registered = await client.PostAsJsonAsync("/api/identity/register", new { email, password });
        Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);
        var registeredBody = await registered.Content.ReadAsStringAsync();

        var duplicate = await client.PostAsJsonAsync("/api/identity/register", new { email, password });
        Assert.Equal(HttpStatusCode.Accepted, duplicate.StatusCode);
        Assert.Equal(registeredBody, await duplicate.Content.ReadAsStringAsync());

        var token = await ReadTokenAsync(email, "Verify");
        var verified = await client.PostAsJsonAsync("/api/identity/verify-email", new { email, token });
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);

        var reusedToken = await client.PostAsJsonAsync("/api/identity/verify-email", new { email, token });
        Assert.Equal(HttpStatusCode.BadRequest, reusedToken.StatusCode);

        var login = await client.PostAsJsonAsync("/api/identity/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var first = await login.Content.ReadFromJsonAsync<TokenResponse>(Json);
        Assert.NotNull(first);
        Assert.False(ReadPayload(first.AccessToken).TryGetProperty("business_id", out _));

        var refreshed = await client.PostAsJsonAsync("/api/identity/refresh", new { refreshToken = first.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var second = await refreshed.Content.ReadFromJsonAsync<TokenResponse>(Json);
        Assert.NotNull(second);

        var reuse = await client.PostAsJsonAsync("/api/identity/refresh", new { refreshToken = first.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);

        var familyRevoked = await client.PostAsJsonAsync("/api/identity/refresh", new { refreshToken = second.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, familyRevoked.StatusCode);
    }

    [Fact]
    public async Task Login_sets_an_http_only_refresh_cookie_that_can_refresh_the_session()
    {
        using var client = infra.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var email = $"cookie-{Guid.NewGuid():N}@example.com";
        const string password = "ChangeMe123!";
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/identity/register", new { email, password })).StatusCode);
        var token = await ReadTokenAsync(email, "Verify");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/identity/verify-email", new { email, token })).StatusCode);

        var login = await client.PostAsJsonAsync("/api/identity/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var setCookie = login.Headers.TryGetValues("Set-Cookie", out var values) ? string.Join(";", values) : string.Empty;
        Assert.Contains("scheduly_refresh=", setCookie, StringComparison.Ordinal);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        var cookie = setCookie.Split(';')[0];

        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/identity/refresh");
        refresh.Content = JsonContent.Create(new { });
        refresh.Headers.TryAddWithoutValidation("Cookie", cookie);
        var refreshed = await client.SendAsync(refresh);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var session = await refreshed.Content.ReadFromJsonAsync<TokenResponse>(Json);
        Assert.NotNull(session);
        Assert.False(string.IsNullOrWhiteSpace(session.AccessToken));
    }

    [Fact]
    public async Task Unknown_and_known_password_reset_return_the_same_response_and_mail_is_sent()
    {
        using var client = infra.Factory.CreateClient();
        var email = $"reset-{Guid.NewGuid():N}@example.com";
        const string password = "ChangeMe123!";
        await client.PostAsJsonAsync("/api/identity/register", new { email, password });
        var token = await ReadTokenAsync(email, "Verify");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/identity/verify-email", new { email, token })).StatusCode);

        var unknown = await client.PostAsJsonAsync("/api/identity/forgot-password", new { email = "missing@example.com" });
        var known = await client.PostAsJsonAsync("/api/identity/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
        Assert.Equal(await unknown.Content.ReadAsStringAsync(), await known.Content.ReadAsStringAsync());

        var resetToken = await ReadTokenAsync(email, "Reset");
        var reset = await client.PostAsJsonAsync("/api/identity/reset-password", new { email, token = resetToken, newPassword = "ChangedMe123!" });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        var login = await client.PostAsJsonAsync("/api/identity/login", new { email, password = "ChangedMe123!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Internal_token_can_probe_and_bind_a_membership()
    {
        using var client = infra.Factory.CreateClient();
        var email = $"bind-{Guid.NewGuid():N}@example.com";
        const string password = "ChangeMe123!";
        await client.PostAsJsonAsync("/api/identity/register", new { email, password });
        var verify = await ReadTokenAsync(email, "Verify");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/identity/verify-email", new { email, token = verify })).StatusCode);
        var login = await (await client.PostAsJsonAsync("/api/identity/login", new { email, password })).Content.ReadFromJsonAsync<TokenResponse>(Json);
        Assert.NotNull(login);

        var userProbe = await client.GetAsync("/internal/probe");
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", login.AccessToken);
        var userOnInternal = await client.GetAsync("/internal/probe");
        Assert.Equal(HttpStatusCode.Unauthorized, userProbe.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, userOnInternal.StatusCode);

        var issued = await client.PostAsJsonAsync("/internal/tokens", new { clientId = "probe", clientSecret = "probe-secret", scope = "identity.probe" });
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var internalToken = await issued.Content.ReadFromJsonAsync<InternalTokenResponse>(Json);
        Assert.NotNull(internalToken);

        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", internalToken.AccessToken);
        var probe = await client.GetAsync("/internal/probe");
        Assert.Equal(HttpStatusCode.OK, probe.StatusCode);

        var businessId = Guid.NewGuid();
        var bindToken = await client.PostAsJsonAsync("/internal/tokens", new { clientId = "business", clientSecret = "local-only-business-secret", scope = "identity.memberships.bind" });
        var bindAccess = await bindToken.Content.ReadFromJsonAsync<InternalTokenResponse>(Json);
        Assert.NotNull(bindAccess);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bindAccess.AccessToken);
        var userId = ReadPayload(login.AccessToken).GetProperty("sub").GetGuid();
        var bound = await client.PostAsJsonAsync("/internal/memberships", new { userId, businessId, role = "BusinessOwner" });
        Assert.Equal(HttpStatusCode.NoContent, bound.StatusCode);

        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", login.AccessToken);
        var switched = await client.PostAsJsonAsync("/api/identity/switch-membership", new { refreshToken = login.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        var session = await switched.Content.ReadFromJsonAsync<TokenResponse>(Json);
        Assert.NotNull(session);
        var payload = ReadPayload(session.AccessToken);
        Assert.Equal(businessId, payload.GetProperty("business_id").GetGuid());
        Assert.Equal("BusinessOwner", payload.GetProperty("role").GetString());
    }

    [Fact]
    public async Task Registration_is_rate_limited()
    {
        using var factory = infra.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:RegisterPermitLimit", "2");
        });
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.10");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/identity/register", new { email = "not-an-email", password = "short" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/identity/register", new { email = "still-not-an-email", password = "short" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/identity/register", new { email = "third@example.com", password = "ChangeMe123!" })).StatusCode);
    }

    [Fact]
    public async Task Login_is_rate_limited()
    {
        using var factory = infra.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:LoginPermitLimit", "2");
        });
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.20");
        var body = new { email = "nobody@example.com", password = "ChangeMe123!" };

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/identity/login", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/identity/login", body)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/identity/login", body)).StatusCode);
    }

    private async Task<string> ReadTokenAsync(string email, string subject)
    {
        using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{infra.MailpitHttpPort}") };
        for (var attempt = 0; attempt < 30; attempt++)
        {
            using var listResponse = await http.GetAsync("/api/v1/messages");
            var list = await listResponse.Content.ReadFromJsonAsync<MailpitList>(Json);
            var message = list?.Messages.LastOrDefault(item =>
                item.Subject.Contains(subject, StringComparison.OrdinalIgnoreCase)
                && item.To.Any(to => string.Equals(to.Address, email, StringComparison.OrdinalIgnoreCase)));
            if (message is not null)
            {
                using var messageResponse = await http.GetAsync($"/api/v1/message/{message.Id}");
                var full = await messageResponse.Content.ReadFromJsonAsync<MailpitFull>(Json);
                var match = Regex.Match(full?.Text ?? string.Empty, @"token: (\S+)");
                if (match.Success)
                {
                    return match.Groups[1].Value.Trim();
                }
            }

            await Task.Delay(250);
        }

        throw new InvalidOperationException("Verification message was not handed to SMTP.");
    }

    private static JsonElement ReadPayload(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        return JsonDocument.Parse(Convert.FromBase64String(payload)).RootElement;
    }

    private sealed record TokenResponse(string AccessToken, string RefreshToken, int ExpiresIn);

    private sealed record InternalTokenResponse(string AccessToken, int ExpiresIn);

    private sealed record MailpitList(IReadOnlyList<MailpitMessage> Messages);

    private sealed record MailpitMessage(string Id, string Subject, IReadOnlyList<MailpitAddress> To);

    private sealed record MailpitFull(string Text);

    private sealed record MailpitAddress(string Address);
}
