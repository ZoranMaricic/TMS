using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Tms.IntegrationTests;

/// <summary>Platform admin client: antiforgery + tms_platform cookie against /api/platform/* (like the admin app).</summary>
public sealed class PlatformClient(HttpClient http)
{
    public const string BootstrapEmail = "platform@primer.example";
    public const string BootstrapPassword = "Demo123!";
    public HttpClient Http { get; } = http;
    private string? _token;

    public static PlatformClient For(WebApplicationFactory<Program> factory, string host = "localhost") =>
        new(factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"http://{host}"), HandleCookies = true, AllowAutoRedirect = false }));

    public async Task<HttpResponseMessage> LoginRawAsync(string email = BootstrapEmail, string password = BootstrapPassword)
    {
        var af = await Http.GetFromJsonAsync<JsonObject>("/api/platform/auth/antiforgery");
        _token = af!["token"]!.GetValue<string>();
        var res = await SendAsync(HttpMethod.Post, "/api/platform/auth/login", new { email, password });
        if (res.IsSuccessStatusCode) _token = (await res.Content.ReadFromJsonAsync<JsonObject>())!["antiforgeryToken"]!.GetValue<string>();
        return res;
    }

    public async Task<PlatformClient> LoginAsync(string email = BootstrapEmail, string password = BootstrapPassword)
    {
        var res = await LoginRawAsync(email, password);
        Assert.True(res.IsSuccessStatusCode, $"platform login {email}: {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return this;
    }

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body = null, bool antiforgery = true)
    {
        var req = new HttpRequestMessage(method, url);
        if (body is not null) req.Content = JsonContent.Create(body);
        if (antiforgery && _token is not null) req.Headers.Add("X-XSRF-TOKEN", _token);
        return Http.SendAsync(req);
    }

    public Task<HttpResponseMessage> PostAsync(string url, object? body = null) => SendAsync(HttpMethod.Post, url, body);
    public Task<HttpResponseMessage> PatchAsync(string url, object body) => SendAsync(HttpMethod.Patch, url, body);

    public async Task<JsonNode> GetJsonAsync(string url) => await ApiClient.JsonAsync(await Http.GetAsync(url), 200);

    public async Task<JsonNode> CreateTenantAsync(string key, string adminEmail, object? hosts = null) =>
        await ApiClient.JsonAsync(await PostAsync("/api/platform/tenants", new
        {
            key, name = $"{key} d.o.o.", hosts,
            admin = new { email = adminEmail, displayName = "First Admin", password = "FirstAdmin123!" },
        }), 201);
}

[Collection(TmsCollection.Name)]
public class PlatformAdminTests(TmsFactory factory)
{
    private static string? S(JsonNode? n) => n?.GetValue<string>();
    private static async Task<string?> CodeAsync(HttpResponseMessage res, int status) => S((await ApiClient.JsonAsync(res, status))["code"]);

