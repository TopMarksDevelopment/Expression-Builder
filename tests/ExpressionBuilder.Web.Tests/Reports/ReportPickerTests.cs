namespace ExpressionBuilder.Web.Tests.Reports;

using System.Text.Json;
using ExpressionBuilder.Web.Tests.Models;
using TopMarksDevelopment.ExpressionBuilder.Web;
using static ExpressionBuilder.Web.Tests.Reports.ReportSetup;

/// <summary>
/// What <c>&lt;report-builder&gt;</c> shows a user: the roots they may use, the one chosen, and its filter builder
/// with the schema built for them. The page itself, over HTTP, is in <see cref="ReportPageTests"/>.
/// </summary>
[Collection("Operation catalog")]
public class ReportPickerTests
{
    readonly IServiceProvider _services = ReportSetup.Services(
        new MemoryData(new Shop())
    );

    ReportBuilderViewModel Show(
        string[] roles,
        string? requested,
        string? posted = null
    ) =>
        ReportBuilderTagHelper.ViewModel(
            _services.Options(),
            _services.As(roles),
            "Report.Json",
            posted,
            requested,
            "eb-test"
        );

    static string[] ExpectedRoots(string[] roles) =>
        [
            "accounts",
            .. roles.Contains(Sales) ? ["orders"] : Array.Empty<string>(),
            .. roles.Contains(HR) ? ["employers"] : Array.Empty<string>(),
        ];

    static string Filter(object group) =>
        Serialize(new { version = 1, root = group });

    static readonly object Bob = new
    {
        type = "condition",
        field = "Name",
        operation = "Equal",
        values = new[] { "Bob" },
    };

    static readonly object NameIsBob = new
    {
        type = "group",
        connector = "And",
        items = new[] { Bob },
    };

    public static TheoryData<string[]> AllUsers()
    {
        var data = new TheoryData<string[]>();

        foreach (var user in Users)
            data.Add(user);

        return data;
    }

    [Theory(
        DisplayName = "Picker: only the roots the user may use, in the order they were added"
    )]
    [MemberData(nameof(AllUsers))]
    public void ListsOnlyAllowedRoots(string[] roles)
    {
        var model = Show(roles, null);

        Assert.Equal(ExpectedRoots(roles), model.Roots.Select(r => r.Key));
        Assert.Equal("accounts", model.Current!.Key);
    }

    [Theory(DisplayName = "Picker: ?root= chooses each root the user may use")]
    [MemberData(nameof(AllUsers))]
    public void ChoosesTheRequestedRoot(string[] roles)
    {
        foreach (var key in ExpectedRoots(roles))
        {
            var model = Show(roles, key);

            Assert.Equal(key, model.Current!.Key);
            Assert.Same(model.Current, model.Roots.Single(r => r.Key == key));
        }
    }

    [Theory(
        DisplayName = "Picker: an unknown or disallowed ?root= shows the first root, exactly as one that does not exist"
    )]
    [InlineData("orders")] // the root needs Sales
    [InlineData("employers")] // the root's class needs HR
    [InlineData("nothing")]
    [InlineData("ORDERS")]
    [InlineData("TopMarksDevelopment.ExpressionBuilder.Web.Tests.Models.Order")]
    [InlineData("")]
    [InlineData(null)]
    public void UnknownAndDisallowedLookAlike(string? requested)
    {
        var unknown = Show([], "does-not-exist");
        var model = Show([], requested);

        Assert.Equal("accounts", model.Current!.Key);
        Assert.Equal(["accounts"], model.Roots.Select(r => r.Key));
        Assert.Equal(unknown.Filter!.SchemaJson, model.Filter!.SchemaJson);
        Assert.Null(model.Filter.Json);
    }

    [Theory(
        DisplayName = "Picker: the filter builder has the schema built for this user and root"
    )]
    [MemberData(nameof(AllUsers))]
    public void TheSchemaIsTheUsers(string[] roles)
    {
        var reports = _services.Options();
        var context = _services.As(roles);

        foreach (var key in ExpectedRoots(roles))
        {
            var model = Show(roles, key);
            var expected = reports
                .SchemaFor(model.Current!, reports.AccessFor(context))
                .ToJson();

            Assert.Equal(expected, model.Filter!.SchemaJson);
        }

        using var accounts = JsonDocument.Parse(
            Show(roles, "accounts").Filter!.SchemaJson
        );

        Assert.Equal(
            roles.Contains(Finance),
            accounts.RootElement.GetRawText().Contains("\"Balance\"")
        );
    }

