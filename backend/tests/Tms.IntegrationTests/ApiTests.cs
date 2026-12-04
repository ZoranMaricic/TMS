using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Npgsql;

namespace Tms.IntegrationTests;

[Collection(TmsCollection.Name)]
public class PlatformTests(TmsFactory factory)
{
    [Fact]
    public async Task Unknown_host_is_404_and_known_host_resolves_the_tenant()
    {
        var unknown = await factory.Client("unknown.example").Http.GetAsync("/api/auth/antiforgery");
        var body = await ApiClient.JsonAsync(unknown, 404);
        Assert.Equal("unknown_tenant", body["code"]!.GetValue<string>());
        Assert.NotNull(body["requestId"]);

        var ok = await factory.Client().Http.GetAsync("/api/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.True(ok.Headers.Contains("X-Request-Id"));
    }

    [Fact]
    public async Task Login_me_roles_and_permissions()
    {
        var api = factory.Client();
        var bad = await api.LoginRawAsync(Demo.Ana, "wrong-password");
        Assert.Equal("invalid_credentials", (await ApiClient.JsonAsync(bad, 401))["code"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Http.GetAsync("/api/auth/me")).StatusCode);
        await api.LoginAsync(Demo.Ana);
        var me = await api.GetJsonAsync("/api/auth/me");
        Assert.Equal("Ana Marković", me["displayName"]!.GetValue<string>());
        Assert.Equal("dispatcher", me["roles"]![0]!["code"]!.GetValue<string>());
        Assert.Contains("dispatch.write", me["permissions"]!.AsArray().Select(p => p!.GetValue<string>()));
        Assert.Equal("Primer firma d.o.o.", me["tenant"]!["name"]!.GetValue<string>());

        var driver = await factory.Client().LoginAsync(Demo.Milos);
        var dme = await driver.GetJsonAsync("/api/auth/me");
        Assert.Equal(Demo.DriverPetrovic, dme["driverId"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Forbidden, (await driver.Http.GetAsync("/api/orders")).StatusCode);

        var manager = await factory.Client().LoginAsync(Demo.Milan);
        Assert.Equal(HttpStatusCode.OK, (await manager.Http.GetAsync("/api/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsync($"/api/trips/{Demo.Trip0415}/plan/validate")).StatusCode);
    }

    [Fact]
    public async Task Writes_without_antiforgery_token_are_rejected()
    {
        var api = await factory.Client().LoginAsync(Demo.Ana);
        var res = await api.SendAsync(HttpMethod.Post, $"/api/trips/{Demo.Trip0415}/plan/validate", antiforgery: false);
        Assert.Equal("antiforgery_invalid", (await ApiClient.JsonAsync(res, 400))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task OpenApi_document_is_served_with_operation_ids()
    {
        var doc = await factory.Client().GetJsonAsync("/openapi/v1.json");
        Assert.StartsWith("3.0", doc["openapi"]!.GetValue<string>());
        var paths = doc["paths"]!.AsObject();
        Assert.True(paths.ContainsKey("/api/trips/{id}/plan/confirm"));
        Assert.True(paths.ContainsKey("/api/work-overview"));
        Assert.Equal("confirmTripPlan", paths["/api/trips/{id}/plan/confirm"]!["post"]!["operationId"]!.GetValue<string>());
        // Code is English-only: the contract must not carry Serbian text.
        Assert.DoesNotMatch("[čćžšđČĆŽŠĐ]", doc.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        foreach (var (_, item) in paths)
        foreach (var (_, op) in item!.AsObject())
            Assert.False(string.IsNullOrEmpty(op!["operationId"]?.GetValue<string>()));
    }

    [Fact]
    public async Task Optimistic_concurrency_stale_version_returns_409()
    {
        var api = await factory.Client().LoginAsync(Demo.Stefan);
        var party = await api.GetJsonAsync($"/api/parties/{Demo.ClientGama}");
        var version = party["version"]!.GetValue<uint>();
        object Body(uint v, string phone) => new
        {
            name = "Gama Logistik d.o.o.", taxId = "104567890", city = "Pančevo", country = "RS", phone, kinds = new[] { "client" },
            isBlocked = false, paymentTermsDays = 30, version = v,
        };
        await ApiClient.JsonAsync(await api.PutAsync($"/api/parties/{Demo.ClientGama}", Body(version, "+381 13 1")), 200);
        var stale = await api.PutAsync($"/api/parties/{Demo.ClientGama}", Body(version, "+381 13 2"));
        Assert.Equal("concurrency_conflict", (await ApiClient.JsonAsync(stale, 409))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Work_overview_lists_exceptions_and_counters_from_the_seed()
    {
        var api = await factory.Client().LoginAsync(Demo.Ana);
        var w = await api.GetJsonAsync("/api/work-overview");
        var items = w["items"]!.AsArray().Select(i => i!).ToList();
        var codes = items.Select(i => i["message"]!["code"]!.GetValue<string>()).ToList();
        var capacity = items.First(i => i["message"]!["code"]!.GetValue<string>() == "segment_capacity_exceeded");
        Assert.Equal("B → C", capacity["message"]!["params"]!["segment"]!.GetValue<string>());
        Assert.Equal("T-0415", capacity["message"]!["params"]!["trip"]!.GetValue<string>());
        Assert.Equal("open_plan", capacity["action"]!["kind"]!.GetValue<string>());
        Assert.Contains("invoice_overdue", codes);
        Assert.Contains(items, i => i["message"]!["code"]!.GetValue<string>() == "documents_missing"
                                    && i["message"]!["params"]!["kinds"]!.GetValue<string>() == "pod");
        Assert.True(w["counters"]!["overdueInvoices"]!.GetValue<int>() >= 1);
        Assert.Equal("urgent", w["items"]![0]!["urgency"]!.GetValue<string>());

        var orders = await api.GetJsonAsync("/api/reporting/my-orders");
        var o184 = orders.AsArray().Single(o => o!["number"]!.GetValue<string>() == "N-2026-0184")!;
        Assert.Equal("done", o184["plan"]!["state"]!.GetValue<string>());
        // Depending on test order (and read-model lag) N-2026-0184 is advance-paid, invoiced or fully paid.
        Assert.Contains(o184["billing"]!["message"]!["code"]!.GetValue<string>(), new[] { "billing_advance_received", "billing_invoiced", "billing_paid" });
        Assert.Equal("EUR", o184["billing"]!["message"]!["params"]!["currency"]!.GetValue<string>());

        var history = await api.GetJsonAsync($"/api/orders/{Demo.Order0184}/history");
        Assert.Contains(history.AsArray(), h => h!["code"]!.GetValue<string>() == "plan_confirmed" && h["params"]!["trip"]!.GetValue<string>() == "T-0412");

        Assert.NotEmpty((await api.GetJsonAsync("/api/orders?status=active")).AsArray()); // camelCase enum in the query
        var search = await api.GetJsonAsync("/api/search?q=BG-123");
        Assert.Contains(search["groups"]!.AsArray(), g => g!["type"]!.GetValue<string>() == "vehicle");
    }
}

[Collection(TmsCollection.Name)]
public class PlanningTests(TmsFactory factory)
{
    [Fact]
    public async Task Confirming_the_design_draft_returns_409_with_segment_resource_and_mass_problems()
    {
        var api = await factory.Client().LoginAsync(Demo.Ana);
        var trip = await api.GetJsonAsync($"/api/trips/{Demo.Trip0415}");
        Assert.Equal(14, trip["segments"]![1]!["pallets"]!.GetValue<int>());
        var res = await api.PostAsync($"/api/trips/{Demo.Trip0415}/plan/confirm", new { version = trip["version"]!.GetValue<uint>() }, Guid.NewGuid().ToString());
        var problem = await ApiClient.JsonAsync(res, 409);
        Assert.Equal("plan_conflict", problem["code"]!.GetValue<string>());
        var codes = problem["problems"]!.AsArray().Select(p => p!["code"]!.GetValue<string>()).ToList();
        Assert.Contains("segment_capacity_exceeded", codes);
        Assert.Equal("3", problem["params"]!["count"]!.GetValue<string>());
        Assert.Contains("resource_conflict", codes);
        Assert.Contains("mass_unknown", codes);
        Assert.Equal("conflict", (await api.GetJsonAsync($"/api/trips/{Demo.Trip0415}"))["planState"]!.GetValue<string>());
    }

    [Fact]
    public async Task Database_exclusion_constraint_rejects_overlapping_confirmed_reservations()
    {
        await using var conn = new NpgsqlConnection(factory.TenantConnectionString);
        await conn.OpenAsync();
        async Task Insert(string start, string end, string status = "Confirmed")
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO fleet.reservations (id, resource_type, resource_id, kind, source_id, label, starts_at, ends_at, status, created_at)
                VALUES (gen_random_uuid(), 'Vehicle', @r, 'Trip', gen_random_uuid(), 'test', @s::timestamptz, @e::timestamptz, @st, now())
                """, conn);
            cmd.Parameters.AddWithValue("r", Guid.Parse(Demo.VehicleNs456));
            cmd.Parameters.AddWithValue("s", start);
            cmd.Parameters.AddWithValue("e", end);
            cmd.Parameters.AddWithValue("st", status);
            await cmd.ExecuteNonQueryAsync();
        }
        await Insert("2027-01-10T08:00Z", "2027-01-10T12:00Z");
        await Insert("2027-01-10T12:00Z", "2027-01-10T14:00Z"); // touching is fine: [)
        await Insert("2027-01-10T09:00Z", "2027-01-10T10:00Z", "Released"); // released does not block
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Insert("2027-01-10T11:00Z", "2027-01-10T13:00Z"));
        Assert.Equal(PostgresErrorCodes.ExclusionViolation, ex.SqlState);
    }

    private static async Task<string> CreateHandedOverOrderAsync(TmsFactory factory, string pickupDay)
    {
        var sales = await factory.Client().LoginAsync(Demo.Stefan);
        var order = await ApiClient.JsonAsync(await sales.PostAsync("/api/orders", new
        {
            clientId = Demo.ClientAlfa, team = "Dispečing Beograd", currency = "EUR",
            salesLines = new[] { new { description = "Prevoz", quantity = 1, unit = "pcs", amount = new { amount = "500.00", currency = "EUR" } } },
            lots = new[] { new { description = "Roba", pallets = 4, massKg = 1000, adr = false } },
            pickup = new { city = "Beograd", country = "RS" }, pickupFrom = $"{pickupDay}T07:00:00Z", pickupTo = $"{pickupDay}T08:00:00Z",
            delivery = new { city = "Niš", country = "RS" }, deliveryFrom = $"{pickupDay}T11:00:00Z", deliveryTo = $"{pickupDay}T12:00:00Z",
        }), 201);
        var id = order["id"]!.GetValue<string>();
        var handed = await ApiClient.JsonAsync(await sales.PostAsync($"/api/orders/{id}/handover"), 200);
        Assert.Equal("active", handed["status"]!.GetValue<string>());
        return handed["lots"]![0]!["legs"]![0]!["id"]!.GetValue<string>();
    }

    [Fact]
    public async Task Two_trips_confirmed_concurrently_on_the_same_vehicle_one_wins_one_gets_409()
    {
        var api = await factory.Client().LoginAsync(Demo.Ana);
        var trips = new List<(string Id, uint Version)>();
        foreach (var day in new[] { "2027-02-01", "2027-02-01" })
        {
            var leg = await CreateHandedOverOrderAsync(factory, day);
            var trip = await ApiClient.JsonAsync(await api.PostAsync("/api/trips", new
            {
                planDate = day, carrierType = "own", vehicleId = Demo.VehicleNs456, driverId = trips.Count == 0 ? Demo.DriverPetrovic : Demo.DriverNikolic,
            }), 201);
            var withLoad = await ApiClient.JsonAsync(await api.PostAsync($"/api/trips/{trip["id"]}/loads", new { legId = leg }), 200);
            Assert.Empty(withLoad["problems"]!.AsArray());
            trips.Add((withLoad["id"]!.GetValue<string>(), withLoad["version"]!.GetValue<uint>()));
        }

        var results = await Task.WhenAll(trips.Select(t =>
            api.PostAsync($"/api/trips/{t.Id}/plan/confirm", new { version = t.Version }, Guid.NewGuid().ToString())));
        var codes = results.Select(r => (int)r.StatusCode).OrderBy(c => c).ToList();
        Assert.Equal([200, 409], codes);
        var loser = await ApiClient.JsonAsync(results.Single(r => r.StatusCode == HttpStatusCode.Conflict), 409);
        Assert.Contains(loser["problems"]!.AsArray(), p => p!["code"]!.GetValue<string>() == "resource_conflict");

        await using var conn = new NpgsqlConnection(factory.TenantConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM fleet.reservations WHERE resource_id = @r AND status = 'Confirmed' AND starts_at::date = '2027-02-01'", conn);
        cmd.Parameters.AddWithValue("r", Guid.Parse(Demo.VehicleNs456));
        Assert.Equal(1L, await cmd.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Driver_acknowledges_plan_and_stop_events_are_idempotent()
    {
        var api = await factory.Client().LoginAsync(Demo.Milos);
        var trips = await api.GetJsonAsync("/api/driver/trips");
        var t409 = trips["upcoming"]!.AsArray().Concat(new[] { trips["current"] }).Single(t => t?["number"]?.GetValue<string>() == "T-0409")!;
        Assert.True(t409["planChanged"]!.GetValue<bool>());
        Assert.Equal(3, t409["acknowledgedVersion"]!.GetValue<int>());

        var stale = await api.PostAsync($"/api/driver/trips/{Demo.Trip0409}/acknowledge", new { planVersion = 3 }, Guid.NewGuid().ToString());
        Assert.Equal("plan_version_outdated", (await ApiClient.JsonAsync(stale, 409))["code"]!.GetValue<string>());
        var acked = await ApiClient.JsonAsync(await api.PostAsync($"/api/driver/trips/{Demo.Trip0409}/acknowledge", new { planVersion = 4 }, Guid.NewGuid().ToString()), 200);
        Assert.False(acked["planChanged"]!.GetValue<bool>());

        var missingKey = await api.PostAsync($"/api/driver/trips/{Demo.Trip0409}/stops/{acked["stops"]![0]!["stopId"]}/events", new { type = "arrived" });
        Assert.Equal("idempotency_key_required", (await ApiClient.JsonAsync(missingKey, 400))["code"]!.GetValue<string>());

        var stop = acked["stops"]![0]!["stopId"]!.GetValue<string>();
        var key = Guid.NewGuid().ToString();
        var first = await api.PostAsync($"/api/driver/trips/{Demo.Trip0409}/stops/{stop}/events", new { type = "arrived" }, key);
        var firstBody = await first.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var replay = await api.PostAsync($"/api/driver/trips/{Demo.Trip0409}/stops/{stop}/events", new { type = "arrived" }, key);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.True(replay.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(firstBody, await replay.Content.ReadAsStringAsync());
        var reused = await api.PostAsync($"/api/driver/trips/{Demo.Trip0409}/stops/{stop}/events", new { type = "workDone" }, key);
        Assert.Equal("idempotency_key_reused", (await ApiClient.JsonAsync(reused, 422))["code"]!.GetValue<string>());

        // A retry with a NEW key after the event was recorded is also harmless (natural idempotency).
        var again = await ApiClient.JsonAsync(await api.PostAsync($"/api/driver/trips/{Demo.Trip0409}/stops/{stop}/events", new { type = "arrived" }, Guid.NewGuid().ToString()), 200);
        Assert.True(again["alreadyRecorded"]!.GetValue<bool>());

        var other = await factory.Client().LoginAsync("dragan.nikolic@primer.example");
        Assert.Equal(HttpStatusCode.NotFound, (await other.Http.GetAsync($"/api/driver/trips/{Demo.Trip0409}")).StatusCode);
    }
}

[Collection(TmsCollection.Name)]
public class OrderToCashTests(TmsFactory factory)
{
    [Fact]
    public async Task Delivery_POD_single_final_invoice_advance_once_and_payment_allocation()
    {
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);

        // Finish the subcontracted leg Niš → Plovdiv (dispatcher records it manually).
        var trip = await ana.GetJsonAsync($"/api/trips/{Demo.Trip0412}");
        var stop = trip["stops"]![1]!["id"]!.GetValue<string>();
        await ApiClient.JsonAsync(await ana.PostAsync($"/api/trips/{Demo.Trip0412}/stops/{stop}/events", new { type = "arrived" }), 200);
        var done = await ApiClient.JsonAsync(await ana.PostAsync($"/api/trips/{Demo.Trip0412}/stops/{stop}/events", new { type = "workDone" }), 200);
        Assert.Equal("completed", done["executionState"]!.GetValue<string>());

        // TripCompleted → (outbox) → Finance opens the settlement.
        JsonNode? settlement = null;
        for (var i = 0; i < 40 && settlement is null; i++)
        {
            var list = await jelena.GetJsonAsync($"/api/finance/settlements?tripId={Demo.Trip0412}");
            settlement = list.AsArray().FirstOrDefault();
            if (settlement is null) await Task.Delay(250);
        }
        Assert.NotNull(settlement);
        Assert.Equal("900.00", settlement!["revenue"]!["amount"]!.GetValue<string>());
        Assert.Equal("180.00", settlement["contribution"]!["amount"]!.GetValue<string>());

        // Final invoice is blocked until POD is accepted.
        var preview = await jelena.GetJsonAsync($"/api/invoices/final-preview?orderId={Demo.Order0184}");
        Assert.False(preview["canIssue"]!.GetValue<bool>());
        var blocked = await jelena.PostAsync("/api/invoices/final", new { orderId = Demo.Order0184 }, Guid.NewGuid().ToString());
        Assert.Equal(422, (int)blocked.StatusCode);

        var doc = await ApiClient.JsonAsync(await jelena.PostAsync("/api/documents",
            ApiClient.File("pod", ("orderId", Demo.Order0184), ("tripId", Demo.Trip0412)), Guid.NewGuid().ToString()), 201);
        await ApiClient.JsonAsync(await jelena.PostAsync($"/api/documents/{doc["id"]}/accept", new { }), 200);
        preview = await jelena.GetJsonAsync($"/api/invoices/final-preview?orderId={Demo.Order0184}");
        Assert.True(preview["canIssue"]!.GetValue<bool>());
        var expectedNumber = preview["nextNumber"]!.GetValue<string>();
        Assert.Matches(@"^F-\d{4}-\d{4}$", expectedNumber);

        // Two concurrent issue requests → exactly one final invoice.
        var issued = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            jelena.PostAsync("/api/invoices/final", new { orderId = Demo.Order0184 }, Guid.NewGuid().ToString())));
        Assert.Equal([200, 409], issued.Select(r => (int)r.StatusCode).OrderBy(c => c));
        var invoice = await ApiClient.JsonAsync(issued.Single(r => r.IsSuccessStatusCode), 200);
        Assert.Equal(expectedNumber, invoice["number"]!.GetValue<string>());
        Assert.Equal("1240.00", invoice["total"]!["amount"]!.GetValue<string>());
        Assert.Single(invoice["advancesApplied"]!.AsArray());
        Assert.Equal("620.00", invoice["amountDue"]!["amount"]!.GetValue<string>());
        var invoiceId = invoice["id"]!.GetValue<string>();
        // Plovdiv is abroad → international transport exemption with its legal-basis code.
        Assert.Equal("0.00", invoice["taxTotal"]!["amount"]!.GetValue<string>());
        Assert.Equal("rs_vat_act_art_24_1_7", invoice["taxBreakdown"]![0]!["legalBasisCode"]!.GetValue<string>());

        // InvoiceIssued → (outbox) → Documents renders the PDF in the company language; another language is rendered on request.
        await jelena.PollJsonAsync($"/api/documents?kind=invoicePdf", d => d.AsArray().Any(x => x!["invoiceId"]?.GetValue<string>() == invoiceId));
        foreach (var lang in new[] { "", "?language=en" })
        {
            var pdf = await jelena.Http.GetAsync($"/api/invoices/{invoiceId}/pdf{lang}");
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
            var bytes = await pdf.Content.ReadAsByteArrayAsync();
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        }

        // Carrier's invoice for T-0412 arrives with a different amount → reconciled with a reason; settlement updates.
        var linked = await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/settlements/{settlement["id"]}/incoming-invoice",
            new { invoiceNumber = "UF-77", amount = "750.00", currency = "EUR", reason = "putarina" }), 200);
        Assert.Equal("750.00", linked["costBasis"]!["amount"]!.GetValue<string>());
        Assert.Equal("150.00", linked["contribution"]!["amount"]!.GetValue<string>());
        Assert.False(linked["awaitingIncomingInvoice"]!.GetValue<bool>());

        await using (var conn = new NpgsqlConnection(factory.TenantConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"SELECT (SELECT count(*) FROM finance.order_finalizations WHERE order_id = '{Demo.Order0184}'), (SELECT count(*) FROM finance.advance_applications)", conn);
            await using var r = await cmd.ExecuteReaderAsync();
            await r.ReadAsync();
            Assert.Equal(1L, r.GetInt64(0));
            Assert.Equal(1L, r.GetInt64(1));
        }

        // Payments: 400 + 300 against an open 620 → the second can only take 220; the rest stays free credit.
        var p1 = await ApiClient.JsonAsync(await jelena.PostAsync("/api/payments", new { clientId = Demo.ClientAlfa, receivedOn = "2026-12-03", amount = new { amount = "400.00", currency = "EUR" } }), 200);
        await ApiClient.JsonAsync(await jelena.PostAsync($"/api/payments/{p1["id"]}/allocations", new { invoiceId, amount = "400.00" }), 200);
        var p2 = await ApiClient.JsonAsync(await jelena.PostAsync("/api/payments", new { clientId = Demo.ClientAlfa, receivedOn = "2026-12-10", amount = new { amount = "300.00", currency = "EUR" } }), 200);
        var over = await jelena.PostAsync($"/api/payments/{p2["id"]}/allocations", new { invoiceId, amount = "300.00" });
        var overProblem = await ApiClient.JsonAsync(over, 409);
        Assert.Equal("exceeds_open_amount", overProblem["code"]!.GetValue<string>());
        Assert.Equal("220.00", overProblem["params"]!["openAmount"]!.GetValue<string>());
        Assert.StartsWith("Only 220.00 EUR is open", overProblem["detail"]!.GetValue<string>());
        await ApiClient.JsonAsync(await jelena.PostAsync($"/api/payments/{p2["id"]}/allocations", new { invoiceId, amount = "220.00" }), 200);

        var naplata = await jelena.GetJsonAsync($"/api/invoices/{invoiceId}/payments");
        Assert.Equal("0.00", naplata["open"]!["amount"]!.GetValue<string>());
        Assert.Equal(["620.00", "220.00", "0.00"], naplata["rows"]!.AsArray().Select(r => r!["remaining"]!["amount"]!.GetValue<string>()));

        var flow = await ana.PollJsonAsync($"/api/reporting/orders/{Demo.Order0184}/flow", f => f["closed"]!.GetValue<bool>());
        Assert.All(new[] { "plan", "execution", "documents", "billing" }, s => Assert.Equal("done", flow[s]!["state"]!.GetValue<string>()));

        // History got the document and invoice events through the outbox/inbox.
        Assert.Equal("billing_paid", flow["billing"]!["message"]!["code"]!.GetValue<string>());
        Assert.Equal("order_closed", flow["summary"]!["code"]!.GetValue<string>());
        var historyHasInvoice = false;
        for (var i = 0; i < 40 && !historyHasInvoice; i++)
        {
            var history = await ana.GetJsonAsync($"/api/orders/{Demo.Order0184}/history");
            historyHasInvoice = history.AsArray().Any(h => h!["code"]!.GetValue<string>() == "invoice_issued"
                                                       && h["params"]!["invoice"]!.GetValue<string>() == expectedNumber);
            if (!historyHasInvoice) await Task.Delay(250);
        }
        Assert.True(historyHasInvoice);
    }

    [Fact]
    public async Task Concurrent_allocations_never_exceed_the_open_amount()
    {
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        var invoices = await jelena.GetJsonAsync("/api/invoices?overdue=true");
        var f98 = invoices.AsArray().Single(i => i!["number"]!.GetValue<string>() == "F-2026-0098")!;
        Assert.Equal("620.00", f98["open"]!["amount"]!.GetValue<string>());
        var invoiceId = f98["id"]!.GetValue<string>();

        var payments = new List<string>();
        for (var i = 0; i < 3; i++)
            payments.Add((await ApiClient.JsonAsync(await jelena.PostAsync("/api/payments",
                new { clientId = Demo.ClientAlfa, receivedOn = "2026-12-01", amount = new { amount = "620.00", currency = "EUR" } }), 200))["id"]!.GetValue<string>());

        var results = await Task.WhenAll(payments.Select(p => jelena.PostAsync($"/api/payments/{p}/allocations", new { invoiceId, amount = "620.00" })));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(2, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var after = await jelena.GetJsonAsync($"/api/invoices/{invoiceId}");
        Assert.Equal("0.00", after["open"]!["amount"]!.GetValue<string>());
    }

    [Fact]
    public async Task Quote_versions_accept_and_create_order()
    {
        var stefan = await factory.Client().LoginAsync(Demo.Stefan);
        var quote = await ApiClient.JsonAsync(await stefan.PostAsync("/api/quotes", new
        {
            clientId = Demo.ClientGama, currency = "EUR", validUntil = "2026-12-20", advancePercent = 30,
            lines = new[] { new { description = "Prevoz Pančevo → Niš", quantity = 6, unit = "pallet", amount = "400.00" } },
        }), 201);
        var id = quote["id"]!.GetValue<string>();
        await ApiClient.JsonAsync(await stefan.PostAsync($"/api/quotes/{id}/versions/1/send"), 200);
        var v2 = await ApiClient.JsonAsync(await stefan.PostAsync($"/api/quotes/{id}/versions"), 200);
        Assert.Equal(2, v2["versions"]!.AsArray().Count);
        var updated = await ApiClient.JsonAsync(await stefan.PutAsync($"/api/quotes/{id}/versions/2", new
        {
            currency = "EUR", validUntil = "2026-12-20", advancePercent = 30,
            lines = new[] { new { description = "Prevoz Pančevo → Niš", quantity = 6, unit = "pallet", amount = "380.00" } },
        }), 200);
        Assert.Equal("380.00", updated["versions"]![1]!["total"]!["amount"]!.GetValue<string>());
        var accepted = await ApiClient.JsonAsync(await stefan.PostAsync($"/api/quotes/{id}/versions/2/accept"), 200);
        Assert.Equal("rejected", accepted["versions"]![0]!["status"]!.GetValue<string>());
        Assert.True(accepted["versions"]![1]!["locked"]!.GetValue<bool>());
        var locked = await stefan.PutAsync($"/api/quotes/{id}/versions/2", new { currency = "EUR", lines = Array.Empty<object>() });
        Assert.Equal(409, (int)locked.StatusCode);

        var order = await ApiClient.JsonAsync(await stefan.PostAsync($"/api/quotes/{id}/versions/2/create-order", null, Guid.NewGuid().ToString()), 200);
        Assert.StartsWith("N-2026-", order["orderNumber"]!.GetValue<string>());
        // The quote shows its order everywhere right away (getQuote and listQuotes), and API responses are not cacheable.
        Assert.Equal(order["orderNumber"]!.GetValue<string>(), (await stefan.GetJsonAsync($"/api/quotes/{id}"))["orderNumber"]!.GetValue<string>());
        var listRes = await stefan.Http.GetAsync("/api/quotes");
        Assert.Equal("no-store", listRes.Headers.CacheControl!.ToString());
        var list = JsonNode.Parse(await listRes.Content.ReadAsStringAsync())!;
        Assert.Equal(order["orderNumber"]!.GetValue<string>(), list.AsArray().Single(q => q!["id"]!.GetValue<string>() == id)!["orderNumber"]!.GetValue<string>());
        var detail = await stefan.GetJsonAsync($"/api/orders/{order["orderId"]}");
        Assert.Equal("draft", detail["status"]!.GetValue<string>());
        Assert.True(detail["salesLines"]![0]!["lockedFromQuote"]!.GetValue<bool>());
        Assert.Equal(409, (int)(await stefan.PostAsync($"/api/quotes/{id}/versions/2/create-order", null, Guid.NewGuid().ToString())).StatusCode);
    }
}