    [Fact]
    public async Task Platform_admin_creates_a_company_whose_admin_signs_in_on_the_default_host_and_can_deactivate_it()
    {
        var admin = await PlatformClient.For(factory).LoginAsync();
        var me = await admin.GetJsonAsync("/api/platform/auth/me");
        Assert.Equal(PlatformClient.BootstrapEmail, S(me["email"]));
        Assert.Equal("localhost", S(me["tenantHostSuffix"]));
        Assert.True(me["demoResetEnabled"]!.GetValue<bool>());

        // No hosts → {key}.{suffix} and {key}-driver.{suffix}; hyphenated key → database tms_acme_co.
        var created = await admin.CreateTenantAsync("acme-co", "boss@acme.example");
        Assert.Equal(["acme-co-driver.localhost", "acme-co.localhost"], created["hosts"]!.AsArray().Select(h => S(h)!).Order().ToArray());
        Assert.Equal("tms_acme_co", S(created["databaseName"]));
        Assert.Equal("active", S(created["status"]));
        Assert.Equal(1, created["userCount"]!.GetValue<int>());

        var company = factory.Client("acme-co.localhost");
        Assert.Equal(HttpStatusCode.OK, (await company.LoginRawAsync("boss@acme.example", "FirstAdmin123!")).StatusCode);
        Assert.Equal("acme-co d.o.o.", S((await company.GetJsonAsync("/api/auth/me"))["tenant"]!["name"]));
        Assert.Equal(HttpStatusCode.OK, (await factory.Client("acme-co-driver.localhost").LoginRawAsync("boss@acme.example", "FirstAdmin123!")).StatusCode);

        var list = await admin.GetJsonAsync("/api/platform/tenants");
        Assert.Contains(list.AsArray(), t => S(t!["key"]) == "demo" && t["isDemo"]!.GetValue<bool>() && t["userCount"]!.GetValue<int>() > 0);

        // Rename + replace hosts; the old host stops resolving at once (cache cleared).
        var patched = await ApiClient.JsonAsync(await admin.PatchAsync("/api/platform/tenants/acme-co", new { name = "Acme Logistics", hosts = new[] { "acme.localhost", "acme-co.localhost" } }), 200);
        Assert.Equal("Acme Logistics", S(patched["name"]));
        Assert.Equal("unknown_tenant", await CodeAsync(await factory.Client("acme-co-driver.localhost").Http.GetAsync("/api/auth/antiforgery"), 404));
        Assert.Equal(HttpStatusCode.OK, (await factory.Client("acme.localhost").Http.GetAsync("/api/auth/antiforgery")).StatusCode);

        // TLS ask: active company host, admin host and demo host yes; unknown host no.
        var tls = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await tls.GetAsync("/platform/tls/allowed?domain=acme.localhost")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tls.GetAsync("/platform/tls/allowed?domain=admin.localhost")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tls.GetAsync("/platform/tls/allowed?domain=firma.tms.example")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tls.GetAsync("/platform/tls/allowed?domain=nobody.localhost")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tls.GetAsync("/platform/tls/allowed")).StatusCode);

        // Deactivate: hosts answer 403 tenant_deactivated (no sign-in), TLS ask says no; data kept, activate restores it.
        var off = await ApiClient.JsonAsync(await admin.PostAsync("/api/platform/tenants/acme-co/deactivate"), 200);
        Assert.Equal("deactivated", S(off["status"]));
        Assert.NotNull(S(off["deactivatedAt"]));
        var blocked = factory.Client("acme.localhost");
        var deactivated = await ApiClient.JsonAsync(await blocked.Http.GetAsync("/api/auth/antiforgery"), 403);
        Assert.Equal("tenant_deactivated", S(deactivated["code"]));
        Assert.Equal("Acme Logistics", S(deactivated["params"]!["tenant"]));
        Assert.Equal("tenant_deactivated", await CodeAsync(await company.Http.GetAsync("/api/auth/me"), 403));
        Assert.Equal(HttpStatusCode.NotFound, (await tls.GetAsync("/platform/tls/allowed?domain=acme.localhost")).StatusCode);
        Assert.Equal("deactivated", S((await ApiClient.JsonAsync(await admin.PostAsync("/api/platform/tenants/acme-co/deactivate"), 200))["status"]));

        Assert.Equal("active", S((await ApiClient.JsonAsync(await admin.PostAsync("/api/platform/tenants/acme-co/activate"), 200))["status"]));
        Assert.Equal(HttpStatusCode.OK, (await factory.Client("acme.localhost").LoginRawAsync("boss@acme.example", "FirstAdmin123!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tls.GetAsync("/platform/tls/allowed?domain=acme.localhost")).StatusCode);
    }

    [Fact]
    public async Task Company_keys_and_hosts_are_validated()
    {
        var admin = await PlatformClient.For(factory).LoginAsync();
        object Body(string key, object? hosts = null) => new { key, name = "X", hosts, admin = new { email = "x@x.example", displayName = "X", password = "Password123" } };
        Assert.Equal("invalid_tenant_key", await CodeAsync(await admin.PostAsync("/api/platform/tenants", Body("x")), 422));
        Assert.Equal("invalid_tenant_key", await CodeAsync(await admin.PostAsync("/api/platform/tenants", Body("Bad_Key")), 422));
        Assert.Equal("invalid_tenant_key", await CodeAsync(await admin.PostAsync("/api/platform/tenants", Body("-abc")), 422));
        Assert.Equal("tenant_key_reserved", await CodeAsync(await admin.PostAsync("/api/platform/tenants", Body("admin")), 422));
        Assert.Equal("tenant_key_reserved", await CodeAsync(await admin.PostAsync("/api/platform/tenants", Body("www")), 422));
        Assert.Equal("tenant_key_reserved", await CodeAsync(await admin.PostAsync("/api/platform/tenants", Body("beta-driver")), 422));
        Assert.Equal("tenant_exists", await CodeAsync(await admin.PostAsync("/api/platform/tenants", Body("demo", new[] { "fresh.localhost" })), 409));
        Assert.Equal("host_taken", await CodeAsync(await admin.PostAsync("/api/platform/tenants", Body("gamma", new[] { "localhost" })), 409));
        Assert.Equal("host_taken", await CodeAsync(await admin.PostAsync("/api/platform/tenants", Body("gamma", new[] { "admin.localhost" })), 409));
        Assert.Equal("invalid_host", await CodeAsync(await admin.PostAsync("/api/platform/tenants", Body("gamma", new[] { "bad host:80" })), 422));
        var weak = new { key = "gamma", name = "G", admin = new { email = "g@g.example", displayName = "G", password = "short" } };
        Assert.Equal("weak_password", await CodeAsync(await admin.PostAsync("/api/platform/tenants", weak), 422));
        Assert.Equal("not_found", await CodeAsync(await admin.Http.GetAsync("/api/platform/tenants/nope"), 404));
        Assert.Equal("hosts_required", await CodeAsync(await admin.PatchAsync("/api/platform/tenants/demo", new { hosts = Array.Empty<string>() }), 422));
    }

    [Fact]
    public async Task Company_and_platform_sessions_never_authorize_each_other_and_the_admin_api_is_host_bound()
    {
        // A company session (same host in development) cannot call the platform API.
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        Assert.Equal("unauthenticated", await CodeAsync(await ana.Http.GetAsync("/api/platform/tenants"), 401));
        Assert.Equal("unauthenticated", await CodeAsync(await ana.Http.GetAsync("/api/platform/auth/me"), 401));

        // A platform session cannot call company APIs.
        var admin = await PlatformClient.For(factory).LoginAsync();
        Assert.Equal("unauthenticated", await CodeAsync(await admin.Http.GetAsync("/api/auth/me"), 401));
        Assert.Equal("unauthenticated", await CodeAsync(await admin.Http.GetAsync("/api/orders"), 401));

        // Only Platform:AdminHosts serve /api/platform/*.
        Assert.Equal("not_found", await CodeAsync(await factory.Client("firma.tms.example").Http.GetAsync("/api/platform/auth/antiforgery"), 404));
        // Writes need the antiforgery token.
        Assert.Equal("antiforgery_invalid", await CodeAsync(await admin.SendAsync(HttpMethod.Post, "/api/platform/admins",
            new { email = "n@n.example", displayName = "N", password = "Password123" }, antiforgery: false), 400));
        // Anonymous callers get 401 on admin routes.
        Assert.Equal(HttpStatusCode.Unauthorized, (await PlatformClient.For(factory).Http.GetAsync("/api/platform/tenants")).StatusCode);
    }

    [Fact]
    public async Task Platform_admins_lock_out_after_failed_sign_ins_and_a_password_change_ends_other_sessions()
    {
        var root = await PlatformClient.For(factory).LoginAsync();
        var created = await ApiClient.JsonAsync(await root.PostAsync("/api/platform/admins", new { email = "Second@Platform.example", displayName = "Second", password = "Second123!" }), 201);
        Assert.Equal("second@platform.example", S(created["email"]));
        Assert.Equal("email_taken", await CodeAsync(await root.PostAsync("/api/platform/admins", new { email = "second@platform.example", displayName = "Dup", password = "Second123!" }), 409));
        Assert.Contains((await root.GetJsonAsync("/api/platform/admins")).AsArray(), a => S(a!["email"]) == PlatformClient.BootstrapEmail);

        // Password change: the other session of the same admin is signed out, this one continues.
        var other = await PlatformClient.For(factory).LoginAsync("second@platform.example", "Second123!");
        var self = await PlatformClient.For(factory).LoginAsync("second@platform.example", "Second123!");
        Assert.Equal("current_password_invalid", await CodeAsync(await self.PostAsync("/api/platform/auth/password", new { currentPassword = "nope", newPassword = "Second456!" }), 422));
        Assert.Equal("weak_password", await CodeAsync(await self.PostAsync("/api/platform/auth/password", new { currentPassword = "Second123!", newPassword = "x" }), 422));
        Assert.Equal(HttpStatusCode.NoContent, (await self.PostAsync("/api/platform/auth/password", new { currentPassword = "Second123!", newPassword = "Second456!" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await self.Http.GetAsync("/api/platform/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.Http.GetAsync("/api/platform/auth/me")).StatusCode);

        // Lockout after 5 failures (Security:Lockout:MaxFailedAttempts), even with the right password.
        for (var i = 0; i < 5; i++)
            Assert.Equal("invalid_credentials", await CodeAsync(await PlatformClient.For(factory).LoginRawAsync("second@platform.example", "wrong-pass"), 401));
        var locked = await ApiClient.JsonAsync(await PlatformClient.For(factory).LoginRawAsync("second@platform.example", "Second456!"), 423);
        Assert.Equal("account_locked", S(locked["code"]));
        Assert.NotNull(S(locked["params"]!["lockedUntil"]));
        Assert.Equal("invalid_credentials", await CodeAsync(await PlatformClient.For(factory).LoginRawAsync("nobody@platform.example", "whatever1"), 401));
    }
}
