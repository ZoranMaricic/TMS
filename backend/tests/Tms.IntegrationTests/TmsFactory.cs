using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace Tms.IntegrationTests;

/// <summary>One PostgreSQL 17 container + one API host for the whole test collection (provisioning + demo seed run once).</summary>
public sealed class TmsFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:17")
        .WithUsername("tms").WithPassword("tms").WithDatabase("postgres")
        .Build();

    public const string PlatformKey = "test-platform-key";
    public int LoginPermit { get; init; } = 10_000;
    public string AdminConnectionString => _pg.GetConnectionString();
    public string TenantConnectionString => new Npgsql.NpgsqlConnectionStringBuilder(AdminConnectionString) { Database = "tms_demo" }.ConnectionString;

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        _ = Services; // build the host: runs migrations and the demo seed
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var cs = new Npgsql.NpgsqlConnectionStringBuilder(_pg.GetConnectionString());
        builder.UseEnvironment("Development");
        builder.UseSetting("Tenancy:AdminConnectionString", cs.ConnectionString);
        builder.UseSetting("Tenancy:TenantConnectionTemplate", new Npgsql.NpgsqlConnectionStringBuilder(cs.ConnectionString) { Database = "" }.ConnectionString);
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        builder.UseSetting("Security:LoginRateLimit:PermitPerMinute", LoginPermit.ToString());
        builder.UseSetting("Platform:AdminKey", PlatformKey);
        builder.UseSetting("Platform:AllowDemoReset", "true");
        builder.UseSetting("Reporting:BackgroundRefresh", "false");
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _pg.DisposeAsync();
    }

    public ApiClient Client(string host = "localhost") =>
        new(CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"http://{host}"), HandleCookies = true, AllowAutoRedirect = false }));
}

[CollectionDefinition(Name)]
public sealed class TmsCollection : ICollectionFixture<TmsFactory>
{
    public const string Name = "tms";
}

/// <summary>Thin client that does the antiforgery + cookie dance like the SPA does.</summary>
public sealed class ApiClient(HttpClient http)
{
    public HttpClient Http { get; } = http;
    private string? _token;
    public const string Password = "Demo123!";

    public async Task<string> AntiforgeryAsync()
    {
        var res = await Http.GetFromJsonAsync<JsonObject>("/api/auth/antiforgery");
        _token = res!["token"]!.GetValue<string>();
        return _token;
    }

    public async Task<HttpResponseMessage> LoginRawAsync(string email, string password = Password)
    {
        await AntiforgeryAsync();
        var res = await SendAsync(HttpMethod.Post, "/api/auth/login", new { email, password });
        if (res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadFromJsonAsync<JsonObject>();
            _token = body!["antiforgeryToken"]!.GetValue<string>();
        }
        return res;
    }

    public async Task<ApiClient> LoginAsync(string email)
    {
        var res = await LoginRawAsync(email);
        Assert.True(res.IsSuccessStatusCode, $"login {email}: {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return this;
    }

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body = null, string? idempotencyKey = null, bool antiforgery = true)
    {
        var req = new HttpRequestMessage(method, url);
        if (body is HttpContent content) req.Content = content;
        else if (body is not null) req.Content = JsonContent.Create(body);
        if (antiforgery && _token is not null) req.Headers.Add("X-XSRF-TOKEN", _token);
        if (idempotencyKey is not null) req.Headers.Add("Idempotency-Key", idempotencyKey);
        return Http.SendAsync(req);
    }

    public Task<HttpResponseMessage> PostAsync(string url, object? body = null, string? key = null) => SendAsync(HttpMethod.Post, url, body, key);
    public Task<HttpResponseMessage> PutAsync(string url, object? body = null) => SendAsync(HttpMethod.Put, url, body);

    public async Task<JsonNode> GetJsonAsync(string url)
    {
        var res = await Http.GetAsync(url);
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"GET {url}: {(int)res.StatusCode} {text}");
        return JsonNode.Parse(text)!;
    }

    /// <summary>Read models and outbox effects are eventually consistent: poll until the condition holds.</summary>
    public async Task<JsonNode> PollJsonAsync(string url, Func<JsonNode, bool> until, int seconds = 20)
    {
        JsonNode last = new JsonObject();
        var lastStatus = 0;
        var lastBody = "";
        for (var i = 0; i < seconds * 4; i++)
        {
            var res = await Http.GetAsync(url);
            lastStatus = (int)res.StatusCode;
            if (!res.IsSuccessStatusCode) lastBody = await res.Content.ReadAsStringAsync();
            if (res.IsSuccessStatusCode)
            {
                last = JsonNode.Parse(await res.Content.ReadAsStringAsync())!;
                if (until(last)) return last;
            }
            await Task.Delay(250);
        }
        Assert.Fail($"Condition not met for {url} (last status {lastStatus} {lastBody[..Math.Min(300, lastBody.Length)]}): {last.ToJsonString()[..Math.Min(400, last.ToJsonString().Length)]}");
        return last;
    }

    public static async Task<JsonNode> JsonAsync(HttpResponseMessage res, int expected)
    {
        var text = await res.Content.ReadAsStringAsync();
        Assert.True((int)res.StatusCode == expected, $"expected {expected}, got {(int)res.StatusCode}: {text}");
        return string.IsNullOrEmpty(text) ? new JsonObject() : JsonNode.Parse(text)!;
    }

    public static MultipartFormDataContent File(string kind, params (string Name, string Value)[] fields)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4]);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", $"{kind}.png");
        form.Add(new StringContent(kind), "kind");
        foreach (var (n, v) in fields) form.Add(new StringContent(v), n);
        return form;
    }
}

public static class Demo
{
    public const string Ana = "ana.markovic@primer.example";
    public const string Jelena = "jelena.ilic@primer.example";
    public const string Milos = "milos.petrovic@primer.example";
    public const string Stefan = "stefan.jovanovic@primer.example";
    public const string Marko = "marko.stanic@primer.example";
    public const string Milan = "milan.djordjevic@primer.example";

    private static string G(int n) => $"01937a00-0000-7000-8000-{n:D12}";
    public static readonly string UserAna = G(101);
    public static readonly string UserStefan = G(102);
    public static readonly string UserMilos = G(106);
    public static readonly string ClientAlfa = G(201);
    public static readonly string ClientGama = G(204);
    public static readonly string VehicleNs456 = G(302);
    public static readonly string VehicleBg123 = G(301);
    public static readonly string DriverPetrovic = G(304);
    public static readonly string DriverNikolic = G(305);
    public static readonly string Order0184 = G(501);
    public static readonly string Order0179 = G(505);
    public static readonly string Order0187 = G(502);
    public static readonly string Order0191 = G(504);
    public static readonly string Trip0412 = G(602);
    public static readonly string Trip0415 = G(603);
    public static readonly string Trip0409 = G(604);
}
