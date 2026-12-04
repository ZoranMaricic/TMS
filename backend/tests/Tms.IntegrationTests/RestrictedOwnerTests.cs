using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Tms.IntegrationTests;

/// <summary>
/// Production runs as a non-superuser owner role (CREATEDB CREATEROLE) on a shared PostgreSQL, unlike the other
/// tests, which connect as a superuser. Start, restart and demo reset must all work with that role.
/// </summary>
public sealed class RestrictedOwnerTests : IAsyncLifetime
{
    private const string OwnerPassword = "owner-pass";
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:17")
        .WithUsername("postgres").WithPassword("postgres").WithDatabase("postgres")
        .Build();

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        await using var conn = new NpgsqlConnection(_pg.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"CREATE ROLE tms LOGIN CREATEDB CREATEROLE PASSWORD '{OwnerPassword}'", conn);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync() => await _pg.DisposeAsync();

    private Factory Host() => new(new NpgsqlConnectionStringBuilder(_pg.GetConnectionString())
    {
        Username = "tms", Password = OwnerPassword, Database = "postgres",
    }.ConnectionString);

    [Fact]
    public async Task Starts_restarts_and_resets_demo_as_a_non_superuser_owner()
    {
        await using (var first = Host())
            await AssertLoginWorksAsync(first);

        // Second start: tenant database and runtime role already exist (this used to fail with 42501 on ALTER ROLE).
        await using var second = Host();
        await AssertLoginWorksAsync(second);

        var reset = new HttpRequestMessage(HttpMethod.Post, "/platform/demo/reset");
        reset.Headers.Add("X-Platform-Key", TmsFactory.PlatformKey);
        var res = await second.CreateClient().SendAsync(reset);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await AssertLoginWorksAsync(second);

        // Platform admin flow under the same non-superuser owner: bootstrap admin, create a company (database + role),
        // its admin signs in, deactivate blocks it, activate restores it, demo reset through the admin API.
        var admin = await PlatformClient.For(second).LoginAsync();
        var created = await admin.CreateTenantAsync("delta-co", "boss@delta.example");
        Assert.Equal("tms_delta_co", created["databaseName"]!.GetValue<string>());
        var company = new ApiClient(second.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://delta-co.localhost"), HandleCookies = true, AllowAutoRedirect = false,
        }));
        Assert.Equal(HttpStatusCode.OK, (await company.LoginRawAsync("boss@delta.example", "FirstAdmin123!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/platform/tenants/delta-co/deactivate")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await company.Http.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/platform/tenants/delta-co/activate")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await company.Http.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/platform/demo/reset")).StatusCode);
        await AssertLoginWorksAsync(second);
    }

    private static async Task AssertLoginWorksAsync(Factory host)
    {
        var client = new ApiClient(host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://localhost"), HandleCookies = true, AllowAutoRedirect = false,
        }));
        var login = await client.LoginRawAsync("ana.markovic@primer.example");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var me = await client.Http.GetFromJsonAsync<System.Text.Json.Nodes.JsonObject>("/api/auth/me");
        Assert.Equal("ana.markovic@primer.example", me!["email"]!.GetValue<string>());
    }

    private sealed class Factory(string ownerConnectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Tenancy:AdminConnectionString", ownerConnectionString);
            builder.UseSetting("Tenancy:TenantConnectionTemplate", new NpgsqlConnectionStringBuilder(ownerConnectionString) { Database = "" }.ConnectionString);
            builder.UseSetting("Tenancy:UseRestrictedRole", "true");
            builder.UseSetting("Logging:LogLevel:Default", "Warning");
            builder.UseSetting("Platform:AdminKey", TmsFactory.PlatformKey);
            builder.UseSetting("Platform:AllowDemoReset", "true");
            builder.UseSetting("Reporting:BackgroundRefresh", "false");
            builder.UseSetting("Outbox:Enabled", "false");
        }
    }
}
