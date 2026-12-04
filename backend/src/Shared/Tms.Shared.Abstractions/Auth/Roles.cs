namespace Tms.Shared.Abstractions.Auth;

public static class Roles
{
    public const string Dispatcher = "dispatcher";
    public const string Sales = "sales";
    public const string Accountant = "accountant";
    public const string Fleet = "fleet";
    public const string Manager = "manager";
    public const string Driver = "driver";

    public static readonly IReadOnlyList<string> All = [Dispatcher, Sales, Accountant, Fleet, Manager, Driver];
    public static readonly IReadOnlyList<string> Office = [Dispatcher, Sales, Accountant, Fleet, Manager];

    public static readonly IReadOnlyDictionary<string, string> DisplayNames = new Dictionary<string, string>
    {
        [Dispatcher] = "Dispatcher",
        [Sales] = "Sales",
        [Accountant] = "Accountant",
        [Fleet] = "Fleet",
        [Manager] = "Manager",
        [Driver] = "Driver",
    };
}

/// <summary>Authorization policies (also returned to the client as "permissions").</summary>
public static class Policies
{
    public const string Office = "office";
    public const string SalesWrite = "sales.write";
    public const string DispatchWrite = "dispatch.write";
    public const string OrdersWrite = "orders.write";
    public const string OrdersAssign = "orders.assign";
    public const string FleetWrite = "fleet.write";
    public const string FinanceRead = "finance.read";
    public const string FinanceWrite = "finance.write";
    public const string DocumentsUpload = "documents.upload";
    public const string DocumentsReview = "documents.review";
    public const string PartiesWrite = "parties.write";
    public const string PartnersManage = "partners.manage";
    public const string UsersManage = "users.manage";
    public const string Driver = "driver";

    public static readonly IReadOnlyDictionary<string, string[]> RolesByPolicy = new Dictionary<string, string[]>
    {
        [Office] = [.. Roles.Office],
        [SalesWrite] = [Roles.Sales],
        [DispatchWrite] = [Roles.Dispatcher],
        [OrdersWrite] = [Roles.Sales, Roles.Dispatcher],
        [OrdersAssign] = [Roles.Sales, Roles.Dispatcher, Roles.Manager],
        [FleetWrite] = [Roles.Fleet],
        [FinanceRead] = [Roles.Accountant, Roles.Manager],
        [FinanceWrite] = [Roles.Accountant],
        [DocumentsUpload] = [Roles.Dispatcher, Roles.Sales, Roles.Accountant],
        [DocumentsReview] = [Roles.Dispatcher, Roles.Accountant],
        [PartiesWrite] = [Roles.Sales, Roles.Accountant, Roles.Dispatcher],
        [PartnersManage] = [Roles.Dispatcher, Roles.Manager],
        [UsersManage] = [Roles.Manager],
        [Driver] = [Roles.Driver],
    };

    public static IReadOnlyList<string> ForRoles(IEnumerable<string> roles)
    {
        var set = roles.ToHashSet(StringComparer.Ordinal);
        return RolesByPolicy.Where(p => p.Value.Any(set.Contains)).Select(p => p.Key).ToList();
    }
}

public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid Id { get; }
    string Name { get; }
    IReadOnlyList<string> Roles { get; }
    bool IsInRole(string role);
}
