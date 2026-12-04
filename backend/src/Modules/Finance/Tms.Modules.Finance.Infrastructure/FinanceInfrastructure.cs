using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tms.Modules.Finance.Application;
using Tms.Modules.Finance.Core;
using Tms.Shared.Abstractions.Data;
using Tms.Shared.Abstractions.Modules;
using Tms.Shared.Infrastructure.Data;
using Tms.Shared.Infrastructure.Messaging;
using Tms.Shared.Infrastructure.Tenancy;
using static Tms.Shared.Infrastructure.Seed.Demo;

namespace Tms.Modules.Finance.Infrastructure;

public sealed class FinanceDbContext(DbContextOptions<FinanceDbContext> options, TenantDbSession? session = null)
    : ModuleDbContext(options, session), IFinanceDb
{
    public const string SchemaName = "finance";
    public override string Schema => SchemaName;

    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<OrderFinalization> Finalizations => Set<OrderFinalization>();
    public DbSet<AdvanceApplication> AdvanceApplications => Set<AdvanceApplication>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> Allocations => Set<PaymentAllocation>();
    public DbSet<Cost> Costs => Set<Cost>();
    public DbSet<RevenueAllocation> RevenueAllocations => Set<RevenueAllocation>();
    public DbSet<TripSettlement> Settlements => Set<TripSettlement>();
    public DbSet<IssuerProfile> Issuer => Set<IssuerProfile>();
    public DbSet<TaxRate> TaxRates => Set<TaxRate>();
    public DbSet<FinanceSettings> Settings => Set<FinanceSettings>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<BankStatement> BankStatements => Set<BankStatement>();
    public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();
    public DbSet<PayrollEmployee> PayrollEmployees => Set<PayrollEmployee>();
    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();
    public DbSet<PayrollLine> PayrollLines => Set<PayrollLine>();
    public DbSet<CardTransaction> CardTransactions => Set<CardTransaction>();
    public DbSet<VatRefundRequest> VatRefunds => Set<VatRefundRequest>();
    public DbSet<ExciseClaim> ExciseClaims => Set<ExciseClaim>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        base.ConfigureConventions(b);
        b.Properties<InvoiceKind>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<InvoiceStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<CostBasis>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<SettlementStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<TaxKind>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void ConfigureModel(ModelBuilder b)
    {
        NumberSeriesRow.Configure(b);
        TreasuryModel.Configure(b);
        b.Entity<Invoice>(e =>
        {
            e.ToTable("invoices", t => t.HasCheckConstraint("ck_invoices_total", "total >= 0"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.ClientId);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.AdvanceApplications).WithOne().HasForeignKey(x => x.FinalInvoiceId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Version).IsRowVersion();
            e.Ignore(x => x.AppliedAdvances);
            e.Ignore(x => x.AmountDue);
        });
        b.Entity<InvoiceLine>(e =>
        {
            e.ToTable("invoice_lines");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.OrderId);
            e.Property(x => x.Params).HasColumnType("jsonb");
            e.Property(x => x.TaxPercent).HasPrecision(5, 2);
            e.Property(x => x.TaxRateCode).HasMaxLength(60);
        });
        b.Entity<AdvanceApplication>(e =>
        {
            e.ToTable("advance_applications", t => t.HasCheckConstraint("ck_advance_applications_amount", "amount > 0"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AdvanceInvoiceId).IsUnique(); // applied once
            e.HasOne<Invoice>().WithMany().HasForeignKey(x => x.AdvanceInvoiceId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<OrderFinalization>(e =>
        {
            e.ToTable("order_finalizations");
            e.HasKey(x => x.OrderId); // T19: one final invoice per order
            e.HasOne<Invoice>().WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Payment>(e =>
        {
            e.ToTable("payments", t => t.HasCheckConstraint("ck_payments_amount", "amount > 0"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.ClientId);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.HasMany(x => x.Allocations).WithOne().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Version).IsRowVersion();
            e.Ignore(x => x.Allocated);
            e.Ignore(x => x.Unallocated);
        });
        b.Entity<PaymentAllocation>(e =>
        {
            e.ToTable("payment_allocations", t => t.HasCheckConstraint("ck_payment_allocations_amount", "amount > 0"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.InvoiceId);
            e.HasOne<Invoice>().WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Cost>(e =>
        {
            e.ToTable("costs");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => x.TripId);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<RevenueAllocation>(e =>
        {
            e.ToTable("revenue_allocations");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.OrderId, x.TripId }).IsUnique().AreNullsDistinct(false);
        });
        b.Entity<TripSettlement>(e =>
        {
            e.ToTable("trip_settlements");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TripId, x.VersionNo }).IsUnique();
            e.Property(x => x.OrderIds).HasColumnType("uuid[]");
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<TaxRate>(e =>
        {
            e.ToTable("tax_rates");
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(60);
            e.Property(x => x.Percent).HasPrecision(5, 2);
            e.Property(x => x.Version).IsRowVersion();
        });
        b.Entity<IssuerProfile>(e => { e.ToTable("issuer_profile"); e.HasKey(x => x.Id); e.Property(x => x.Id).ValueGeneratedNever(); e.Property(x => x.DocumentLanguage).HasMaxLength(5); });
    }

    public Task<long> NextNumberAsync(string series, int year, CancellationToken ct) => NumberSeries.NextAsync(this, series, year, ct);

    public async Task<long> PeekNumberAsync(string series, int year, CancellationToken ct) =>
        await Database.SqlQueryRaw<long>("SELECT next_value AS \"Value\" FROM finance.number_series WHERE series = {0} AND year = {1}", series, year)
            .FirstOrDefaultAsync(ct) is var v && v > 0 ? v : 1;

    public async Task LockAsync(string table, Guid id, CancellationToken ct)
    {
        if (table is not ("payments" or "invoices")) throw new ArgumentOutOfRangeException(nameof(table));
        EnlistInSharedTransaction();
        await Database.ExecuteSqlRawAsync($"SELECT 1 FROM finance.{table} WHERE id = {{0}} FOR UPDATE", [id], ct);
    }

    public async Task LockOrderAsync(Guid orderId, CancellationToken ct)
    {
        EnlistInSharedTransaction();
        await Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended({0}::text, 19))", [orderId], ct);
    }

    public void SetOriginalVersion<T>(T entity, uint version) where T : class => Entry(entity).Property("Version").OriginalValue = version;
}

public sealed class FinanceDesignTimeFactory() : ModuleDesignTimeFactory<FinanceDbContext>(FinanceDbContext.SchemaName, o => new FinanceDbContext(o));

/// <summary>Every company: default tax rules (to be confirmed by the accountant) and the issuer profile from the company name.</summary>
public sealed class FinanceInitializer : ITenantInitializer
{
    public int Order => 10;

    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<FinanceDbContext>();
        if (!await db.TaxRates.AnyAsync(ct)) db.TaxRates.AddRange(TaxCalculator.Defaults());
        if (!await db.Issuer.AnyAsync(ct))
            db.Issuer.Add(new IssuerProfile { Id = 1, Name = services.GetRequiredService<Tms.Shared.Abstractions.Tenancy.ITenantContext>().TenantName });
        // Payroll and excise rates start as defaults that the accountant must confirm.
        if (!await db.Settings.AnyAsync(ct)) db.Settings.Add(new FinanceSettings());
        await db.SaveChangesAsync(ct);
    }
}

public sealed class FinanceSeeder : ITenantSeeder
{
    public int Order => 50;

    public async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<FinanceDbContext>();
        if (await db.Invoices.AnyAsync(ct)) return;
        await services.GetRequiredService<IUnitOfWork>().ExecuteAsync(async () =>
        {
            var exempt = TaxCalculator.Defaults().Single(r => r.Kind == TaxKind.Exempt);
            var standard = TaxCalculator.Defaults().Single(r => r.IsDomesticDefault);
            var issuer = await db.Issuer.SingleAsync(ct);
            issuer.Name = "Primer firma d.o.o."; issuer.Address = "Kneza Miloša 10, 11000 Beograd"; issuer.TaxId = "100000001";
            issuer.RegistrationNumber = "21000001"; issuer.BankAccount = "160-0000000000001-23";

            Invoice Inv(string number, InvoiceKind kind, Guid client, string clientName, string address, string pib, Guid order, string orderNo,
                string line, decimal gross, DateOnly issue, DateOnly due, string? code = null, int? percent = null)
            {
                var i = new Invoice
                {
                    Id = Guid.CreateVersion7(), Number = number, Kind = kind, Status = InvoiceStatus.Issued, ClientId = client, ClientName = clientName,
                    ClientAddress = address, ClientTaxId = pib, IssuerName = "Primer firma d.o.o.", IssuerAddress = "Kneza Miloša 10, 11000 Beograd",
                    IssuerTaxId = "100000001", Currency = Currency, IssueDate = issue, SupplyDate = issue, DueDate = due,
                    IssuedAt = new DateTimeOffset(issue.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero), IssuedBy = "Jelena Ilić",
                };
                i.Lines.Add(new InvoiceLine
                {
                    Id = Guid.CreateVersion7(), InvoiceId = i.Id, OrderId = order, OrderNumber = orderNo, Sort = 1, Description = code is null ? line : "",
                    Code = code,
                    Params = code is null ? "{}" : System.Text.Json.JsonSerializer.Serialize(Tms.Shared.Abstractions.Kernel.MessageDto.P(
                        ("order", orderNo), ("route", "Beograd → Niš → Plovdiv"), ("percent", percent))),
                });
                // N-2026-0184 goes to Plovdiv (exempt); the older orders are domestic (gross includes 20 % VAT).
                var rate = order == Order0184 ? exempt : standard;
                var lineEntity = i.Lines[0];
                lineEntity.Amount = decimal.Round(gross * 100m / (100m + rate.Percent), 2);
                lineEntity.ApplyTax(rate);
                lineEntity.TaxAmount = gross - lineEntity.Amount;
                i.RecalculateTotals();
                db.Invoices.Add(i);
                return i;
            }
            Payment Pay(string number, Guid client, string clientName, DateOnly on, decimal amount, string reference)
            {
                var p = Payment.Create(Guid.CreateVersion7(), number, client, clientName, on, amount, Currency, reference, new DateTimeOffset(on.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));
                db.Payments.Add(p);
                return p;
            }
            void Alloc(Payment p, Invoice i, decimal amount) =>
                db.Allocations.Add(new PaymentAllocation { Id = Guid.CreateVersion7(), PaymentId = p.Id, InvoiceId = i.Id, Amount = amount, AllocatedAt = p.CreatedAt, AllocatedBy = "Jelena Ilić" });

            const string alfa = "Klijent Alfa d.o.o.", alfaAddr = "Bulevar oslobođenja 12, Beograd";
            // N-2026-0184: proforma, advance invoice paid on 27 Nov.
            Inv("PF-0044", InvoiceKind.Proforma, ClientAlfa, alfa, alfaAddr, "101234567", Order0184, "N-2026-0184",
                "", 620m, D(2026, 11, 25), D(2026, 11, 28), "proforma_for_order", 50);
            var af31 = Inv("AF-0031", InvoiceKind.Advance, ClientAlfa, alfa, alfaAddr, "101234567", Order0184, "N-2026-0184",
                "", 620m, D(2026, 11, 26), D(2026, 11, 29), "advance_for_order", 50);
            Alloc(Pay("U-0440", ClientAlfa, alfa, D(2026, 11, 27), 620m, "Avans N-2026-0184"), af31, 620m);

            // Older final invoices, overdue and partly open (3 overdue · 2,140 EUR).
            var f98 = Inv("F-2026-0098", InvoiceKind.Final, ClientAlfa, alfa, alfaAddr, "101234567", Order0160, "N-2026-0160",
                "Prevoz Beograd → Niš", 1240m, D(2026, 10, 29), D(2026, 11, 28));
            db.Finalizations.Add(new OrderFinalization { OrderId = Order0160, InvoiceId = f98.Id, CreatedAt = f98.IssuedAt });
            Alloc(Pay("U-0431", ClientAlfa, alfa, D(2026, 11, 10), 620m, "F-2026-0098 delimično"), f98, 620m);
            var f101 = Inv("F-2026-0101", InvoiceKind.Final, ClientBeta, "Beta Trade d.o.o.", "Futoška 5, Novi Sad", "102345678", Order0165, "N-2026-0165",
                "Prevoz Beograd → Niš", 900m, D(2026, 10, 30), D(2026, 11, 29));
            db.Finalizations.Add(new OrderFinalization { OrderId = Order0165, InvoiceId = f101.Id, CreatedAt = f101.IssuedAt });
            var f102 = Inv("F-2026-0102", InvoiceKind.Final, ClientGama, "Gama Logistik d.o.o.", "Industrijska zona bb, Pančevo", "104567890", Order0170, "N-2026-0170",
                "Prevoz Beograd → Niš", 620m, D(2026, 10, 31), D(2026, 11, 30));
            db.Finalizations.Add(new OrderFinalization { OrderId = Order0170, InvoiceId = f102.Id, CreatedAt = f102.IssuedAt });

            // Costs and revenue split of N-2026-0184 (sales 1,240 = 300 + 900 + 40; costs 200 actual · 720 contracted · 20 estimate).
            db.Costs.AddRange(
                new Cost { Id = Guid.CreateVersion7(), OrderId = Order0184, OrderNumber = "N-2026-0184", TripId = Trip0410, TripNumber = "T-0410",
                    Description = "Gorivo i putarina · etapa 1 (sopstveno vozilo)", Basis = CostBasis.Actual, Amount = 200m, Currency = Currency, CreatedAt = At(11, 30, 18) },
                new Cost { Id = Guid.CreateVersion7(), OrderId = Order0184, OrderNumber = "N-2026-0184", TripId = Trip0412, TripNumber = "T-0412",
                    Description = "Prevoznik Delta d.o.o. · etapa 2", SupplierId = CarrierDelta, SupplierName = "Prevoznik Delta d.o.o.",
                    Basis = CostBasis.Contracted, Amount = 720m, Currency = Currency, CreatedAt = At(11, 29, 16) },
                new Cost { Id = Guid.CreateVersion7(), OrderId = Order0184, OrderNumber = "N-2026-0184", Description = "Pretovar Niš (direktno na nalog)",
                    Basis = CostBasis.Estimate, Amount = 20m, Currency = Currency, CreatedAt = At(11, 29, 16) });
            db.RevenueAllocations.AddRange(
                new RevenueAllocation { Id = Guid.CreateVersion7(), OrderId = Order0184, TripId = Trip0410, TripNumber = "T-0410", Amount = 300m, Currency = Currency },
                new RevenueAllocation { Id = Guid.CreateVersion7(), OrderId = Order0184, TripId = Trip0412, TripNumber = "T-0412", Amount = 900m, Currency = Currency },
                new RevenueAllocation { Id = Guid.CreateVersion7(), OrderId = Order0184, TripId = null, Amount = 40m, Currency = Currency });
            db.Settlements.Add(new TripSettlement
            {
                Id = Guid.CreateVersion7(), TripId = Trip0410, TripNumber = "T-0410", VersionNo = 1, Status = SettlementStatus.Open, Currency = Currency,
                Revenue = 300m, CostBasisTotal = 200m, Contribution = 100m, Route = "Beograd → Niš", CarrierType = "own", CarrierName = "BG-123-AA",
                OrderIds = [Order0184], OperationallyCompletedAt = At(11, 30, 15, 40), CreatedAt = At(11, 30, 15, 41),
            });
            await db.SaveChangesAsync(ct);
            db.EnlistInSharedTransaction();
            await db.Database.ExecuteSqlRawAsync($"""
                INSERT INTO finance.number_series (series, year, next_value) VALUES ('F', {Year}, 104), ('AF', 0, 32), ('PF', 0, 45), ('U', 0, 451)
                ON CONFLICT (series, year) DO UPDATE SET next_value = EXCLUDED.next_value
                """, ct);
        }, ct);
    }
}

public static class FinanceInfrastructure
{
    public static IServiceCollection AddFinanceInfrastructure(this IServiceCollection services)
    {
        const string schema = FinanceDbContext.SchemaName;
        services.AddModuleDbContext<FinanceDbContext>(schema);
        services.AddScoped<IFinanceDb>(sp => sp.GetRequiredService<FinanceDbContext>());
        services.AddScoped<InvoiceService>();
        services.AddScoped<PaymentService>();
        services.AddScoped<CostService>();
        services.AddScoped<SettlementService>();
        services.AddScoped<FinanceReporting>();
        services.AddScoped<TaxService>();
        services.AddScoped<FinanceCancellation>();
        services.AddScoped<FinanceResults>();
        services.AddScoped<BankService>();
        services.AddScoped<PayrollService>();
        services.AddScoped<CardTransactionService>();
        services.AddScoped<VatRefundService>();
        services.AddScoped<ExciseService>();
        services.AddScoped<ITenantSeeder, TreasurySeeder>();
        services.AddModuleRequest<TripAmountsRequest, IReadOnlyList<TripAmountItem>>("finance/reporting/trip-amounts",
            (sp, r, ct) => sp.GetRequiredService<FinanceResults>().TripAmountsAsync(r.TripIds, ct));
        services.AddModuleRequest<ReceivablesRequest, ReceivablesResponse>("finance/reporting/receivables",
            (sp, r, ct) => sp.GetRequiredService<FinanceResults>().ReceivablesAsync(r.Today, ct));
        services.AddModuleRequest<OrderCancelCheckRequest, OrderCancelCheckResponse>("finance/orders/cancel-check",
            (sp, r, ct) => sp.GetRequiredService<FinanceCancellation>().CheckAsync(r.OrderId, ct));
        services.AddModuleRequest<CancelOrderFinanceRequest, CancelOrderFinanceResponse>("finance/orders/cancel",
            (sp, r, ct) => sp.GetRequiredService<FinanceCancellation>().CancelAsync(r.OrderId, ct));
        services.AddScoped<ITenantSeeder, FinanceSeeder>();
        services.AddScoped<ITenantInitializer, FinanceInitializer>();
        services.AddEventHandler<TripCompleted, TripCompletedHandler>(schema);

        services.AddModuleRequest<InvoicePrintRequest, InvoicePrintData>("finance/invoices/print-data",
            (sp, r, ct) => sp.GetRequiredService<InvoiceService>().PrintDataAsync(r.InvoiceId, ct));
        services.AddModuleRequest<SearchRequest, SearchResponse>("finance/search", async (sp, r, ct) =>
            new SearchResponse((await sp.GetRequiredService<InvoiceService>().SearchAsync(r.Query, r.Limit, ct))
                .Select(i => new SearchHit("invoice", i.Id, i.Number, i.Client)).ToList()));
        services.AddModuleRequest<FinanceWorkItemsRequest, FinanceWorkItemsResponse>("finance/reporting/work-items",
            (sp, r, ct) => sp.GetRequiredService<FinanceReporting>().WorkItemsAsync(r.Today, ct));
        services.AddModuleRequest<OrderBillingStatesRequest, OrderBillingStatesResponse>("finance/reporting/order-billing",
            async (sp, r, ct) =>
            {
                var modules = sp.GetRequiredService<IModuleClient>();
                var sales = new Dictionary<Guid, (decimal, string)>();
                foreach (var id in r.OrderIds)
                {
                    var info = await modules.SendAsync<OrderBillingInfoResponse>("transport/orders/billing-info", new OrderBillingInfoRequest(id), ct);
                    sales[id] = (info.SalesLines.Sum(l => l.Amount), info.Currency);
                }
                return await sp.GetRequiredService<FinanceReporting>().OrderStatesAsync(r.OrderIds, r.Today, sales, ct);
            });
        services.AddModuleRequest<CodeUsageRequest, IReadOnlyList<CodeUsageItem>>("finance/catalog/usage", async (sp, r, ct) =>
        {
            if (r.List != "costTypes") return [];
            var db = sp.GetRequiredService<FinanceDbContext>();
            var codes = await db.Costs.Where(c => c.CostTypeCode != null).Select(c => c.CostTypeCode!).ToListAsync(ct);
            codes.AddRange(await db.BankTransactions.Where(t => t.CostTypeCode != null).Select(t => t.CostTypeCode!).ToListAsync(ct));
            return codes.GroupBy(c => c).Select(g => new CodeUsageItem(g.Key, g.Count())).ToList();
        });
        return services;
    }
}

public sealed record CodeUsageRequest(string List);
public sealed record CodeUsageItem(string Code, int Count);