    [Fact(
        DisplayName = "Picker: the filter builder's own input is not posted, and the report's is"
    )]
    public void PostsTheReportOnly()
    {
        var model = Show([], null);

        Assert.Equal("Report.Json", model.Name);
        Assert.Equal("", model.Filter!.Name);
        Assert.Equal("eb-test", model.Id);
        Assert.Equal("eb-test-filter", model.Filter.Id);
    }

    [Fact(
        DisplayName = "Picker: a posted report keeps its root and its filter, whatever ?root= says"
    )]
    public void APostedReportKeepsItsRoot()
    {
        var posted = Report("orders", Bob);
        var model = Show([Sales], "accounts", posted);

        Assert.Equal("orders", model.Current!.Key);
        Assert.Equal(
            JsonSerializer.Serialize(
                JsonDocument.Parse(Filter(NameIsBob)).RootElement
            ),
            JsonSerializer.Serialize(
                JsonDocument.Parse(model.Filter!.Json!).RootElement
            )
        );
    }

    [Fact(
        DisplayName = "Picker: a posted report is given back to the script for its root, with the limits of columns and sort"
    )]
    public void APostedReportKeepsItsColumnsAndSort()
    {
        var posted = Shown(
            "orders",
            ["Reference", "Placed"],
            ("Placed", "Desc")
        );
        var model = Show([Sales], "accounts", posted);

        Assert.Equal("orders", model.Current!.Key);
        Assert.Equal(posted, model.Json);
        Assert.Equal(25, model.MaxColumns);
        Assert.Equal(3, model.MaxSorts);

        // Nothing posted, nothing given back
        Assert.Null(Show([Sales], "orders").Json);

        var services = ReportSetup.Services(new MemoryData(new Shop()), r =>
        {
            Configure(r);
            r.MaxColumns = 7;
            r.MaxSorts = 1;
        });
        var limited = ReportBuilderTagHelper.ViewModel(
            services.Options(),
            services.As(),
            "Report.Json",
            null,
            null
        );

        Assert.Equal(7, limited.MaxColumns);
        Assert.Equal(1, limited.MaxSorts);
    }

    [Fact(
        DisplayName = "Picker: a posted report on a root the user may not use is not carried to another root"
    )]
    public void APostedReportOnADisallowedRootStartsAgain()
    {
        var posted = Report("orders", Bob);
        var model = Show([], "accounts", posted);

        Assert.Equal("accounts", model.Current!.Key);
        Assert.Null(model.Filter!.Json);
        Assert.Null(model.Json);
        Assert.Equal(
            Show([], "accounts").Filter!.SchemaJson,
            model.Filter.SchemaJson
        );
    }

    [Theory(
        DisplayName = "Picker: a posted report that can't be read starts again"
    )]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"version\":2}")]
    [InlineData("{\"version\":2,\"root\":3}")]
    public void AnUnreadableReportStartsAgain(string posted)
    {
        var model = Show([Sales], "orders", posted);

        Assert.Equal("orders", model.Current!.Key);
        Assert.Null(model.Filter!.Json);
        Assert.Null(model.Json);
    }

    [Fact(
        DisplayName = "Picker: a user who may use no root gets no root and no filter builder"
    )]
    public void NoRoots()
    {
        var services = ReportSetup.Services(new MemoryData(new Shop()), r =>
            r.AddRoot<Order>("orders", "Orders")
                .Source(_ => Enumerable.Empty<Order>().AsQueryable())
                .UniqueKey(o => o.Id)
                .Authorize(ctx => ctx.User.IsInRole(Sales))
        );
        var model = ReportBuilderTagHelper.ViewModel(
            services.Options(),
            services.As(),
            "Report.Json",
            null,
            "orders"
        );

        Assert.Empty(model.Roots);
        Assert.Null(model.Current);
        Assert.Null(model.Filter);
        Assert.Same(services.Options().Labels, model.Labels);
    }
}
