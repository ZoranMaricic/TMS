using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using SeedDemo = Tms.Shared.Infrastructure.Seed.Demo;

namespace Tms.IntegrationTests;

/// <summary>Partner network, code lists, banks, payroll, foreign VAT refund and excise refund.</summary>
[Collection(TmsCollection.Name)]
public class NetworkTests(TmsFactory factory)
{
    private static string? S(JsonNode? n) => n?.GetValue<string>();
    private static JsonNode Find(JsonNode list, string key, string value) => list.AsArray().Single(x => S(x![key]) == value)!;

    private static MultipartFormDataContent Csv(string text, string fileName, params (string Name, string Value)[] fields)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        file.Headers.ContentType = new MediaTypeHeaderValue(fileName.EndsWith(".xml") ? "application/xml" : "text/csv");
        form.Add(file, "file", fileName);
        foreach (var (n, v) in fields) form.Add(new StringContent(v), n);
        return form;
    }

    [Fact]
    public async Task Partners_have_90_day_stats_and_the_approval_flow_guards_trip_assignment()
    {
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        var list = await ana.GetJsonAsync("/api/partners");
        var petrovic = Find(list, "name", "Petrović Trans d.o.o.");
        Assert.Equal("approved", S(petrovic["status"]));
        Assert.Equal(29, petrovic["trips90"]!.GetValue<int>());
        Assert.Equal(97m, petrovic["documentsPercent"]!.GetValue<decimal>());
        Assert.InRange(petrovic["onTimePercent"]!.GetValue<decimal>(), 95m, 97m);
        Assert.Equal("HU", S(petrovic["mainLane"]!["toCountry"]));
        Assert.Equal(14, petrovic["mainLane"]!["trips"]!.GetValue<int>());
        Assert.Equal("980.00", S(petrovic["mainLane"]!["priceMin"]!["amount"]));
        Assert.Equal("1120.00", S(petrovic["mainLane"]!["priceMax"]!["amount"]));
        Assert.Equal(3, petrovic["lanes"]!.AsArray().Count);
        Assert.True(Find(list, "name", "Dunav Cargo d.o.o.")["cmrPolicy"]!["expiringSoon"]!.GetValue<bool>());

        var kpis = await ana.GetJsonAsync("/api/partners/kpis");
        Assert.True(kpis["approved"]!.GetValue<int>() >= 7);
        Assert.True(kpis["pendingCheck"]!.GetValue<int>() >= 2);
        Assert.True(kpis["blocked"]!.GetValue<int>() >= 1);

        var detail = await ana.GetJsonAsync($"/api/partners/{SeedDemo.CarrierPetrovic}");
        Assert.Contains(detail["documents"]!.AsArray(), d => S(d!["typeCode"]) == "D10" && S(d["status"]) == "valid");
        Assert.True(detail["lastTrips"]!.AsArray().Count > 0);

        // Not approved → cannot be offered a trip nor assigned to one.
        var trip = await ApiClient.JsonAsync(await ana.PostAsync("/api/trips", new { planDate = DateOnly.FromDateTime(DateTime.Today.AddDays(5)), carrierType = "own" }), 201);
        var tripId = S(trip["id"])!;
        var offerToSava = await ana.PostAsync($"/api/partners/{SeedDemo.CarrierSava}/offers", new { tripId, price = new { amount = "850.00", currency = "EUR" } });
        Assert.Equal("carrier_not_approved", S((await ApiClient.JsonAsync(offerToSava, 422))["code"]));
        var assign = await ana.SendAsync(HttpMethod.Put, $"/api/trips/{tripId}", new { carrierType = "subcontracted", subcontractorId = SeedDemo.CarrierSava, version = trip["version"]!.GetValue<uint>() });
        Assert.Equal("carrier_not_approved", S((await ApiClient.JsonAsync(assign, 422))["code"]));

        // Blocked with an expired CMR policy → approval refused.
        var drina = await ana.PostAsync($"/api/partners/{SeedDemo.CarrierDrina}/approve");
        Assert.Equal("cmr_policy_invalid", S((await ApiClient.JsonAsync(drina, 422))["code"]));

        // Sava has a valid policy → approve, then offer and accept: the trip becomes subcontracted to Sava.
        var sava = await ApiClient.JsonAsync(await ana.PostAsync($"/api/partners/{SeedDemo.CarrierSava}/approve"), 200);
        Assert.Equal("approved", S(sava["partner"]!["status"]));
        var offer = await ApiClient.JsonAsync(await ana.PostAsync($"/api/partners/{SeedDemo.CarrierSava}/offers",
            new { tripId, price = new { amount = "850.00", currency = "EUR" }, note = "Hitno" }), 200);
        Assert.Equal("offered", S(offer["status"]));
        var duplicate = await ana.PostAsync($"/api/partners/{SeedDemo.CarrierSava}/offers", new { tripId, price = new { amount = "860.00", currency = "EUR" } });
        Assert.Equal("offer_exists", S((await ApiClient.JsonAsync(duplicate, 409))["code"]));
        var accepted = await ApiClient.JsonAsync(await ana.PostAsync($"/api/partners/{SeedDemo.CarrierSava}/offers/{offer["id"]}/accept"), 200);
        Assert.Equal("accepted", S(accepted["status"]));
        var after = await ana.GetJsonAsync($"/api/trips/{tripId}");
        Assert.Equal("subcontracted", S(after["carrierType"]));
        Assert.Equal(SeedDemo.CarrierSava.ToString(), S(after["subcontractorId"]));

        // Invite → pending with an open document request, fulfilled when the documents arrive.
        var invited = await ApiClient.JsonAsync(await ana.PostAsync("/api/partners/invite",
            new { name = "Morava Trans d.o.o.", country = "RS", city = "Kraljevo", contactName = "Ivan Ilić", email = "ivan@morava.example" }), 201);
        var pid = S(invited["partner"]!["id"]);
        Assert.Equal("pendingCheck", S(invited["partner"]!["status"]));
        Assert.Equal("open", S(invited["documentRequests"]![0]!["status"]));
        foreach (var t in new[] { "D10", "D11", "D12" })
            await ApiClient.JsonAsync(await ana.PostAsync($"/api/partners/{pid}/documents", new { typeCode = t, validUntil = DateOnly.FromDateTime(DateTime.Today.AddYears(1)) }), 200);
        var morava = await ana.GetJsonAsync($"/api/partners/{pid}");
        Assert.Equal("fulfilled", S(morava["documentRequests"]![0]!["status"]));
        var badType = await ana.PostAsync($"/api/partners/{pid}/documents", new { typeCode = "ZZ9" });
        Assert.Equal("code_not_found", S((await ApiClient.JsonAsync(badType, 422))["code"]));

        // Sales cannot manage partners.
        var stefan = await factory.Client().LoginAsync(Demo.Stefan);
        Assert.Equal(HttpStatusCode.Forbidden, (await stefan.PostAsync($"/api/partners/{pid}/approve")).StatusCode);
    }

    [Fact]
    public async Task Seeded_open_subcontracted_trip_can_be_offered_and_declined()
    {
        var ana = await factory.Client().LoginAsync(Demo.Ana);
        var trip = await ana.GetJsonAsync($"/api/trips/{SeedDemo.Trip0416}");
        Assert.Equal("T-0416", S(trip["number"]));
        Assert.Equal("subcontracted", S(trip["carrierType"]));
        Assert.Null(trip["subcontractorId"]);

        var offer = await ApiClient.JsonAsync(await ana.PostAsync($"/api/partners/{SeedDemo.CarrierAdria}/offers",
            new { tripId = SeedDemo.Trip0416, price = new { amount = "900.00", currency = "EUR" } }), 200);
        Assert.Equal("T-0416", S(offer["tripNumber"]));
        var declined = await ApiClient.JsonAsync(await ana.PostAsync($"/api/partners/{SeedDemo.CarrierAdria}/offers/{offer["id"]}/decline", new { reason = "No free truck" }), 200);
        Assert.Equal("declined", S(declined["status"]));
        Assert.Null((await ana.GetJsonAsync($"/api/trips/{SeedDemo.Trip0416}"))["subcontractorId"]);
    }

    [Fact]
    public async Task Code_lists_are_admin_edited_and_inactive_codes_are_no_longer_offered()
    {
        var milan = await factory.Client().LoginAsync(Demo.Milan);
        var lists = await milan.GetJsonAsync("/api/code-lists");
        Assert.Equal(10, lists.AsArray().Count);
        Assert.Equal("ledgerAccount", S(Find(lists, "code", "costTypes")["extraLabelCode"]));
        var costTypes = await milan.GetJsonAsync("/api/code-lists/costTypes/items");
        Assert.Equal("5130", S(Find(costTypes, "code", "T01")["extra"]));

        var created = await ApiClient.JsonAsync(await milan.PostAsync("/api/code-lists/costTypes/items", new { code = "T99", name = "Test trošak", extra = "5999" }), 201);
        Assert.Equal("code_exists", S((await ApiClient.JsonAsync(await milan.PostAsync("/api/code-lists/costTypes/items", new { code = "T99", name = "x" }), 409))["code"]));

        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        Assert.Equal(HttpStatusCode.Forbidden, (await jelena.PostAsync("/api/code-lists/costTypes/items", new { code = "T98", name = "x" })).StatusCode);

        object Cost(string code) => new { orderId = Demo.Order0191, description = "Putarina", basis = "estimate", amount = new { amount = "15.00", currency = "EUR" }, costTypeCode = code };
        await ApiClient.JsonAsync(await jelena.PostAsync("/api/finance/costs", Cost("T99")), 200);
        var used = await milan.GetJsonAsync("/api/code-lists/costTypes/items");
        Assert.Equal(1, Find(used, "code", "T99")["usageCount"]!.GetValue<int>());

        await ApiClient.JsonAsync(await milan.PutAsync($"/api/code-lists/costTypes/items/{created["id"]}",
            new { name = "Test trošak", extra = "5999", active = false, version = Find(used, "code", "T99")["version"]!.GetValue<uint>() }), 200);
        Assert.DoesNotContain((await milan.GetJsonAsync("/api/code-lists/costTypes/items?activeOnly=true")).AsArray(), i => S(i!["code"]) == "T99");
        Assert.Equal("code_inactive", S((await ApiClient.JsonAsync(await jelena.PostAsync("/api/finance/costs", Cost("T99")), 422))["code"]));
        Assert.Equal("code_not_found", S((await ApiClient.JsonAsync(await jelena.PostAsync("/api/finance/costs", Cost("NOPE")), 422))["code"]));
        // The old cost keeps its (now inactive) code.
        var costs = await jelena.GetJsonAsync($"/api/finance/costs?orderId={Demo.Order0191}");
        Assert.Contains(costs.AsArray(), c => S(c!["costTypeCode"]) == "T99");
    }

    [Fact]
    public async Task Bank_statements_import_once_suggest_matches_and_book_payments_and_costs()
    {
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        var accounts = await jelena.GetJsonAsync("/api/finance/bank-accounts");
        Assert.Equal(2, accounts.AsArray().Count);
        var eur = Find(accounts, "currency", "EUR");

        var txs = await jelena.GetJsonAsync("/api/finance/bank-transactions?status=open");
        var beta = Find(txs, "counterpartyName", "Beta Trade d.o.o.");
        Assert.Equal("F-2026-0101", S(beta["suggestion"]!["targetNumber"]));
        Assert.Equal("high", S(beta["suggestion"]!["confidence"]));
        Assert.Null(Find(txs, "counterpartyName", "Šumadija Pak d.o.o.")["suggestion"]);
        Assert.Contains((await jelena.GetJsonAsync("/api/finance/bank-transactions?unmatched=true")).AsArray(), t => S(t!["counterpartyName"]) == "NIS a.d. · kartica");

        // Partial payment from Gama → payment + allocation on F-2026-0102 (stays partly open).
        var gama = Find(txs, "counterpartyName", "Gama Logistik d.o.o.");
        var invoices = await jelena.GetJsonAsync("/api/invoices");
        var f102 = Find(invoices, "number", "F-2026-0102");
        var matched = await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/bank-transactions/{gama["id"]}/match", new { invoiceId = f102["id"] }), 200);
        Assert.Equal("matched", S(matched["status"]));
        Assert.Equal("F-2026-0102", S(matched["matched"]!["targetNumber"]));
        var again = await jelena.PostAsync($"/api/finance/bank-transactions/{gama["id"]}/match", new { invoiceId = f102["id"] });
        Assert.Equal("bank_transaction_closed", S((await ApiClient.JsonAsync(again, 409))["code"]));
        var pays = await jelena.GetJsonAsync($"/api/invoices/{f102["id"]}/payments");
        Assert.Contains(pays["rows"]!.AsArray(), r => S(r!["applied"]!["amount"]) == "400.00");

        // Fuel card bill → overhead cost with a cost type.
        var nis = Find(txs, "counterpartyName", "NIS a.d. · kartica");
        var booked = await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/bank-transactions/{nis["id"]}/record-cost", new { costTypeCode = "T01" }), 200);
        Assert.Equal("recordedAsCost", S(booked["status"]));
        Assert.Equal("T01", S(booked["matched"]!["costTypeCode"]));

        // CSV import: two lines, the second import skips both.
        var csv = "date;counterparty;counterpartyAccount;reference;description;amount;currency\n" +
                  $"{DateTime.Today:yyyy-MM-dd};Klijent Alfa d.o.o.;RS35 1;97 F-2026-0098;;100,00;EUR\n" +
                  $"{DateTime.Today:yyyy-MM-dd};Banka;;;provizija;-3,50;EUR\n";
        var first = await ApiClient.JsonAsync(await jelena.PostAsync("/api/finance/bank-statements", Csv(csv, "izvod.csv", ("accountId", S(eur["id"])!))), 200);
        Assert.Equal(2, first["lines"]!.GetValue<int>());
        Assert.True(first["matchedSuggestions"]!.GetValue<int>() >= 1);
        var second = await ApiClient.JsonAsync(await jelena.PostAsync("/api/finance/bank-statements", Csv(csv, "izvod.csv", ("accountId", S(eur["id"])!))), 200);
        Assert.Equal(0, second["lines"]!.GetValue<int>());
        Assert.Equal(2, second["skippedDuplicates"]!.GetValue<int>());

        // A RSD statement on the EUR account is refused.
        var wrong = await jelena.PostAsync("/api/finance/bank-statements",
            Csv("date,counterparty,amount,currency\n2026-11-01,X,1,RSD\n", "x.csv", ("accountId", S(eur["id"])!)));
        Assert.Equal("currency_mismatch", S((await ApiClient.JsonAsync(wrong, 422))["code"]));

        var kpis = await jelena.GetJsonAsync("/api/finance/bank-transactions/kpis");
        Assert.True(kpis["matchedThisMonth"]!.GetValue<int>() >= 2);

        var ana = await factory.Client().LoginAsync(Demo.Ana);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.Http.GetAsync("/api/finance/bank-accounts")).StatusCode);
    }

    [Fact]
    public async Task Payroll_computes_days_abroad_from_trips_and_blocks_approval_until_resolved()
    {
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        var runs = await jelena.GetJsonAsync("/api/finance/payroll/runs");
        Assert.Equal(2, runs.AsArray().Count);
        Assert.Equal("paid", S(runs[1]!["status"]));
        var draft = await jelena.GetJsonAsync($"/api/finance/payroll/runs/{runs[0]!["id"]}");
        Assert.Equal("draft", S(draft["status"]));
        var sasa = Find(draft["lines"]!, "driverName", "Saša Nikolić");
        Assert.Equal(14, sasa["daysAbroadComputed"]!.GetValue<int>());
        Assert.Equal("630.00", S(sasa["perDiemEur"]!["amount"]));
        Assert.Equal(15, Find(draft["lines"]!, "driverName", "Dragan Popović")["daysAbroadComputed"]!.GetValue<int>());
        Assert.Equal(0, Find(draft["lines"]!, "driverName", "Milan Petrović")["daysAbroadComputed"]!.GetValue<int>());
        var codes = draft["warnings"]!.AsArray().Select(w => S(w!["code"])).ToList();
        Assert.Contains("payroll_rates_unconfirmed", codes);
        Assert.Contains("payroll_deduction_unconfirmed", codes);
        Assert.False(draft["canApprove"]!.GetValue<bool>());

        var url = $"/api/finance/payroll/runs/{draft["id"]}";
        Assert.Equal("payroll_has_blocking_warnings", S((await ApiClient.JsonAsync(await jelena.PostAsync($"{url}/approve"), 422))["code"]));
        Assert.Equal("payroll_not_approved", S((await ApiClient.JsonAsync(await jelena.Http.GetAsync($"{url}/payment-order"), 409))["code"]));

        var settings = await jelena.GetJsonAsync("/api/finance/payroll/settings");
        Assert.False(settings["confirmedByAccountant"]!.GetValue<bool>());
        await ApiClient.JsonAsync(await jelena.PutAsync("/api/finance/payroll/settings",
            new { perDiemAbroadEur = "45.00", eurRsdRate = "117.1520", confirmedByAccountant = true }), 200);
        var dragan = Find(draft["lines"]!, "driverName", "Dragan Popović");
        var updated = await ApiClient.JsonAsync(await jelena.PutAsync($"{url}/lines/{dragan["id"]}",
            new { daysAbroad = 15, overtime = "0", deductions = "12000", deductionNote = "Kazna za parkiranje", deductionConfirmed = true }), 200);
        Assert.True(updated["canApprove"]!.GetValue<bool>(), updated["warnings"]!.ToJsonString());

        var approved = await ApiClient.JsonAsync(await jelena.PostAsync($"{url}/approve"), 200);
        Assert.Equal("approved", S(approved["status"]));
        var order = await jelena.Http.GetAsync($"{url}/payment-order");
        Assert.Equal(HttpStatusCode.OK, order.StatusCode);
        var text = await order.Content.ReadAsStringAsync();
        Assert.Contains(";240;", text);
        Assert.Contains("Saša Nikolić", text);
        var export = await jelena.Http.GetAsync($"{url}/export");
        Assert.Contains("daysAbroad", await export.Content.ReadAsStringAsync());
        Assert.Equal("payroll_not_draft", S((await ApiClient.JsonAsync(await jelena.PostAsync($"{url}/recalculate"), 409))["code"]));
    }

    [Fact]
    public async Task Vat_refund_lifecycle_with_card_receipts_and_appeal()
    {
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        var list = await jelena.GetJsonAsync("/api/finance/vat-refunds");
        Assert.Equal(5, list.AsArray().Count);
        var hu2 = list.AsArray().Single(r => S(r!["country"]) == "HU" && S(r["status"]) == "draft")!;
        Assert.Equal(6, hu2["receipts"]!.GetValue<int>());
        var detail = await jelena.GetJsonAsync($"/api/finance/vat-refunds/{hu2["id"]}");
        Assert.NotNull(detail["missingNote"]);
        Assert.Equal($"{DateOnly.Parse(S(hu2["periodTo"])!).Year + 1}-06-30", S(hu2["deadline"]));
        Assert.Equal("rejected", S(list.AsArray().Single(r => S(r!["country"]) == "HU" && S(r["status"]) != "draft")!["status"]));

        // New HR request for the previous quarter picks up the two unassigned card receipts.
        var pqFrom = DateOnly.Parse(S(hu2["periodFrom"])!);
        var pqTo = DateOnly.Parse(S(hu2["periodTo"])!);
        var hr = await ApiClient.JsonAsync(await jelena.PostAsync("/api/finance/vat-refunds", new { country = "HR", periodFrom = pqFrom, periodTo = pqTo }), 200);
        Assert.Equal(2, hr["availableReceipts"]!.GetValue<int>());
        var id = S(hr["request"]!["id"]);
        var filled = await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/vat-refunds/{id}/add-card-receipts", new { }), 200);
        Assert.Equal(2, filled["lines"]!.AsArray().Count);
        Assert.Equal("vat_refund_overlaps", S((await ApiClient.JsonAsync(await jelena.PostAsync("/api/finance/vat-refunds",
            new { country = "HR", periodFrom = pqFrom, periodTo = pqTo }), 409))["code"]));
        await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/vat-refunds/{id}/submit"), 200);
        var rejected = await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/vat-refunds/{id}/decision", new { approved = false, reason = "Nedostaje original" }), 200);
        Assert.Equal("rejected", S(rejected["request"]!["status"]));
        Assert.NotNull(rejected["appealDeadline"]);
        await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/vat-refunds/{id}/appeal", new { note = "Dostavljen original" }), 200);
        var approved = await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/vat-refunds/{id}/decision", new { approved = true }), 200);
        Assert.Equal(S(approved["request"]!["vat"]!["amount"]), S(approved["approvedVat"]!["amount"]));
        var paid = await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/vat-refunds/{id}/mark-paid"), 200);
        Assert.Equal("paid", S(paid["request"]!["status"]));

        // Card CSV import is idempotent.
        var csv = "date,provider,country,description,category,vehicle,liters,gross,vat,vatRate,currency,plateOnReceipt\n" +
                  $"{pqFrom.AddDays(3):yyyy-MM-dd},DKV,AT,Gorivo · Graz,fuel,NS-042-AT,300,480.00,,20,EUR,true\n" +
                  $"{pqFrom.AddDays(4):yyyy-MM-dd},GO-Box,AT,Putarina,toll,NS-042-AT,,120.00,20.00,20,EUR,true\n";
        var imported = await ApiClient.JsonAsync(await jelena.PostAsync("/api/finance/card-transactions/import", Csv(csv, "kartice.csv")), 200);
        Assert.Equal(2, imported["imported"]!.GetValue<int>());
        var twice = await ApiClient.JsonAsync(await jelena.PostAsync("/api/finance/card-transactions/import", Csv(csv, "kartice.csv")), 200);
        Assert.Equal(2, twice["skippedDuplicates"]!.GetValue<int>());
        var at = await jelena.GetJsonAsync($"/api/finance/card-transactions?country=AT&unassigned=true");
        Assert.Contains(at.AsArray(), t => S(t!["vat"]!["amount"]) == "80.00");
        Assert.True((await jelena.GetJsonAsync("/api/finance/vat-refunds/kpis"))["availableReceipts"]!.GetValue<int>() >= 2);
    }

    [Fact]
    public async Task Excise_refund_per_vehicle_with_conditions_and_quarter_flow()
    {
        var jelena = await factory.Client().LoginAsync(Demo.Jelena);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var q = (today.Month - 1) / 3 + 1;
        var current = await jelena.GetJsonAsync($"/api/finance/excise-refunds/{today.Year}/{q}");
        Assert.Equal("open", S(current["status"]));
        Assert.Equal(6, current["vehicles"]!.AsArray().Count);
        var scania = Find(current["vehicles"]!, "label", "ČA-214-TR");
        Assert.Equal(28, scania["receipts"]!.GetValue<int>());
        Assert.Equal("excise_receipts_without_plate", S(scania["warnings"]![0]!["code"]));
        Assert.Equal("N3", S(scania["category"]));
        Assert.Equal(34385m, current["totalLiters"]!.GetValue<decimal>());
        Assert.False(current["conditions"]!.AsArray().Single(c => S(c!["code"]) == "receiptsWithPlate")!["ok"]!.GetValue<bool>());
        Assert.False(current["rateConfirmed"]!.GetValue<bool>());
        Assert.Equal("excise_quarter_not_ended", S((await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/excise-refunds/{today.Year}/{q}/submit"), 409))["code"]));

        var spec = await jelena.Http.GetAsync($"/api/finance/excise-refunds/{today.Year}/{q}/specification");
        Assert.Equal(149, (await spec.Content.ReadAsStringAsync()).Trim().Split('\n').Length);

        // Previous quarter: submitted → approved → paid.
        var prevFrom = new DateOnly(today.Year, (q - 1) * 3 + 1, 1).AddMonths(-3);
        var pq = (prevFrom.Month - 1) / 3 + 1;
        var prev = await jelena.GetJsonAsync($"/api/finance/excise-refunds/{prevFrom.Year}/{pq}");
        Assert.Equal("submitted", S(prev["status"]));
        await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/excise-refunds/{prevFrom.Year}/{pq}/decision", new { approved = true }), 200);
        var paid = await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/excise-refunds/{prevFrom.Year}/{pq}/mark-paid"), 200);
        Assert.Equal("paid", S(paid["status"]));
        Assert.Equal(S(paid["totalAmount"]!["amount"]), S(paid["approvedAmount"]!["amount"]));

        await ApiClient.JsonAsync(await jelena.PutAsync("/api/finance/excise-settings", new { ratePerLiter = new { amount = "11.25", currency = "RSD" }, confirmedByAccountant = true }), 200);
        var confirmed = await ApiClient.JsonAsync(await jelena.PostAsync($"/api/finance/excise-refunds/{today.Year}/{q}/confirm",
            new { mileageRecords = true, specificationSigned = true }), 200);
        Assert.True(confirmed["rateConfirmed"]!.GetValue<bool>());
        Assert.True(confirmed["conditions"]!.AsArray().Single(c => S(c!["code"]) == "mileageRecords")!["ok"]!.GetValue<bool>());

        var years = await jelena.GetJsonAsync($"/api/finance/excise-refunds?year={today.Year}");
        Assert.Contains(years.AsArray(), y => y!["quarter"]!.GetValue<int>() == q);
    }
}
