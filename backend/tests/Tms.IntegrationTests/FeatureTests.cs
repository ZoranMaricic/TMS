using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Npgsql;
using SeedDemo = Tms.Shared.Infrastructure.Seed.Demo;

namespace Tms.IntegrationTests;

[Collection(TmsCollection.Name)]
public class FeatureTests(TmsFactory factory)
{
    private static async Task<long> ScalarAsync(string cs, string sql)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    /// <summary>Direct order (no quote): blank draft from the N shortcut, filled in, handed over; domestic → VAT 20 %.</summary>
    private static async Task<(string OrderId, string LegId)> DirectDomesticOrderAsync(TmsFactory factory, string day)
    {
        var sales = await factory.Client().LoginAsync(Demo.Stefan);
        var blank = await ApiClient.JsonAsync(await sales.PostAsync("/api/orders", new { }), 201);
        Assert.Equal("draft", blank["status"]!.GetValue<string>());
        Assert.Contains(blank["readiness"]!.AsArray(), r => r!["code"]!.GetValue<string>() == "client_and_sales" && !r["ok"]!.GetValue<bool>());
        var id = blank["id"]!.GetValue<string>();
        var updated = await ApiClient.JsonAsync(await sales.PutAsync($"/api/orders/{id}", new
        {
            clientId = Demo.ClientGama, currency = "EUR", team = "Dispečing Beograd",
            salesLines = new[] { new { description = "Prevoz", quantity = 1, unit = "pcs", amount = new { amount = "1000.00", currency = "EUR" } } },
            pickup = new { city = "Beograd", country = "RS" }, pickupFrom = $"{day}T07:00:00Z", pickupTo = $"{day}T08:00:00Z",
            delivery = new { city = "Niš", country = "RS" }, deliveryFrom = $"{day}T11:00:00Z", deliveryTo = $"{day}T12:00:00Z",
            version = blank["version"]!.GetValue<uint>(),
        }), 200);
        await ApiClient.JsonAsync(await sales.PostAsync($"/api/orders/{id}/lots", new { description = "Roba", pallets = 5, massKg = 2000, adr = false }), 200);
        var handed = await ApiClient.JsonAsync(await sales.PostAsync($"/api/orders/{id}/handover"), 200);
        Assert.Equal("Gama Logistik d.o.o.", updated["clientName"]!.GetValue<string>());
        return (id, handed["lots"]![0]!["legs"]![0]!["id"]!.GetValue<string>());
    }

