namespace ExpressionBuilder.Web.Tests.Reports;

using System.Globalization;
using ExpressionBuilder.Web.Tests.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using TopMarksDevelopment.ExpressionBuilder.Web;
using static ExpressionBuilder.Web.Tests.Reports.ReportSetup;
using static ExpressionBuilder.Web.Tests.TestData;

/// <summary>
/// Running a report (slice d): the page, the count and the rows of a download, composed by the library and run as
/// any query is, through SQLite and over the same objects in memory, against an answer worked out here.
/// </summary>
[Collection("Operation catalog")]
public class ReportRunTests(ReportRunShop shop) : IClassFixture<ReportRunShop>
{
    const int PageSize = 7;

    static readonly string[] Everyone = [Sales, Finance, HR, Warehouse];

    /// <summary>Every value of an account that can be a column.</summary>
    static readonly string[] Columns =
    [
        "Id",
        "Name",
        "Email",
        "Age",
        "Balance",
        "Score",
        "Born",
        "LastSeen",
        "Opens",
        "Active",
        "Verified",
        "Tier",
        "Reference",
        "Home.City",
        "Home.Postcode",
        "Employer.Id",
        "Employer.Name",
    ];

    /// <summary>
    /// What the oracle sorts by: every column but a decimal (SQLite can't order by one) and a Guid (SQLite orders the
    /// text, .NET the bytes; the guide says a report sorts as the database does).
    /// </summary>
    static readonly string[] Sortable =
    [
        .. Columns.Where(c => c is not ("Balance" or "Reference")),
    ];

    static readonly object[] Conditions =
    [
        Cond("Tier", "Equal", ["Gold"]),
        Cond("Age", "GreaterThan", ["21"]),
        Cond("Name", "StartsWith", ["B"]),
        Cond("Employer.Name", "Equal", ["EMPLOYER 3"]),
        Cond("Email", "IsNull"),
        Cond("Verified", "Equal", ["true"]),
        Cond("Score", "LessThanOrEqual", ["1"]),
    ];

    IServiceProvider Database(Action<ReportBuilderOptions>? also = null) =>
        Services(new DatabaseData(shop.Context), reports =>
        {
            Configure(reports);
            reports.PageSize = PageSize;
            also?.Invoke(reports);
        });

    IServiceProvider Memory(Action<ReportBuilderOptions>? also = null) =>
        Services(new MemoryData(shop.Shuffled), reports =>
        {
            Configure(reports);
            reports.PageSize = PageSize;
            also?.Invoke(reports);
        });

