namespace ExpressionBuilder.Web.Tests.Reports;

using System.Security.Claims;
using System.Text.Json;
using ExpressionBuilder.Web.Tests.Models;
using Microsoft.Extensions.DependencyInjection;
using TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>The data a root's source reads: the database, or the same rows in memory (the oracle).</summary>
public interface IShopData
{
    IQueryable<Account> Accounts { get; }

    IQueryable<Order> Orders { get; }

    IQueryable<Employer> Employers { get; }
}

sealed class DatabaseData(ShopContext db) : IShopData
{
    public IQueryable<Account> Accounts => db.Accounts;

    public IQueryable<Order> Orders => db.Set<Order>();

    public IQueryable<Employer> Employers => db.Set<Employer>();
}

sealed class MemoryData(IReadOnlyList<Account> accounts) : IShopData
{
    public MemoryData(Shop shop)
        : this(shop.Accounts) { }

    public IQueryable<Account> Accounts => accounts.AsQueryable();

    public IQueryable<Order> Orders =>
        accounts.SelectMany(a => a.Orders).AsQueryable();

    public IQueryable<Employer> Employers =>
        accounts
            .Where(a => a.Employer != null)
            .Select(a => a.Employer!)
            .AsQueryable();
}

/// <summary>
/// The report builder the tests use: three roots over the shop, and rules on a property of two classes and on two
/// whole classes, each needing a role.
/// </summary>
static class ReportSetup
{
    public const string Sales = "Sales";
    public const string Finance = "Finance";
    public const string HR = "HR";
    public const string Warehouse = "Warehouse";

    public static readonly string[][] Users =
    [
        [],
        [Sales],
        [Finance],
        [HR],
        [Warehouse],
        [Sales, Finance, HR, Warehouse],
    ];

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System
            .Text
            .Json
            .Serialization
            .JsonIgnoreCondition
            .WhenWritingNull,
    };

    public static void Configure(ReportBuilderOptions reports)
    {
        // The scope of accounts: only the active ones, whatever the user's filter says
        reports
            .AddRoot<Account>("accounts", "Accounts")
            .Source(ctx => Data(ctx).Accounts.Where(a => a.Active))
            .UniqueKey(a => a.Id);

        reports
            .AddRoot<Order>("orders", "Orders")
            .Source(ctx => Data(ctx).Orders)
            .UniqueKey(o => o.Id)
            .Authorize(ctx => ctx.User.IsInRole(Sales));

        reports
            .AddRoot<Employer>("employers", "Employers")
            .Source(ctx => Data(ctx).Employers)
            .UniqueKey(e => e.Id);

        reports.Restrict<Account>(
            a => a.Balance,
            ctx => ctx.User.IsInRole(Finance)
        );
        reports.Restrict<Order>(
            o => o.Total,
            ctx => ctx.User.IsInRole(Finance)
        );
        reports.Restrict<Employer>(ctx => ctx.User.IsInRole(HR));
        reports.Restrict<OrderLine>(ctx => ctx.User.IsInRole(Warehouse));
    }

    /// <summary>What the rules above say, worked out separately, for the matrix to compare with.</summary>
    public static bool Sees(Type type, string property, string[] roles) =>
        property switch
        {
            "Balance" when typeof(Account).IsAssignableFrom(type) =>
                roles.Contains(Finance),
            "Total" when typeof(Order).IsAssignableFrom(type) => roles.Contains(
                Finance
            ),
            _ => true,
        };

    public static bool SeesType(Type type, string[] roles) =>
        type == typeof(Employer) ? roles.Contains(HR)
        : type == typeof(OrderLine) ? roles.Contains(Warehouse)
        : true;

    static IShopData Data(ReportContext context) =>
        context.Services.GetRequiredService<IShopData>();

    public static IServiceProvider Services(
        IShopData data,
        Action<ReportBuilderOptions>? configure = null
    ) =>
        new ServiceCollection()
            .AddSingleton(data)
            .AddReportBuilder(configure ?? Configure)
            .BuildServiceProvider();

    public static ClaimsPrincipal User(params string[] roles) =>
        new(
            new ClaimsIdentity(
                roles.Select(r => new Claim(ClaimTypes.Role, r)),
                "Test"
            )
        );

    public static ReportContext As(
        this IServiceProvider services,
        params string[] roles
    ) => new(User(roles), services);

    public static ReportBuildResult Post(
        this ReportContext context,
        string? json
    ) => new ReportBuilderModel { Json = json }.Build(context);

    public static ReportPlan Plan(this ReportContext context, string json)
    {
        var result = context.Post(json);

        Assert.True(result.Succeeded, string.Join("; ", result.Errors));

        return result.Plan!;
    }

    public static ReportBuilderOptions Options(
        this IServiceProvider services
    ) => services.GetRequiredService<ReportBuilderOptions>();

    /// <summary>A report on a root, with the given items in its filter, that shows its <c>Id</c>.</summary>
    public static string Report(string root, params object[] items) =>
        Serialize(
            new
            {
                version = 2,
                root,
                filter = new
                {
                    type = "group",
                    connector = "And",
                    items,
                },
                columns = new[] { new { field = "Id" } },
            }
        );

    /// <summary>A report on a root with an empty filter, and the given columns and keys to sort by.</summary>
    public static string Shown(
        string root,
        string[] columns,
        params (string Field, string Direction)[] sort
    ) =>
        Serialize(
            new
            {
                version = 2,
                root,
                filter = new
                {
                    type = "group",
                    connector = "And",
                    items = Array.Empty<object>(),
                },
                columns = columns.Select(c => new { field = c }),
                sort = sort.Select(s => new
                {
                    field = s.Field,
                    direction = s.Direction,
                }),
            }
        );

    public static string Serialize(object value) =>
        JsonSerializer.Serialize(value, Json);
}
