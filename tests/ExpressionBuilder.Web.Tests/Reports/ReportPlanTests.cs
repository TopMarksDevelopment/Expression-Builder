namespace ExpressionBuilder.Web.Tests.Reports;

using System.Linq.Expressions;
using ExpressionBuilder.Web.Tests.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using TopMarksDevelopment.ExpressionBuilder.Web;
using static ExpressionBuilder.Web.Tests.Reports.ReportSetup;
using static ExpressionBuilder.Web.Tests.TestData;

/// <summary>
/// Running a plan without naming its class: several roots in one process, each through its own closed generic code,
/// against SQLite and against the same rows in memory (the oracle), with the root's scope always applied first.
/// </summary>
[Collection("Operation catalog")]
public class ReportPlanTests(Shop shop) : IClassFixture<Shop>
{
    readonly IServiceProvider _database = ReportSetup.Services(
        new DatabaseData(shop.Context)
    );
    readonly IServiceProvider _memory = ReportSetup.Services(
        new MemoryData(shop)
    );

    static readonly string[] Everyone = [Sales, Finance, HR, Warehouse];

    /// <summary>The ids a report finds in the database and in memory.</summary>
    (List<int> Database, List<int> Memory) Run(
        string json,
        params string[] roles
    )
    {
        List<int> Ids(IServiceProvider services)
        {
            var context = services.As(roles);
            var rows = context.Plan(json).Source();

            return rows switch
            {
                IQueryable<Account> accounts =>
                [
                    .. accounts.Select(a => a.Id).Order(),
                ],
                IQueryable<Order> orders =>
                [
                    .. orders.Select(o => o.Id).Order(),
                ],
                IQueryable<Employer> employers =>
                [
                    .. employers.Select(e => e.Id).Order(),
                ],
                _ => throw new InvalidOperationException(rows.ElementType.Name),
            };
        }

        return (Ids(_database), Ids(_memory));
    }

    [Fact(
        DisplayName = "Two roots in one process: each plan is a query of its own root's class"
    )]
    public void EachPlanHasItsRootType()
    {
        var context = _database.As(Everyone);
        var accounts = context
            .Plan(Report("accounts", Cond("Name", "Equal", ["x"])))
            .Source();
        var orders = context
            .Plan(Report("orders", Cond("Reference", "Equal", ["x"])))
            .Source();

        Assert.Equal(typeof(Account), accounts.ElementType);
        Assert.Equal(typeof(Order), orders.ElementType);
        Assert.IsAssignableFrom<IQueryable<Account>>(accounts);
        Assert.IsAssignableFrom<IQueryable<Order>>(orders);

        // The filter's lambda is over the root's class
        Assert.Equal(
            typeof(Account),
            LastWhere(accounts.Expression).Parameters[0].Type
        );
        Assert.Equal(
            typeof(Order),
            LastWhere(orders.Expression).Parameters[0].Type
        );
    }

    static LambdaExpression LastWhere(Expression expression) =>
        (LambdaExpression)
            (
                (UnaryExpression)((MethodCallExpression)expression).Arguments[1]
            ).Operand;

    public static TheoryData<string, int[]> Reports() =>
        new()
        {
            // Accounts are scoped to the active ones: 1 and 3
            { Report("accounts"), [1, 3] },
            { Report("accounts", Cond("Age", "GreaterThan", ["38"])), [1] },
            {
                Report(
                    "accounts",
                    Cond("Tier", "Equal", ["Basic"]),
                    Cond("Balance", "LessThan", ["0"])
                ),
                [3]
            },
            {
                Report(
                    "accounts",
                    Cond("Tier", "Equal", ["Gold"], connector: "Or"),
                    Cond("Balance", "LessThan", ["0"])
                ),
                [1, 3]
            },
            {
                Report(
                    "accounts",
                    Group(
                        [Cond("Total", "GreaterThan", ["100"])],
                        collection: "Orders"
                    )
                ),
                [1]
            },
            {
                Report(
                    "accounts",
                    Cond("Employer.Name", "StartsWith", ["Bab"])
                ),
                [3]
            },
            // Orders are not scoped: every order, whoever placed it. EF numbers them G-1, A-1, A-2
            { Report("orders"), [1, 2, 3] },
            {
                Report("orders", Cond("Total", "GreaterThanOrEqual", ["250"])),
                [1, 2]
            },
            {
                Report(
                    "orders",
                    Group(
                        [Cond("Quantity", "GreaterThanOrEqual", ["5"])],
                        collection: "Lines"
                    )
                ),
                [1, 2]
            },
            {
                Report("orders", Cond("Reference", "StartsWith", ["A"])),
                [2, 3]
            },
            { Report("employers", Cond("Name", "Contains", ["Park"])), [1] },
        };

    [Theory(
        DisplayName = "A report finds in the database what it finds in memory, and what it should"
    )]
    [MemberData(nameof(Reports))]
    public void MatchesLinqOverTheSameData(string json, int[] expected)
    {
        var (database, memory) = Run(json, Everyone);

        Assert.Equal(memory, database);
        Assert.Equal(expected, database);
    }