    [Fact]
    public async Task Tax_rules_defaults_and_domestic_vat_on_the_final_invoice_preview()
    {
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        var rates = await jelena.GetJsonAsync("/api/finance/tax-rates");
        Assert.Equal(["exempt_international_transport", "vat_reduced", "vat_standard"], rates.AsArray().Select(r => r!["code"]!.GetValue<string>()));
        var (orderId, _) = await DirectDomesticOrderAsync(factory, "2027-04-01");
        var preview = await jelena.GetJsonAsync($"/api/invoices/final-preview?orderId={orderId}");
        Assert.Equal("1000.00", preview["netTotal"]!["amount"]!.GetValue<string>());
        Assert.Equal("200.00", preview["taxTotal"]!["amount"]!.GetValue<string>());
        Assert.Equal("1200.00", preview["total"]!["amount"]!.GetValue<string>());
        Assert.Equal("vat_standard", preview["taxBreakdown"]![0]!["taxRateCode"]!.GetValue<string>());
        var reduced = await jelena.GetJsonAsync($"/api/invoices/final-preview?orderId={orderId}&taxRateCode=vat_reduced");
        Assert.Equal("100.00", reduced["taxTotal"]!["amount"]!.GetValue<string>());

        var bad = await jelena.PostAsync("/api/finance/tax-rates", new { code = "exempt_x", kind = "exempt", percent = 0, isActive = true,
            appliesToInternationalTransport = false, isDomesticDefault = false });
        Assert.Equal("exemption_requires_legal_basis", (await ApiClient.JsonAsync(bad, 422))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Cancelling_a_started_order_releases_trip_resources_and_advance_payments_via_the_saga()
    {
        var (orderId, legId) = await DirectDomesticOrderAsync(factory, "2027-03-01");
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);

        // Read model + saga follow the order through events.
        await ana.PollJsonAsync("/api/reporting/my-orders?scope=all", o => o.AsArray().Any(x => x!["orderId"]!.GetValue<string>() == orderId));
        await ana.PollJsonAsync($"/api/orders/{orderId}/process", p => p["state"]!.GetValue<string>() == "started");

        var trip = await ApiClient.JsonAsync(await ana.PostAsync("/api/trips", new { planDate = "2027-03-01", carrierType = "own", vehicleId = Demo.VehicleNs456, driverId = Demo.DriverPetrovic }), 201);
        var withLoad = await ApiClient.JsonAsync(await ana.PostAsync($"/api/trips/{trip["id"]}/loads", new { legId }), 200);
        await ApiClient.JsonAsync(await ana.PostAsync($"/api/trips/{trip["id"]}/plan/confirm", new { version = withLoad["version"]!.GetValue<uint>() }, Guid.NewGuid().ToString()), 200);
        await ana.PollJsonAsync($"/api/orders/{orderId}/process", p => p["state"]!.GetValue<string>() == "planned");

        var advance = await ApiClient.JsonAsync(await jelena.PostAsync("/api/invoices/advance", new { orderId, amount = "500.00" }), 200);
        Assert.Equal("600.00", advance["total"]!["amount"]!.GetValue<string>()); // net 500 + 20 % VAT
        var payment = await ApiClient.JsonAsync(await jelena.PostAsync("/api/payments", new { clientId = Demo.ClientGama, receivedOn = "2027-02-20", amount = new { amount = "600.00", currency = "EUR" } }), 200);
        await ApiClient.JsonAsync(await jelena.PostAsync($"/api/payments/{payment["id"]}/allocations", new { invoiceId = advance["id"], amount = "600.00" }), 200);

        var cancelled = await ApiClient.JsonAsync(await ana.PostAsync($"/api/orders/{orderId}/cancel", new { reason = "Klijent otkazao" }, Guid.NewGuid().ToString()), 200);
        Assert.Equal("cancelled", cancelled["state"]!.GetValue<string>());
        var steps = cancelled["steps"]!.AsArray().Select(x => x!["code"]!.GetValue<string>()).ToList();
        Assert.Equal(["cancel_requested", "transport_released", "finance_compensated"], steps.TakeLast(3));
        var transport = cancelled["steps"]!.AsArray().Single(x => x!["code"]!.GetValue<string>() == "transport_released")!["params"]!;
        Assert.Equal("1", transport["removedLegs"]!.GetValue<string>());
        Assert.Equal(trip["number"]!.GetValue<string>(), transport["releasedTrips"]!.GetValue<string>());

        Assert.Equal("cancelled", (await ana.GetJsonAsync($"/api/orders/{orderId}"))["status"]!.GetValue<string>());
        Assert.Equal("cancelled", (await jelena.GetJsonAsync($"/api/invoices/{advance["id"]}"))["status"]!.GetValue<string>());
        Assert.Equal("600.00", (await jelena.GetJsonAsync($"/api/payments/{payment["id"]}"))["unallocated"]!["amount"]!.GetValue<string>());
        Assert.Equal(0L, await ScalarAsync(factory.TenantConnectionString,
            $"SELECT count(*) FROM fleet.reservations WHERE source_id = '{trip["id"]}' AND status = 'Confirmed'"));
        var history = await ana.GetJsonAsync($"/api/orders/{orderId}/history");
        Assert.Contains(history.AsArray(), h => h!["code"]!.GetValue<string>() == "order_cancelled");

        var again = await ana.PostAsync($"/api/orders/{orderId}/cancel", new { reason = "x" }, Guid.NewGuid().ToString());
        Assert.Equal("order_cancelled", (await ApiClient.JsonAsync(again, 409))["code"]!.GetValue<string>());
        var invoiced = await ana.PostAsync($"/api/orders/{SeedDemo.Order0160}/cancel", new { reason = "x" }, Guid.NewGuid().ToString());
        Assert.Equal("order_already_invoiced", (await ApiClient.JsonAsync(invoiced, 409))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Platform_admin_creates_a_company_with_its_own_database_role_and_first_admin()
    {
        var platform = factory.Client().Http;
        var noKey = await platform.PostAsJsonAsync("/platform/tenants", new { key = "beta", name = "Beta", hosts = new[] { "beta.localhost" } });
        Assert.Equal(HttpStatusCode.Unauthorized, noKey.StatusCode);

        var req = new HttpRequestMessage(HttpMethod.Post, "/platform/tenants")
        {
            Content = JsonContent.Create(new
            {
                key = "beta", name = "Beta Transport d.o.o.", hosts = new[] { "beta.localhost" },
                admin = new { email = "admin@beta.example", displayName = "Beta Admin", password = "BetaAdmin123!" },
            }),
        };
        req.Headers.Add("X-Platform-Key", TmsFactory.PlatformKey);
        var created = await ApiClient.JsonAsync(await platform.SendAsync(req), 201);
        Assert.Equal("tms_app_beta", created["dbRole"]!.GetValue<string>());

        var beta = factory.Client("beta.localhost");
        var login = await beta.LoginRawAsync("admin@beta.example", "BetaAdmin123!");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var me = await beta.GetJsonAsync("/api/auth/me");
        Assert.Equal("Beta Transport d.o.o.", me["tenant"]!["name"]!.GetValue<string>());
        Assert.Equal("manager", me["roles"]![0]!["code"]!.GetValue<string>());
        Assert.Empty((await beta.GetJsonAsync("/api/orders")).AsArray());
        Assert.Equal(3, (await beta.GetJsonAsync("/api/finance/tax-rates")).AsArray().Count);
        // Demo users do not exist in the new company.
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.Client("beta.localhost").LoginRawAsync(Demo.Ana)).StatusCode);

        var betaCs = new NpgsqlConnectionStringBuilder(factory.AdminConnectionString) { Database = "tms_beta" }.ConnectionString;
        Assert.Equal(1L, await ScalarAsync(betaCs, "SELECT has_table_privilege('tms_app_beta', 'transport.orders', 'INSERT')::int"));
        Assert.Equal(0L, await ScalarAsync(betaCs, "SELECT has_schema_privilege('tms_app_beta', 'transport', 'CREATE')::int"));
        Assert.True(await ScalarAsync(factory.AdminConnectionString, "SELECT count(*) FROM pg_stat_activity WHERE usename = 'tms_app_demo'") > 0);

        var dup = new HttpRequestMessage(HttpMethod.Post, "/platform/tenants") { Content = JsonContent.Create(new { key = "beta", name = "x", hosts = new[] { "x.localhost" }, admin = new { email = "a@b.c", displayName = "a", password = "Password123" } }) };
        dup.Headers.Add("X-Platform-Key", TmsFactory.PlatformKey);
        Assert.Equal("tenant_exists", (await ApiClient.JsonAsync(await platform.SendAsync(dup), 409))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Repeated_failed_logins_lock_the_account_and_the_login_endpoint_is_rate_limited()
    {
        var milan = await factory.Client().LoginAsync(Demo.Milan);
        await ApiClient.JsonAsync(await milan.PostAsync("/api/users", new { email = "lock.me@primer.example", displayName = "Lock Me", password = "LockMe123!", roles = new[] { "fleet" } }), 201);
        var api = factory.Client();
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await api.LoginRawAsync("lock.me@primer.example", "wrong")).StatusCode);
        var locked = await api.LoginRawAsync("lock.me@primer.example", "LockMe123!");
        var problem = await ApiClient.JsonAsync(locked, 423);
        Assert.Equal("account_locked", problem["code"]!.GetValue<string>());
        Assert.NotNull(problem["params"]!["lockedUntil"]);

        using var limited = factory.WithWebHostBuilder(b => b.UseSetting("Security:LoginRateLimit:PermitPerMinute", "3"));
        var client = new ApiClient(limited.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost") }));
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++) codes.Add((await client.LoginRawAsync("nobody@primer.example", "x")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, codes[^1]);
        var last = await client.LoginRawAsync("nobody@primer.example", "x");
        Assert.Equal("too_many_requests", (await ApiClient.JsonAsync(last, 429))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Documents_are_required_per_leg()
    {
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        var status = await ana.GetJsonAsync($"/api/documents/order-status/{Demo.Order0184}");
        Assert.Equal(4, status["requiredCount"]!.GetValue<int>());
        Assert.True(status["acceptedCount"]!.GetValue<int>() >= 3);
        var legs = status["legs"]!.AsArray();
        Assert.Equal(2, legs.Count);
        Assert.Empty(legs[0]!["missing"]!.AsArray());

        var ambiguous = await ana.PostAsync("/api/documents", ApiClient.File("pod", ("orderId", Demo.Order0184)), Guid.NewGuid().ToString());
        var problem = await ApiClient.JsonAsync(ambiguous, 422);
        Assert.Equal("leg_required", problem["code"]!.GetValue<string>());
        Assert.Equal("2", problem["params"]!["legs"]!.GetValue<string>());

        var order179 = await ana.GetJsonAsync($"/api/documents/order-status/{SeedDemo.Order0179}");
        Assert.Equal(["pod"], order179["missing"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal([1], order179["missingLegs"]!.AsArray().Select(x => x!.GetValue<int>()));
    }

    [Fact]
    public async Task Revenue_allocation_by_rule_preview_and_apply_with_manual_override()
    {
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        var url = $"/api/finance/orders/{Demo.Order0184}/revenue-allocations/compute";
        var palletKm = await ApiClient.JsonAsync(await jelena.PostAsync(url, new { rule = "palletKm", directAmount = "40.00", apply = false }), 200);
        var amounts = palletKm.AsArray().ToDictionary(a => a!["tripNumber"]?.GetValue<string>() ?? "direct", a => a!["amount"]!["amount"]!.GetValue<string>());
        Assert.Equal("505.26", amounts["T-0410"]); // 12 pal × 240 km vs 12 × 330 km of 1,200
        Assert.Equal("694.74", amounts["T-0412"]);
        Assert.Equal("40.00", amounts["direct"]);

        var equal = await ApiClient.JsonAsync(await jelena.PostAsync(url, new { rule = "equalPerTrip", directAmount = "40.00", apply = true }), 200);
        Assert.All(equal.AsArray().Where(a => a!["tripNumber"] is not null), a => Assert.Equal("600.00", a!["amount"]!["amount"]!.GetValue<string>()));
        var saved = await jelena.GetJsonAsync($"/api/finance/orders/{Demo.Order0184}/revenue-allocations");
        Assert.Equal(3, saved.AsArray().Count);
        var tooMuch = await jelena.PostAsync(url, new { rule = "equalPerTrip", directAmount = "5000.00", apply = false });
        Assert.Equal("invalid_direct_amount", (await ApiClient.JsonAsync(tooMuch, 422))["code"]!.GetValue<string>());

        // Manual override back to the seeded split (300 + 900 + 40).
        var manual = await ApiClient.JsonAsync(await jelena.PutAsync($"/api/finance/orders/{Demo.Order0184}/revenue-allocations", new
        {
            allocations = new object[]
            {
                new { tripId = SeedDemo.Trip0410, amount = "300.00" }, new { tripId = Demo.Trip0412, amount = "900.00" }, new { tripId = (string?)null, amount = "40.00" },
            },
        }), 200);
        Assert.Equal(3, manual.AsArray().Count);
    }

    [Fact]
    public async Task Incoming_invoice_file_first_then_fields_on_a_settlement()
    {
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        var settlement = (await jelena.GetJsonAsync($"/api/finance/settlements?tripId={SeedDemo.Trip0410}")).AsArray()[0]!;
        var doc = await ApiClient.JsonAsync(await jelena.PostAsync("/api/documents",
            ApiClient.File("incomingInvoice", ("tripId", SeedDemo.Trip0410.ToString())), Guid.NewGuid().ToString()), 201);
        var url = $"/api/finance/settlements/{settlement["id"]}/incoming-invoice";
        await ApiClient.JsonAsync(await jelena.PostAsync(url, new { documentId = doc["id"] }), 200);
        var costs = await jelena.GetJsonAsync($"/api/finance/costs?tripId={SeedDemo.Trip0410}");
        Assert.Equal(doc["id"]!.GetValue<string>(), costs[0]!["incomingDocumentId"]!.GetValue<string>());
        var done = await ApiClient.JsonAsync(await jelena.PostAsync(url, new { documentId = doc["id"], invoiceNumber = "GOR-123", amount = "200.00", currency = "EUR" }), 200);
        Assert.Equal("200.00", done["costBasis"]!["amount"]!.GetValue<string>());
        costs = await jelena.GetJsonAsync($"/api/finance/costs?tripId={SeedDemo.Trip0410}");
        Assert.Equal("GOR-123", costs[0]!["incomingInvoiceNumber"]!.GetValue<string>());
        var wrongCurrency = await jelena.PostAsync(url, new { invoiceNumber = "X", amount = "1.00", currency = "RSD" });
        Assert.Equal(422, (int)wrongCurrency.StatusCode);
    }

    [Fact]
    public async Task Demo_dates_are_relative_to_the_seeding_day()
    {
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        var f98 = (await jelena.GetJsonAsync("/api/invoices")).AsArray().Single(i => i!["number"]!.GetValue<string>() == "F-2026-0098")!;
        Assert.Equal(SeedDemo.D(2026, 11, 28).ToString("yyyy-MM-dd"), f98["dueDate"]!.GetValue<string>());
        Assert.Equal(SeedDemo.Today.AddDays(-3), SeedDemo.D(2026, 11, 28));
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        var trip = await ana.GetJsonAsync($"/api/trips/{Demo.Trip0415}");
        Assert.Equal(SeedDemo.Today.AddDays(1).ToString("yyyy-MM-dd"), trip["planDate"]!.GetValue<string>());
    }

    [Fact]
    public async Task Work_overview_is_served_from_the_event_fed_read_model()
    {
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        await ana.GetJsonAsync("/api/work-overview");
        Assert.True(await ScalarAsync(factory.TenantConnectionString, "SELECT count(*) FROM reporting.work_items") > 0);
        Assert.True(await ScalarAsync(factory.TenantConnectionString, "SELECT count(*) FROM reporting.order_flows WHERE status = 'active'") > 0);
        Assert.Equal(5L, await ScalarAsync(factory.TenantConnectionString, "SELECT count(*) FROM reporting.projection_markers"));
    }
}

[Collection(TmsCollection.Name)]
public class DemoResetTests(TmsFactory factory)
{
    [Fact]
    public async Task Demo_reset_reseeds_the_demo_company_without_restarting()
    {
        var stefan = await factory.Client().LoginAsync(Demo.Stefan);
        var created = await ApiClient.JsonAsync(await stefan.PostAsync("/api/orders", new { }), 201);

        var http = factory.Client().Http;
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, (await http.PostAsync("/platform/demo/reset", null)).StatusCode);
        var req = new HttpRequestMessage(HttpMethod.Post, "/platform/demo/reset");
        req.Headers.Add("X-Platform-Key", TmsFactory.PlatformKey);
        var reset = await ApiClient.JsonAsync(await http.SendAsync(req), 200);
        Assert.Equal("tms_demo", reset["databaseName"]!.GetValue<string>());

        // Old sessions point at users of the dropped database: sign in again.
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        Assert.Equal(HttpStatusCode.NotFound, (await ana.Http.GetAsync($"/api/orders/{created["id"]}")).StatusCode);
        Assert.Equal("N-2026-0184", (await ana.GetJsonAsync($"/api/orders/{Demo.Order0184}"))["number"]!.GetValue<string>());
        Assert.NotEmpty((await ana.GetJsonAsync("/api/work-overview"))["items"]!.AsArray());
    }
}
