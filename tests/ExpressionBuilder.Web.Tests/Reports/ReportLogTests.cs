namespace ExpressionBuilder.Web.Tests.Reports;

using System.Collections.Concurrent;
using System.Security.Claims;
using ExpressionBuilder.Web.Tests.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TopMarksDevelopment.ExpressionBuilder.Web;
using static ExpressionBuilder.Web.Tests.Reports.ReportSetup;
using static ExpressionBuilder.Web.Tests.TestData;

/// <summary>
/// What the report builder logs (#84): why a report was refused, which the user is not told, and an entry for every
/// page and download; never a value of the filter.
/// </summary>
[Collection("Operation catalog")]
public class ReportLogTests(Shop shop) : IClassFixture<Shop>
{
    const string Secret = "SECRET-VALUE-42";

    readonly Recorder _log = new();

    IServiceProvider Services(Action<ReportBuilderOptions>? also = null) =>
        new ServiceCollection()
            .AddSingleton<IShopData>(new MemoryData(shop))
            .AddLogging(logging =>
                logging.AddProvider(_log).SetMinimumLevel(LogLevel.Trace)
            )
            .AddReportBuilder(reports =>
            {
                Configure(reports);
                also?.Invoke(reports);
            })
            .BuildServiceProvider();

    static ReportContext As(
        IServiceProvider services,
        string id,
        params string[] roles
    ) =>
        new(
            new ClaimsPrincipal(
                new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, id),
                        .. roles.Select(r => new Claim(ClaimTypes.Role, r)),
                    ],
                    "Test"
                )
            ),
            services
        );

    List<Recorder.Entry> Refusals =>
        [.. _log.Entries.Where(e => e.Id.Name == "ReportRefused")];

    [Fact(
        DisplayName = "A refused root is logged with why: no such key, Authorise said no, or its class is restricted; the user gets one message"
    )]
    public void RefusedRoot()
    {
        var services = Services();
        var messages = new List<string>();

        foreach (var root in new[] { "nope", "orders", "employers" })
            messages.Add(
                Assert
                    .Single(As(services, "u1").Post(Report(root)).Errors)
                    .Message
            );

        Assert.Single(messages.Distinct());
        Assert.Equal(
            [
                ("nope", "there is no root with this key"),
                ("orders", "Authorise refused this user"),
                ("employers", "its class is hidden from this user (Restrict)"),
            ],
            Refusals.Select(e => ((string)e["Root"]!, (string)e["Reason"]!))
        );
        Assert.All(Refusals, e =>
        {
            Assert.Equal(
                "TopMarksDevelopment.ExpressionBuilder.Web.Reports",
                e.Category
            );
            Assert.Equal(LogLevel.Warning, e.Level);
            Assert.Equal("u1", e["UserId"]);
            Assert.Equal("root", e["Part"]);
            Assert.Matches("^[0-9a-f]{16}$", (string)e["ReportId"]!);
        });
    }

    [Fact(
        DisplayName = "A refused property is logged with where it is and why (hidden, missing, or not a value), and never with the filter's values"
    )]
    public void RefusedProperties()
    {
        var json = Serialize(
            new
            {
                version = 2,
                root = "accounts",
                filter = Group([
                    Cond("Balance", "Equal", [Secret]),
                    Cond("Balanze", "Equal", [Secret]),
                    Cond("Age", "Equal", [Secret]),
                    Group(
                        [Cond("Total", "GreaterThan", [Secret])],
                        collection: "Orders"
                    ),
                ]),
                columns = new[]
                {
                    new { field = "Name" },
                    new { field = "Balance" },
                    new { field = "Home" },
                },
                sort = new[] { new { field = "Balance", direction = "Asc" } },
            }
        );

        var result = As(Services(), "u2").Post(json);

        Assert.False(result.Succeeded);
        Assert.Equal(
            [
                (
                    "columns[1]",
                    "Balance",
                    "it is hidden from this user (Restrict)"
                ),
                (
                    "columns[2]",
                    "Home",
                    "it is a relationship or a collection, which can't be used there"
                ),
                (
                    "sort[0]",
                    "Balance",
                    "it is hidden from this user (Restrict)"
                ),
                (
                    "filter.items[0]",
                    "Balance",
                    "it is hidden from this user (Restrict)"
                ),
                (
                    "filter.items[1]",
                    "Balanze",
                    "there is no such property, it is excluded for everyone, or the path is too long"
                ),
                (
                    "filter.items[3].items[0]",
                    "Total",
                    "it is hidden from this user (Restrict)"
                ),
                (
                    "filter.items[2].values[0]",
                    null,
                    "the filter's check refused it (the user's message says why)"
                ),
            ],
            Refusals.Select(e =>
                ((string)e["Part"]!, (string?)e["Name"], (string)e["Reason"]!)
            )
        );

        // The value is in a message to the user, never in the log
        Assert.Contains(result.Errors, e => e.Message.Contains(Secret));
        Assert.All(_log.Entries, e =>
        {
            Assert.DoesNotContain(Secret, e.Message);
            Assert.DoesNotContain(e.State, s => $"{s.Value}".Contains(Secret));
        });
    }

    [Fact(
        DisplayName = "Refusals are logged at the level the app chooses, or not at all"
    )]
    public void RefusalLevel()
    {
        As(Services(r => r.RefusalLogLevel = LogLevel.Information), "u3")
            .Post(Report("nope"));
        As(Services(r => r.RefusalLogLevel = LogLevel.None), "u3")
            .Post(Report("nope"));

        Assert.Equal(LogLevel.Information, Assert.Single(Refusals).Level);
    }

    [Fact(
        DisplayName = "Other refusals are logged too: what could not be read, the columns, the page, a required filter"
    )]
    public void OtherRefusals()
    {
        var services = Services();
        var context = As(services, "u4", Finance);

        context.Post("{ not json " + Secret);
        context.Post(ReportRunTests.Definition("accounts", []));
        new ReportBuilderModel { Json = Report("accounts"), Page = 0 }.Build(
            context
        );

        Assert.Equal(
            [
                (
                    "report",
                    "it is not JSON, or has a member that is not understood"
                ),
                ("columns", "there are no columns"),
                ("page", "the page is less than 1 or further than MaxOffset"),
            ],
            Refusals.Select(e => ((string)e["Part"]!, (string)e["Reason"]!))
        );
        Assert.All(_log.Entries, e => Assert.DoesNotContain(Secret, e.Message));
    }

    [Fact(
        DisplayName = "A posted name is logged shortened, and with no control characters to start a line of its own"
    )]
    public void PostedNamesAreSafeToLog()
    {
        var root = "x\r\nForged entry " + new string('y', 200);

        As(Services(), "u5").Post(Report(root));

        var logged = (string)Assert.Single(Refusals)["Root"]!;

        Assert.Equal(101, logged.Length);
        Assert.StartsWith("x??Forged entry ", logged);
        Assert.EndsWith("…", logged);
    }

    [Fact(
        DisplayName = "A page that is shown is logged: root, user, the report's id, rows and how long, and never a value"
    )]
    public void PageIsLogged()
    {
        var services = Services();
        var json = ReportRunTests.Definition(
            "accounts",
            ["Name"],
            null,
            Cond("Name", "NotEqual", [Secret])
        );
        var context = As(services, "u6", Finance);
        var query = context.Plan(json).Compose();

        query.ToPage(query.Page.ToList());

        // The id a refusal of the same report would have
        context.Post(json.Replace("\"Name\"}]", "\"Nope\"}]"));

        var run = Assert.Single(_log.Entries, e => e.Id.Name == "ReportRun");

        Assert.Equal(LogLevel.Information, run.Level);
        Assert.Equal("accounts", run["Root"]);
        Assert.Equal("u6", run["UserId"]);
        Assert.Equal("page", run["Kind"]);
        Assert.Equal(1, run["Page"]);
        Assert.Equal(2L, run["Rows"]);
        Assert.True((double)run["DurationMs"]! >= 0);
        Assert.Equal(true, run["Completed"]);
        Assert.Matches("^[0-9a-f]{16}$", (string)run["ReportId"]!);
        Assert.NotEqual(run["ReportId"], Assert.Single(Refusals)["ReportId"]);
        Assert.DoesNotContain(Secret, run.Message);

        // The same report again is the same id
        var again = context.Plan(json).Compose();

        again.ToPage(again.Page.ToList());

        Assert.Equal(
            run["ReportId"],
            _log.Entries.Last(e => e.Id.Name == "ReportRun")["ReportId"]
        );
    }

    [Fact(
        DisplayName = "A download is logged when it ends, with how many rows were sent"
    )]
    public async Task DownloadIsLogged()
    {
        var context = As(Services(), "u7", Finance);
        var query = context
            .Plan(ReportRunTests.Definition("accounts", ["Name"]))
            .Compose();

        await ReportCsvResult.Write(
            query.Plan,
            query.Export.ToAsyncEnumerable(),
            Stream.Null,
            0,
            CancellationToken.None
        );

        var run = Assert.Single(_log.Entries, e => e.Id.Name == "ReportRun");

        Assert.Equal("export", run["Kind"]);
        Assert.Null(run["Page"]);
        Assert.Equal(2L, run["Rows"]);
        Assert.Equal(true, run["Completed"]);
    }

    /// <summary>Keeps what is logged, with its structured values.</summary>
    sealed class Recorder : ILoggerProvider
    {
        public ConcurrentQueue<Entry> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) =>
            new Logger(categoryName, this);

        public void Dispose() { }

        public sealed record Entry(
            string Category,
            LogLevel Level,
            EventId Id,
            string Message,
            IReadOnlyList<KeyValuePair<string, object?>> State
        )
        {
            public object? this[string name] =>
                State.Single(s => s.Key == name).Value;
        }

        sealed class Logger(string category, Recorder recorder) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) =>
                logLevel != LogLevel.None;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter
            ) =>
                recorder.Entries.Enqueue(
                    new Entry(
                        category,
                        logLevel,
                        eventId,
                        formatter(state, exception),
                        state as IReadOnlyList<KeyValuePair<string, object?>>
                            ?? []
                    )
                );
        }
    }
}