    /// <summary>A report on a root: its filter's items, its columns and its sort ("-" before a key for down).</summary>
    public static string Definition(
        string root,
        string[] columns,
        string[]? sort = null,
        params object[] items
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
                    items,
                },
                columns = columns.Select(c => new { field = c }),
                sort = (sort ?? []).Select(s => new
                {
                    field = s.TrimStart('-'),
                    direction = s.StartsWith('-') ? "Desc" : "Asc",
                }),
            }
        );

    static ReportQuery Compose(
        IServiceProvider services,
        string json,
        int page = 1,
        params string[] roles
    )
    {
        var result = new ReportBuilderModel { Json = json, Page = page }.Build(
            services.As(roles.Length == 0 ? Everyone : roles)
        );

        Assert.True(result.Succeeded, string.Join("; ", result.Errors));

        return result.Plan!.Compose();
    }

    /// <summary>Every page of a report, in order, until there are no more.</summary>
    static List<ReportPage> AllPages(IServiceProvider services, string json)
    {
        var pages = new List<ReportPage>();

        for (var number = 1; ; number++)
        {
            var query = Compose(services, json, number);
            var page = query.ToPage(query.Page.ToList());

            pages.Add(page);

            if (!page.HasMore)
                return pages;

            Assert.Equal(number + 1, page.Next);
        }
    }

    /// <summary>
    /// The answer, worked out here rather than by the library: the active accounts that match, ordered by each key
    /// (null first, as SQLite and LINQ both put it) and then by id, and the columns read from each.
    /// </summary>
    List<object?[]> Expected(string json, string[] columns, string[] sort)
    {
        // What matches is the filter's business (slice a has its own oracle); the order and the cells are this one's
        var matching = Memory()
            .As(Everyone)
            .Plan(json)
            .Source()
            .Cast<Account>()
            .ToList();

        IOrderedEnumerable<Account> ordered = matching.OrderBy(_ => 0);

        foreach (var key in sort)
        {
            var path = key.TrimStart('-');
            var comparer = Comparer<object?>.Create(CompareCells);

            ordered = key.StartsWith('-')
                ? ordered.ThenByDescending(a => Read(a, path), comparer)
                : ordered.ThenBy(a => Read(a, path), comparer);
        }

        return
        [
            .. ordered
                .ThenBy(a => a.Id)
                .Select(a => columns.Select(c => Read(a, c)).ToArray()),
        ];
    }

    static int CompareCells(object? a, object? b) =>
        (a, b) switch
        {
            (null, null) => 0,
            (null, _) => -1,
            (_, null) => 1,
            (string x, string y) => string.CompareOrdinal(x, y),
            _ => ((IComparable)a).CompareTo(b),
        };

    /// <summary>The value at a path, or null if a related object on the way is missing.</summary>
    static object? Read(object? item, string path)
    {
        foreach (var name in path.Split('.'))
            item = item?.GetType().GetProperty(name)!.GetValue(item);

        return item;
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(1, 40)];

    [Theory(
        DisplayName = "Oracle: a generated report gives, page by page, the same rows through SQLite and in memory as worked out by hand"
    )]
    [MemberData(nameof(Seeds))]
    public void Oracle(int seed)
    {
        var random = new Random(seed);
        var columns = Columns
            .OrderBy(_ => random.Next())
            .Take(random.Next(1, 6))
            .ToArray();
        var sort = Sortable
            .OrderBy(_ => random.Next())
            .Take(random.Next(0, 4))
            .Select(s => random.Next(2) == 0 ? s : "-" + s)
            .ToArray();
        var items = Conditions
            .OrderBy(_ => random.Next())
            .Take(random.Next(0, 3))
            .ToArray();
        var json = Definition("accounts", columns, sort, items);
        var expected = Expected(json, columns, sort);

        foreach (var services in new[] { Database(), Memory() })
        {
            var pages = AllPages(services, json);
            var rows = pages.SelectMany(p => p.Rows).ToList();

            Assert.Equal(expected.Count, rows.Count);

            for (var i = 0; i < rows.Count; i++)
                Assert.Equal(expected[i], rows[i]);

            // Every page but the last is full, and numbered on from the one before
            Assert.All(pages.SkipLast(1), p =>
                Assert.Equal(PageSize, p.Rows.Count)
            );
            Assert.Equal(
                Enumerable.Range(0, pages.Count).Select(i => i * PageSize + 1),
                pages.Select(p => p.FirstRow)
            );
        }
    }

    [Fact(
        DisplayName = "Paging: sorted by a value with many ties, the pages neither overlap nor leave a row out"
    )]
    public void NoOverlapOrGap()
    {
        // Three tiers, and a yes / no: almost every row ties with others
        var json = Definition("accounts", ["Id"], ["Tier", "-Active"]);

        foreach (var services in new[] { Database(), Memory() })
        {
            var ids = AllPages(services, json)
                .SelectMany(p => p.Rows)
                .Select(r => (int)r[0]!)
                .ToList();

            Assert.Equal(ids.Count, ids.Distinct().Count());
            Assert.Equal(
                shop.Accounts.Where(a => a.Active).Select(a => a.Id).Order(),
                ids.Order()
            );
        }
    }

    [Fact(
        DisplayName = "Paging: HasMore is true until the last page, which is found without a count"
    )]
    public void HasMore()
    {
        var active = shop.Accounts.Count(a => a.Active);
        var lastPage = (active + PageSize - 1) / PageSize;
        var json = Definition("accounts", ["Id"]);

        var pages = AllPages(Database(), json);

        Assert.Equal(lastPage, pages.Count);
        Assert.All(pages.SkipLast(1), p => Assert.True(p.HasMore));
        Assert.False(pages[^1].HasMore);
        Assert.Null(pages[^1].Next);
        Assert.Equal(active - (lastPage - 1) * PageSize, pages[^1].Rows.Count);
        Assert.All(pages, p => Assert.Null(p.Total));
    }

    [Fact(
        DisplayName = "Paging: a page further than MaxOffset is refused, and the page before it offers no next page"
    )]
    public void MaxOffset()
    {
        // Rows 1 to 14 can be skipped: pages 1, 2 and 3 can be shown, page 4 can't
        var services = Database(reports => reports.MaxOffset = 2 * PageSize);
        var json = Definition("accounts", ["Id"]);
        var context = services.As(Everyone);

        var third = Compose(services, json, 3);
        var page = third.ToPage(third.Page.ToList());

        Assert.True(page.HasMore);
        Assert.Null(page.Next);

        foreach (var refused in new[] { 4, 0, -1, int.MaxValue })
            Assert.Equal(
                new FilterBuildError(
                    "page",
                    "That page is too far into the report: narrow the filter, or download the report."
                ),
                Assert.Single(
                    new ReportBuilderModel { Json = json, Page = refused }
                        .Build(context)
                        .Errors
                )
            );
    }

    [Fact(
        DisplayName = "The total is scoped: a filter true for every row counts only the root's scope, for the page, the count and the download"
    )]
    public void TotalIsScoped()
    {
        // The scope is the active accounts; the user's Or can't reach it
        var json = Definition(
            "accounts",
            ["Id"],
            null,
            Cond("Active", "Equal", ["false"], connector: "Or"),
            Cond("Active", "Equal", ["true"])
        );
        var active = shop
            .Accounts.Where(a => a.Active)
            .Select(a => a.Id)
            .Order();

        foreach (var services in new[] { Database(), Memory() })
        {
            var query = Compose(services, json);

            Assert.Equal(active.Count(), query.Matching.Count());
            Assert.Equal(
                active,
                query.Export.Select(r => (int)r[0]!).ToList().Order()
            );
            Assert.All(query.Page.ToList(), r =>
                Assert.Contains((int)r[0]!, active)
            );
            Assert.Equal(
                active.Count(),
                query.ToPage(query.Page.ToList(), query.Matching.Count()).Total
            );
        }
    }

    [Fact(
        DisplayName = "The projection reads a related object that is missing, in memory, as null rather than throwing"
    )]
    public void MissingRelatedObjectInMemory()
    {
        var json = Definition(
            "accounts",
            ["Id", "Employer.Name", "Employer.Id"],
            ["Employer.Name", "-Employer.Id"]
        );
        var query = Compose(Memory(), json);

        var rows = query.Export.ToList();
        var without = rows.Where(r => r[1] == null).ToList();

        Assert.NotEmpty(without);
        Assert.All(without, r => Assert.Null(r[2]));

        // Null first, as a database puts it
        Assert.All(rows.Take(without.Count), r => Assert.Null(r[1]));
    }

    [Fact(
        DisplayName = "SQL: the SELECT list is exactly the chosen columns, and a hidden column is never read"
    )]
    public void SelectListIsTheColumns()
    {
        // A user who is not in Finance: Balance is hidden from them
        var query = Compose(
            Database(),
            Definition("accounts", ["Name", "Employer.Name", "Age"], ["-Age"]),
            1,
            HR
        );
        var sql = query.Page.ToQueryString();
        var select = OuterSelect(sql);

        Assert.Equal(3, select.Split(',').Length);
        Assert.Matches(
            @"^""\w+""\.""Name"", ""\w+""\.""Name"", ""\w+""\.""Age""$",
            select
        );
        Assert.DoesNotContain("Balance", sql);
        Assert.DoesNotContain("Email", sql);
    }

    /// <summary>The list of the outermost SELECT of a query: what each row is made of.</summary>
    static string OuterSelect(string sql)
    {
        var start = sql.IndexOf("SELECT ", StringComparison.Ordinal);
        var lines = sql[(start + 7)..].Split('\n');

        return lines[0].Trim();
    }

    [Fact(
        DisplayName = "SQL: the filter's values and the page are parameters, not written into the SQL"
    )]
    public void ValuesAndPagesAreParameters()
    {
        var sql = Compose(
            Database(),
            Definition(
                "accounts",
                ["Name"],
                ["Name"],
                Cond("Name", "Equal", ["ELM 2"])
            ),
            5
        )
            .Page.ToQueryString();
        var query = sql[sql.IndexOf("SELECT", StringComparison.Ordinal)..];

        Assert.DoesNotContain("ELM 2", query);
        Assert.Matches(@"LIMIT @\w+ OFFSET @\w+", query);
        Assert.DoesNotContain(" 28", query);
    }

    [Fact(
        DisplayName = "SQL: other values and pages share one entry in EF's query cache; a new set of columns adds two"
    )]
    public void QueryCache()
    {
        var cache = (MemoryCache)shop.Context.GetService<IMemoryCache>();
        var services = Database();

        void Run(string[] columns, string name, int page) =>
            Compose(
                services,
                Definition(
                    "accounts",
                    columns,
                    ["Name"],
                    Cond("Name", "StartsWith", [name])
                ),
                page
            )
                .Page.ToList();

        // Once, so what EF caches for any first query is already there
        Run(["Name", "Age"], "A", 1);

        var before = cache.Count;

        Run(["Name", "Age"], "B", 2);
        Run(["Name", "Age"], "C", 3);
        Run(["Name", "Age"], "ELM", 1);

        Assert.Equal(before, cache.Count);

        Run(["Age", "Name"], "A", 1);

        Assert.Equal(before + 2, cache.Count);
    }

    [Fact(
        DisplayName = "A root that requires a filter refuses a report with no conditions, and runs one with a condition"
    )]
    public void RequireFilter()
    {
        var services = Services(new DatabaseData(shop.Context), reports =>
            reports
                .AddRoot<Account>("accounts", "Accounts")
                .Source(ctx => new DatabaseData(shop.Context).Accounts)
                .UniqueKey(a => a.Id)
                .RequireFilter()
        );
        var context = services.As();

        Assert.Equal(
            new FilterBuildError(
                "filter",
                "Add at least one condition: Accounts can't be reported on whole."
            ),
            Assert.Single(context.Post(Definition("accounts", ["Id"])).Errors)
        );
        Assert.True(
            context
                .Post(
                    Definition(
                        "accounts",
                        ["Id"],
                        null,
                        Cond("Tier", "Equal", ["Gold"])
                    )
                )
                .Succeeded
        );

        // Without it, no condition is every row of the source
        Assert.True(
            Database().As().Post(Definition("accounts", ["Id"])).Succeeded
        );
    }

    [Fact(DisplayName = "The page size is 50 by default, and can be 1 to 200")]
    public void PageSizeLimits()
    {
        var options = Services(new MemoryData(shop.Accounts)).Options();

        Assert.Equal(50, options.PageSize);
        Assert.Equal(10_000, options.MaxOffset);
        Assert.Equal(TimeSpan.FromSeconds(30), options.PageTimeLimit);
        Assert.Equal(50_000, options.MaxExportRows);
        Assert.Equal(TimeSpan.FromSeconds(120), options.ExportTimeLimit);

        options.PageSize = 1;
        options.PageSize = 200;

        Assert.Throws<ArgumentOutOfRangeException>(() => options.PageSize = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            options.PageSize = 201
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            options.MaxOffset = -1
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            options.MaxExportRows = 0
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            options.PageTimeLimit = TimeSpan.Zero
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            options.ExportTimeLimit = TimeSpan.FromSeconds(-1)
        );

        options.PageTimeLimit = Timeout.InfiniteTimeSpan;
    }

    [Fact(
        DisplayName = "The time limit cancels a query that takes longer, through a provider that honours the token"
    )]
    public async Task TimeLimitCancels()
    {
        // Every account with every account with every account: millions of rows to read. (SQLite checks the token
        // between rows, so a query that is reading rows stops; one long step, such as a count, does not)
        var services = Services(new DatabaseData(shop.Context), reports =>
        {
            reports
                .AddRoot<Account>("slow", "Slow")
                .Source(ctx =>
                {
                    var accounts = new DatabaseData(shop.Context).Accounts;

                    return accounts
                        .SelectMany(_ => accounts, (a, _) => a)
                        .SelectMany(_ => accounts, (a, _) => a);
                })
                .UniqueKey(a => a.Id);
            reports.PageTimeLimit = TimeSpan.FromMilliseconds(100);
        });
        var query = Compose(services, Definition("slow", ["Id"]));
        using var limit = query.LinkToken(CancellationToken.None);
        var started = DateTime.UtcNow;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            query.Export.ToListAsync(limit.Token)
        );
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
    }

    [Fact(DisplayName = "The token is cancelled with the request's, too")]
    public void LinkedToTheRequest()
    {
        var query = Compose(Memory(), Definition("accounts", ["Id"]));
        using var request = new CancellationTokenSource();
        using var limit = query.LinkToken(request.Token);

        Assert.False(limit.IsCancellationRequested);

        request.Cancel();

        Assert.True(limit.IsCancellationRequested);
    }

    [Fact(
        DisplayName = "A page's text: as the culture writes numbers and dates, an enum's label, Yes and No, nothing for null, long text cut"
    )]
    public void PageText()
    {
        var previous = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            var json = Definition(
                "accounts",
                ["Score", "Born", "LastSeen", "Verified", "Tier", "Email"],
                null,
                Cond("Id", "Equal", ["1"])
            );
            var account = shop.Accounts.Single(a => a.Id == 1);
            var query = Compose(Memory(), json);
            var text = Assert.Single(query.ToPage(query.Page.ToList()).Text);

            Assert.Equal(
                account.Score.ToString(CultureInfo.CurrentCulture),
                text[0]
            );
            Assert.Equal(account.Born.ToString("d"), text[1]);
            Assert.Equal(account.LastSeen?.ToString("g") ?? "", text[2]);
            Assert.Equal(
                account.Verified switch
                {
                    true => "Yes",
                    false => "No",
                    null => "",
                },
                text[3]
            );
            Assert.Equal(account.Tier.ToString(), text[4]);
            Assert.Equal(account.Email ?? "", text[5]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact(
        DisplayName = "A page of enormous text shows it shortened, and the rows keep the whole value"
    )]
    public void LongTextIsShortened()
    {
        var text = new string('A', 5_000);
        var services = Services(new MemoryData(shop.Accounts), reports =>
            reports
                .AddRoot<Account>("long", "Long")
                .Source(_ =>
                    new[]
                    {
                        new Account { Id = 1, Name = text },
                    }.AsQueryable()
                )
                .UniqueKey(a => a.Id)
        );
        var query = Compose(services, Definition("long", ["Name"]));
        var page = query.ToPage(query.Page.ToList());

        Assert.Equal(new string('A', 200) + "…", page.Text[0][0]);
        Assert.Equal(text, page.Rows[0][0]);
    }
}
