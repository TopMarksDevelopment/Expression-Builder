namespace ExpressionBuilder.Web.Tests.Reports;

using System.ComponentModel;
using ExpressionBuilder.Web.Tests.Models;
using TopMarksDevelopment.ExpressionBuilder.Web;
using static ExpressionBuilder.Web.Tests.Reports.ReportSetup;
using static ExpressionBuilder.Web.Tests.TestData;

/// <summary>
/// A report's columns and the keys its rows are sorted by are paths, checked through the same schema as the filter:
/// only a value the user may see is accepted, and everything else gets the message a property that does not exist
/// gets.
/// </summary>
[Collection("Operation catalog")]
public class ReportColumnsTests
{
    static readonly IServiceProvider Services = ReportSetup.Services(
        new MemoryData(new Shop())
    );

    static readonly ReportContext Everyone = Services.As(
        Sales,
        Finance,
        HR,
        Warehouse
    );

    static string NotShown(string path) =>
        $"\"{path}\" is not a property that can be shown.";

    static string NotSorted(string path) =>
        $"\"{path}\" is not a property that can be sorted by.";

    [Fact(
        DisplayName = "Columns and sort keys come back in the order they were posted, with their whole path and label"
    )]
    public void OrderPreserved()
    {
        var plan = Everyone.Plan(
            Shown(
                "accounts",
                ["Tier", "Home.City", "Name", "Employer.Name", "Born"],
                ("Home.Postcode", "Desc"),
                ("Name", "Asc"),
                ("Id", "Desc")
            )
        );

        Assert.Equal(
            ["Tier", "Home.City", "Name", "Employer.Name", "Born"],
            plan.Columns.Select(c => c.Path)
        );
        Assert.Equal(
            ["Tier", "Home › City", "Name", "Employer › Name", "Born"],
            plan.Columns.Select(c => c.Label)
        );
        Assert.Equal(
            [
                FieldKind.Enum,
                FieldKind.String,
                FieldKind.String,
                FieldKind.String,
                FieldKind.Date,
            ],
            plan.Columns.Select(c => c.Kind)
        );
        Assert.Equal(
            [
                ("Home.Postcode", ListSortDirection.Descending),
                ("Name", ListSortDirection.Ascending),
                ("Id", ListSortDirection.Descending),
            ],
            plan.Sort.Select(s => (s.Field.Path, s.Direction))
        );
    }

    [Fact(
        DisplayName = "A report must show at least one column: none, or no columns member, is refused"
    )]
    public void NoneChosen()
    {
        var none = Everyone.Post(Shown("accounts", []));
        var missing = Everyone.Post(
            """{ "version": 2, "root": "accounts", "filter": { "type": "group", "connector": "And", "items": [] } }"""
        );

        foreach (var result in new[] { none, missing })
        {
            Assert.False(result.Succeeded);
            Assert.Equal(
                new FilterBuildError("columns", "Choose at least one column."),
                Assert.Single(result.Errors)
            );
        }
    }

    [Fact(DisplayName = "A report with columns and no sort has no sort")]
    public void NoSort()
    {
        var plan = Everyone.Plan(Shown("accounts", ["Name"]));

        Assert.Equal("Name", Assert.Single(plan.Columns).Path);
        Assert.Empty(plan.Sort);
    }

    [Fact(
        DisplayName = "A key may sort the rows whether or not it is one of the columns"
    )]
    public void SortByAColumnThatIsNotShown()
    {
        var plan = Everyone.Plan(Shown("accounts", ["Name"], ("Age", "Asc")));

        Assert.Equal("Age", Assert.Single(plan.Sort).Field.Path);
    }

    public static TheoryData<string, string, string> HiddenAndMissing() =>
        new()
        {
            // what is hidden from a user with no roles, and a name that does not exist
            { "Balance", "Balanze", "a restricted property" },
            {
                "Employer.Name",
                "Employez.Name",
                "a property of a restricted class"
            },
            {
                "Employer.Id",
                "Employer.Ix",
                "a property of a restricted class"
            },
        };

    [Theory(
        DisplayName = "A hidden property is refused as a column and as a sort with the message a missing one gets"
    )]
    [MemberData(nameof(HiddenAndMissing))]
    public void HiddenAndMissingAreTheSame(
        string hidden,
        string missing,
        string _
    )
    {
        var context = Services.As();

        var hiddenErrors = context
            .Post(Shown("accounts", [hidden], (hidden, "Asc")))
            .Errors;
        var missingErrors = context
            .Post(Shown("accounts", [missing], (missing, "Asc")))
            .Errors;

        Assert.Equal(
            [
                new FilterBuildError("columns[0]", NotShown(hidden)),
                new FilterBuildError("sort[0]", NotSorted(hidden)),
            ],
            hiddenErrors
        );
        Assert.Equal(
            missingErrors.Select(e =>
                (e.Path, e.Message.Replace(missing, "?"))
            ),
            hiddenErrors.Select(e => (e.Path, e.Message.Replace(hidden, "?")))
        );

        // And the user who may see it may use it
        Assert.True(
            Everyone
                .Post(Shown("accounts", [hidden], (hidden, "Asc")))
                .Succeeded
        );
    }