    /// <summary>True for every account, active or not, and an attempt to bring in the inactive ones.</summary>
    static readonly string TrueForEveryRow = Report(
        "accounts",
        Cond("Active", "Equal", ["false"], connector: "Or"),
        Cond("Active", "Equal", ["true"], connector: "Or"),
        Cond("Id", "GreaterThan", ["-1"])
    );

    [Fact(
        DisplayName = "A filter true for every row finds only the root's scope, in memory and in the database"
    )]
    public void ScopeCannotBeWidened()
    {
        // Checked: the filter alone finds all four accounts
        Assert.Equal(
            4,
            shop.Accounts.AsQueryable()
                .Where(
                    new FilterBuilderModel
                    {
                        Json = Doc(
                            Cond("Active", "Equal", ["false"], connector: "Or"),
                            Cond("Active", "Equal", ["true"], connector: "Or"),
                            Cond("Id", "GreaterThan", ["-1"])
                        ),
                    }
                        .Build<Account>()
                        .Filter!
                )
                .Count()
        );

        var (database, memory) = Run(TrueForEveryRow);

        Assert.Equal<int>([1, 3], database);
        Assert.Equal<int>([1, 3], memory);
    }

    [Fact(DisplayName = "A count of the rows is scoped too")]
    public void CountIsScoped()
    {
        foreach (var services in new[] { _database, _memory })
        {
            var context = services.As();
            var rows = context.Plan(TrueForEveryRow).Source();

            Assert.Equal(2, Queryable.Count((IQueryable<Account>)rows));
        }
    }

    [Fact(
        DisplayName = "The scope's Where comes first and the user's filter is a Where of its own"
    )]
    public void FilterIsItsOwnWhere()
    {
        var context = _database.As();
        var sql = context.Plan(TrueForEveryRow).Source().ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        // The scope AND (a OR b OR c): the scope is never inside the user's Or
        Assert.Matches(@"WHERE ""a"".""Active"" AND \(", where);
    }

    [Fact(
        DisplayName = "A filter's values are parameters, not written into the SQL"
    )]
    public void ValuesAreParameters()
    {
        var context = _database.As();
        var sql = context
            .Plan(Report("accounts", Cond("Name", "Equal", ["Alan Turing"])))
            .Source()
            .ToQueryString();
        var query = sql[sql.IndexOf("SELECT", StringComparison.Ordinal)..];

        Assert.DoesNotContain("Alan Turing", query);
        Assert.Matches(@"""a"".""Name"" = @", query);
    }

    [Fact(DisplayName = "Different values share one query in EF's cache")]
    public void DifferentValuesShareACacheEntry()
    {
        var cache = (MemoryCache)shop.Context.GetService<IMemoryCache>();
        var context = _database.As();

        List<int> Find(string name) =>
            [
                .. (
                    (IQueryable<Account>)
                        context
                            .Plan(
                                Report(
                                    "accounts",
                                    Cond("Name", "Equal", [name])
                                )
                            )
                            .Source()
                ).Select(a => a.Id),
            ];

        Find("first");

        var before = cache.Count;

        foreach (var name in new[] { "second", "third", "Alan Turing" })
            Find(name);

        Assert.Equal(before, cache.Count);
        Assert.Equal([1], Find("Alan Turing"));
    }

    [Fact(
        DisplayName = "The rows can be read without naming the class, as the guide does"
    )]
    public async Task ReadAsObjects()
    {
        var context = _database.As();
        var rows = await context
            .Plan(Report("accounts", Cond("Age", "GreaterThan", ["38"])))
            .Source()
            .Cast<object>()
            .Take(50)
            .ToListAsync();

        Assert.Equal(1, Assert.IsType<Account>(Assert.Single(rows)).Id);
    }

    [Fact(
        DisplayName = "A plan runs only with the context it was built for: the one whose user it was checked for"
    )]
    public void PlanKeepsItsContext()
    {
        var given = new List<ReportContext>();
        var services = ReportSetup.Services(new MemoryData(shop), r =>
            r.AddRoot<Account>("accounts", "Accounts")
                .Source(ctx =>
                {
                    given.Add(ctx);
                    return shop.Accounts.AsQueryable();
                })
                .UniqueKey(a => a.Id)
        );
        var finance = services.As(Finance);
        var plan = finance.Plan(
            Report("accounts", Cond("Name", "Equal", ["x"]))
        );

        // Another user's context exists, but there is no way to hand it to the plan
        _ = services.As();
        plan.Source();
        plan.Source();

        Assert.Equal([finance, finance], given);
        Assert.DoesNotContain(typeof(ReportPlan).GetMethods(), m =>
            m.GetParameters().Any(p => p.ParameterType == typeof(ReportContext))
        );
    }

    [Fact(
        DisplayName = "A source that gives no query says which root and what to do"
    )]
    public void SourceGaveNull()
    {
        var services = ReportSetup.Services(new MemoryData(shop), r =>
            r.AddRoot<Account>("broken", "Broken")
                .Source(_ => null!)
                .UniqueKey(a => a.Id)
        );
        var context = services.As();
        var plan = context.Plan(Report("broken"));

        var error = Assert.Throws<InvalidOperationException>(() =>
            plan.Source()
        );

        Assert.Contains("\"broken\"", error.Message);
    }
}
