using System.Net;
using System.Text.Json.Nodes;
using SeedDemo = Tms.Shared.Infrastructure.Seed.Demo;

namespace Tms.IntegrationTests;

[Collection(TmsCollection.Name)]
public class OfficeListTests(TmsFactory factory)
{
    private static string? S(JsonNode? n) => n?.GetValue<string>();

    [Fact]
    public async Task Order_list_is_enriched_filtered_and_paged()
    {
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        var res = await ana.Http.GetAsync("/api/orders?status=active&page=1&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var total = int.Parse(res.Headers.GetValues("X-Total-Count").Single());
        Assert.True(total >= 5);
        Assert.Equal(2, JsonNode.Parse(await res.Content.ReadAsStringAsync())!.AsArray().Count);

        var all = await ana.GetJsonAsync("/api/orders?pageSize=200");
        var o184 = all.AsArray().Single(o => S(o!["number"]) == "N-2026-0184")!;
        Assert.Equal("Ana Marković", S(o184["ownerName"]));
        Assert.Equal(["T-0410", "T-0412"], o184["tripNumbers"]!.AsArray().Select(x => S(x)));
        Assert.Equal(4, o184["documents"]!["total"]!.GetValue<int>());
        Assert.Equal(570m, o184["distanceKm"]!.GetValue<decimal>());
        Assert.Equal("RS", S(o184["originCountry"]));
        Assert.Equal("BG", S(o184["destinationCountry"]));
        Assert.Equal("export", S(o184["transportMode"]));
        Assert.Equal("mixed", S(o184["realization"]));
        Assert.Contains(S(o184["toCashState"]), new[] { "planned", "delivered", "documented", "invoiced", "paid" });
        Assert.Contains(S(o184["invoicing"]), new[] { "notReady", "ready", "invoiced" });
        Assert.Contains(S(o184["payment"]), new[] { "partiallyPaid", "paid" });

        var o187 = all.AsArray().Single(o => S(o!["number"]) == "N-2026-0187")!;
        Assert.Equal("urgent", S(o187["problemUrgency"]));
        Assert.NotNull(o187["problem"]!["code"]);
        Assert.Equal("domestic", S(o187["transportMode"]));
        Assert.Null(o187["payment"]);

        var exports = await ana.GetJsonAsync("/api/orders?transportMode=export&pageSize=200");
        Assert.Contains(exports.AsArray(), o => S(o!["number"]) == "N-2026-0184");
        Assert.DoesNotContain(exports.AsArray(), o => S(o!["number"]) == "N-2026-0187");
        var problems = await ana.GetJsonAsync("/api/orders?hasProblem=true&pageSize=200");
        Assert.All(problems.AsArray(), o => Assert.NotNull(o!["problem"]));
        var created = await ana.GetJsonAsync($"/api/orders?dateField=created&from={SeedDemo.Today.AddDays(-1):yyyy-MM-dd}&to={SeedDemo.Today:yyyy-MM-dd}&pageSize=200");
        Assert.All(created.AsArray(), o => Assert.True(o!["createdAt"]!.GetValue<DateTimeOffset>() >= SeedDemo.At(11, 30, 0)));
    }

    [Fact]
    public async Task Trip_list_has_orders_position_and_problem()
    {
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        var day = SeedDemo.D(2026, 12, 1).ToString("yyyy-MM-dd");
        var t412 = (await ana.GetJsonAsync($"/api/trips?date={day}")).AsArray().Single(t => S(t!["number"]) == "T-0412")!;
        Assert.Equal(["N-2026-0184"], t412["orderNumbers"]!.AsArray().Select(x => S(x)));
        var now = S(t412["now"]!["code"]);
        Assert.Contains(now, new[] { "trip_now_driving", "trip_now_at_stop", "trip_now_completed" });
        if (now == "trip_now_driving")
        {
            Assert.Equal("Plovdiv", S(t412["now"]!["params"]!["to"]));
            Assert.Equal("Plovdiv", S(t412["next"]!["params"]!["place"]));
            Assert.NotNull(t412["next"]!["params"]!["eta"]);
        }
        var sub = await ana.GetJsonAsync($"/api/trips?date={day}&carrierType=subcontracted");
        Assert.All(sub.AsArray(), t => Assert.Equal("subcontracted", S(t!["carrierType"])));
        var t415 = (await ana.GetJsonAsync($"/api/trips?date={SeedDemo.D(2026, 12, 2):yyyy-MM-dd}&hasProblem=true")).AsArray().Single(t => S(t!["number"]) == "T-0415")!;
        Assert.Equal("urgent", S(t415["problemUrgency"]));
        Assert.Equal("trip_now_not_started", S(t415["now"]!["code"]));
    }

    [Fact]
    public async Task Saved_views_and_preferences_are_per_user_with_team_sharing()
    {
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        var view = await ApiClient.JsonAsync(await ana.PostAsync("/api/me/views", new { screen = "orders", name = "Izvoz ove nedelje", shared = true, state = new { filters = new { transportMode = "export" } } }), 201);
        Assert.Equal("export", S(view["state"]!["filters"]!["transportMode"]));
        Assert.Contains((await ana.GetJsonAsync("/api/me/views?screen=orders")).AsArray(), v => S(v!["id"]) == S(view["id"]));

        var stefan = await factory.Client().LoginAsync(Demo.Stefan); // other team
        Assert.DoesNotContain((await stefan.GetJsonAsync("/api/me/views?screen=orders")).AsArray(), v => S(v!["id"]) == S(view["id"]));
        var foreign = await stefan.PutAsync($"/api/me/views/{view["id"]}", new { name = "x", shared = false, state = new { }, version = view["version"]!.GetValue<uint>() });
        Assert.Equal("not_view_owner", S((await ApiClient.JsonAsync(foreign, 403))["code"]));

        var updated = await ApiClient.JsonAsync(await ana.PutAsync($"/api/me/views/{view["id"]}", new { name = "Izvoz", shared = false, state = new { page = 2 }, version = view["version"]!.GetValue<uint>() }), 200);
        Assert.Equal("Izvoz", S(updated["name"]));
        Assert.Equal(HttpStatusCode.NoContent, (await ana.SendAsync(HttpMethod.Delete, $"/api/me/views/{view["id"]}")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await ana.Http.GetAsync("/api/me/preferences/orders.columns")).StatusCode);
        await ApiClient.JsonAsync(await ana.PutAsync("/api/me/preferences/orders.columns", new { value = new { hidden = new[] { "distanceKm" }, density = "compact" } }), 200);
        var pref = await ana.GetJsonAsync("/api/me/preferences/orders.columns");
        Assert.Equal("compact", S(pref["value"]!["density"]));
        Assert.Equal(HttpStatusCode.NotFound, (await stefan.Http.GetAsync("/api/me/preferences/orders.columns")).StatusCode);
    }

    [Fact]
    public async Task Bulk_owner_change_and_assignable_users()
    {
        var stefan = await factory.Client().LoginAsync(Demo.Stefan);
        var users = await stefan.GetJsonAsync("/api/users/assignable");
        Assert.DoesNotContain(users.AsArray(), u => S(u!["id"]) == Demo.UserMilos); // drivers cannot own orders
        Assert.Contains(users.AsArray(), u => S(u!["id"]) == Demo.UserStefan);

        var missing = Guid.NewGuid();
        var res = await ApiClient.JsonAsync(await stefan.PostAsync("/api/orders/bulk/owner", new { orderIds = new[] { Guid.Parse(Demo.Order0187), missing }, ownerUserId = Demo.UserStefan }), 200);
        Assert.Equal(1, res["updated"]!.GetValue<int>());
        Assert.Equal("not_found", S(res["failed"]![0]!["code"]));
        Assert.Contains((await stefan.GetJsonAsync($"/api/orders?ownerUserId={Demo.UserStefan}&pageSize=200")).AsArray(), o => S(o!["number"]) == "N-2026-0187");
        var history = await stefan.GetJsonAsync($"/api/orders/{Demo.Order0187}/history");
        Assert.Contains(history.AsArray(), h => S(h!["code"]) == "owner_changed");

        var driverOwner = await stefan.PostAsync("/api/orders/bulk/owner", new { orderIds = new[] { Guid.Parse(Demo.Order0187) }, ownerUserId = Demo.UserMilos });
        Assert.Equal("owner_not_assignable", S((await ApiClient.JsonAsync(driverOwner, 422))["code"]));
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        Assert.Equal(HttpStatusCode.Forbidden, (await jelena.PostAsync("/api/orders/bulk/owner", new { orderIds = new[] { Guid.Parse(Demo.Order0187) }, ownerUserId = Demo.UserAna })).StatusCode);
        await ApiClient.JsonAsync(await stefan.PostAsync("/api/orders/bulk/owner", new { orderIds = new[] { Guid.Parse(Demo.Order0187) }, ownerUserId = Demo.UserAna }), 200);
    }

    [Fact]
    public async Task Notifications_from_seeded_overdue_invoices_and_new_documents()
    {
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        var feed = await jelena.PollJsonAsync("/api/me/notifications", f => f["items"]!.AsArray().Any(i => S(i!["message"]!["code"]) == "notify_invoice_overdue"));
        var overdue = feed["items"]!.AsArray().First(i => S(i!["message"]!["code"]) == "notify_invoice_overdue")!;
        Assert.Equal("money", S(overdue["category"]));
        Assert.Equal("invoice", S(overdue["target"]!["type"]));

        var ana = await factory.Client().LoginAsync(Demo.Ana);
        await ApiClient.JsonAsync(await ana.PostAsync("/api/documents", ApiClient.File("receipt", ("orderId", SeedDemo.Order0179.ToString())), Guid.NewGuid().ToString()), 201);
        feed = await jelena.PollJsonAsync("/api/me/notifications?unreadOnly=true",
            f => f["items"]!.AsArray().Any(i => S(i!["message"]!["code"]) == "notify_document_submitted" && S(i["message"]!["params"]!["kind"]) == "receipt"));
        Assert.True(feed["unread"]!.GetValue<int>() >= 1);

        var first = S(feed["items"]![0]!["id"]);
        Assert.Equal(HttpStatusCode.NoContent, (await jelena.PostAsync($"/api/me/notifications/{first}/read")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await jelena.PostAsync("/api/me/notifications/read-all")).StatusCode);
        Assert.Equal(0, (await jelena.GetJsonAsync("/api/me/notifications"))["unread"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.NotFound, (await ana.PostAsync($"/api/me/notifications/{first}/read")).StatusCode); // not hers
    }

    [Fact]
    public async Task Weekly_results_and_month_summary()
    {
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        var from = SeedDemo.D(2026, 11, 23).ToString("yyyy-MM-dd");
        var to = SeedDemo.D(2026, 12, 6).ToString("yyyy-MM-dd");
        var weeks = await jelena.GetJsonAsync($"/api/reporting/weekly-results?from={from}&to={to}");
        Assert.True(weeks.AsArray().Count >= 2);
        Assert.All(weeks.AsArray(), w => Assert.Equal(DayOfWeek.Monday, DateOnly.Parse(S(w!["weekStart"])!).DayOfWeek));
        var revenue = weeks.AsArray().Sum(w => decimal.Parse(S(w!["revenue"]!["amount"])!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(revenue >= 1200m); // T-0410 300 + T-0412 900 (+ others)
        Assert.True(weeks.AsArray().Sum(w => w!["trips"]!.GetValue<int>()) >= 3);

        var month = await jelena.GetJsonAsync($"/api/reporting/month-summary?month={SeedDemo.Today:yyyy-MM}");
        Assert.True(month["openInvoices"]!.GetValue<int>() >= 1);
        Assert.NotNull(month["openReceivables"]!["amount"]);

        var ana = await factory.Client().LoginAsync(Demo.Ana);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.Http.GetAsync($"/api/reporting/weekly-results?from={from}&to={to}")).StatusCode);
        var bad = await jelena.Http.GetAsync($"/api/reporting/weekly-results?from={to}&to={from}");
        Assert.Equal("invalid_range", S((await ApiClient.JsonAsync(bad, 422))["code"]));
    }
}