    [Theory(
        DisplayName = "A relationship or a collection is not a value: refused as a column and a sort, as a missing property is"
    )]
    [InlineData("accounts", "Home")] // a relationship (an owned object)
    [InlineData("accounts", "Employer")] // a relationship to an entity
    [InlineData("accounts", "Orders")] // a collection of entities
    [InlineData("accounts", "Tags")] // a collection of plain values
    [InlineData("orders", "Lines")] // a collection, on another root
    public void NonValuesRefused(string root, string path) =>
        Assert.Equal(
            [
                new FilterBuildError("columns[0]", NotShown(path)),
                new FilterBuildError("sort[0]", NotSorted(path)),
            ],
            Everyone.Post(Shown(root, [path], (path, "Desc"))).Errors
        );

    [Theory(
        DisplayName = "A path through a collection or a plain value, empty or malformed, is refused as a missing property is"
    )]
    [InlineData("Orders.Total")] // through a collection
    [InlineData("Orders.Reference")]
    [InlineData("Tags.Length")]
    [InlineData("Name.Length")] // through a plain value
    [InlineData("Home.City.Length")]
    [InlineData("")]
    [InlineData(".Name")]
    [InlineData("Home.")]
    [InlineData("Home..City")]
    [InlineData("name")] // paths are matched exactly, as a condition's are
    [InlineData("System.String")]
    [InlineData("Name.GetType")]
    public void BadPathsRefused(string path) =>
        Assert.Equal(
            [
                new FilterBuildError("columns[0]", NotShown(path)),
                new FilterBuildError("sort[0]", NotSorted(path)),
            ],
            Everyone.Post(Shown("accounts", [path], (path, "Asc"))).Errors
        );

    [Fact(
        DisplayName = "A path longer than MaxNavigationDepth is refused as a column and a sort, as a missing property is"
    )]
    public void TooDeep()
    {
        var shallow = ReportSetup
            .Services(new MemoryData(new Shop()), reports =>
            {
                Configure(reports);
                reports.Filter.MaxNavigationDepth = 1;
            })
            .As(HR);

        // Two names, one more than allowed here, and allowed by the default
        Assert.Equal(
            [
                new FilterBuildError("columns[0]", NotShown("Home.City")),
                new FilterBuildError("sort[0]", NotSorted("Home.City")),
            ],
            shallow
                .Post(Shown("accounts", ["Home.City"], ("Home.City", "Asc")))
                .Errors
        );
        Assert.True(
            Services
                .As(HR)
                .Post(Shown("accounts", ["Home.City"], ("Home.City", "Asc")))
                .Succeeded
        );
    }

    [Fact(DisplayName = "A column or a sort key given twice is refused")]
    public void Duplicates()
    {
        var result = Everyone.Post(
            Shown(
                "accounts",
                ["Name", "Home.City", "Name"],
                ("Age", "Asc"),
                ("Age", "Desc")
            )
        );

        Assert.False(result.Succeeded);
        Assert.Equal(
            [
                new FilterBuildError(
                    "columns[2]",
                    "\"Name\" is already a column."
                ),
                new FilterBuildError(
                    "sort[1]",
                    "\"Age\" is already sorted by."
                ),
            ],
            result.Errors
        );
    }

    [Theory(DisplayName = "A direction is exactly Asc or Desc")]
    [InlineData("""{ "field": "Name", "direction": "asc" }""")]
    [InlineData("""{ "field": "Name", "direction": "Ascending" }""")]
    [InlineData("""{ "field": "Name", "direction": "" }""")]
    [InlineData("""{ "field": "Name", "direction": null }""")]
    [InlineData("""{ "field": "Name" }""")]
    public void DirectionRefused(string key) =>
        Assert.Equal(
            new FilterBuildError("sort[0]", "Choose to sort up or down."),
            Assert.Single(
                Everyone
                    .Post(
                        $$"""{ "version": 2, "root": "accounts", "filter": { "type": "group" }, "columns": [ { "field": "Id" } ], "sort": [ {{key}} ] }"""
                    )
                    .Errors
            )
        );

    [Theory(
        DisplayName = "A column or sort key that is not an object with a field is refused"
    )]
    [InlineData("""{ "columns": [ null ] }""", "columns[0]")]
    [InlineData("""{ "columns": [ {} ] }""", "columns[0]")]
    [InlineData(
        """{ "columns": [ { "field": "Id" } ], "sort": [ null ] }""",
        "sort[0]"
    )]
    public void MissingFieldRefused(string members, string path)
    {
        var json =
            """{ "version": 2, "root": "accounts", "filter": { "type": "group" }, """
            + members[1..];
        var result = Everyone.Post(json);

        Assert.False(result.Succeeded);
        Assert.Equal(path, result.Errors[0].Path);
    }

    [Theory(
        DisplayName = "Columns and sort of the wrong shape can't be read, as the rest of a report can't"
    )]
    [InlineData("""{ "columns": "Name" }""")]
    [InlineData("""{ "columns": [ "Name" ] }""")]
    [InlineData("""{ "columns": [ { "field": ["Name"] } ] }""")]
    [InlineData("""{ "sort": { "field": "Name", "direction": "Asc" } }""")]
    [InlineData("""{ "sort": [ { "field": "Name", "direction": 0 } ] }""")]
    [InlineData("""{ "sort": [ { "field": "Name", "direction": 1 } ] }""")]
    [InlineData(
        """{ "columns": [ { "field": "Name", "field": "Balance" } ] }"""
    )]
    [InlineData("""{ "columns": [], "columns": [ { "field": "Name" } ] }""")]
    public void WrongShape(string members) =>
        Assert.Equal(
            new FilterBuildError("", "The report could not be read."),
            Assert.Single(
                Everyone
                    .Post(
                        """{ "version": 2, "root": "accounts", "filter": { "type": "group" }, """
                            + members[1..]
                    )
                    .Errors
            )
        );

    [Fact(
        DisplayName = "A report may show 25 columns and sort by 3 keys, not 26 or 4, and the limits are refused before any is looked up"
    )]
    public void DefaultLimits()
    {
        var paths = new[]
        {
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
        };

        // 25 of them: what there are, then made-up ones that are refused one by one if the count is allowed
        var allowed = paths.Take(17).ToArray();

        Assert.True(Everyone.Post(Shown("accounts", allowed)).Succeeded);

        var twentyFive = allowed
            .Concat(Enumerable.Range(0, 8).Select(i => "Nope" + i))
            .ToArray();
        var twentySix = twentyFive.Append("Nope8").ToArray();

        Assert.Equal(
            8,
            Everyone.Post(Shown("accounts", twentyFive)).Errors.Count
        );
        Assert.Equal(
            new FilterBuildError(
                "columns",
                "A report can show up to 25 columns."
            ),
            Assert.Single(Everyone.Post(Shown("accounts", twentySix)).Errors)
        );

        Assert.True(
            Everyone
                .Post(
                    Shown(
                        "accounts",
                        ["Id"],
                        ("Name", "Asc"),
                        ("Age", "Desc"),
                        ("Id", "Asc")
                    )
                )
                .Succeeded
        );
        Assert.Equal(
            new FilterBuildError(
                "sort",
                "A report can be sorted by up to 3 properties."
            ),
            Assert.Single(
                Everyone
                    .Post(
                        Shown(
                            "accounts",
                            ["Id"],
                            ("Name", "Asc"),
                            ("Age", "Desc"),
                            ("Id", "Asc"),
                            ("Nope", "Asc")
                        )
                    )
                    .Errors
            )
        );
    }

    [Fact(DisplayName = "MaxColumns and MaxSorts are the application's to set")]
    public void SettingsChangeTheLimits()
    {
        var context = ReportSetup
            .Services(new MemoryData(new Shop()), reports =>
            {
                Configure(reports);
                reports.MaxColumns = 2;
                reports.MaxSorts = 1;
            })
            .As();

        Assert.True(
            context
                .Post(Shown("accounts", ["Id", "Name"], ("Id", "Asc")))
                .Succeeded
        );
        Assert.Equal(
            [
                new FilterBuildError(
                    "columns",
                    "A report can show up to 2 columns."
                ),
                new FilterBuildError(
                    "sort",
                    "A report can be sorted by up to 1 properties."
                ),
            ],
            context
                .Post(
                    Shown(
                        "accounts",
                        ["Id", "Name", "Age"],
                        ("Id", "Asc"),
                        ("Name", "Asc")
                    )
                )
                .Errors
        );
    }

    [Fact(
        DisplayName = "What is wrong with the filter, the columns and the sort is all reported, and there is no plan"
    )]
    public void EveryErrorIsReported()
    {
        var json = Serialize(
            new
            {
                version = 2,
                root = "accounts",
                filter = new
                {
                    type = "group",
                    connector = "And",
                    items = new[] { Cond("Nope", "Equal", ["x"]) },
                },
                columns = new[] { new { field = "Nope" } },
                sort = new[] { new { field = "Nope", direction = "Up" } },
            }
        );

        var result = Everyone.Post(json);

        Assert.Null(result.Plan);
        Assert.Equal(
            ["filter.items[0]", "columns[0]", "sort[0]", "sort[0]"],
            result.Errors.Select(e => e.Path)
        );

        // A good filter with a bad column has no plan either
        Assert.Null(Everyone.Post(Shown("accounts", ["Nope"])).Plan);
    }
}
