namespace ExpressionBuilder.Web.Tests.Reports;

using ExpressionBuilder.Web.Tests.Models;
using TopMarksDevelopment.ExpressionBuilder.Web;
using static ExpressionBuilder.Web.Tests.Reports.ReportSetup;
using static ExpressionBuilder.Web.Tests.TestData;

/// <summary>
/// The posted report (version 2) is untrusted input: it names a root by key and properties by path, nothing in it can
/// name a type, and a member that is not understood, anywhere, refuses it.
/// </summary>
[Collection("Operation catalog")]
public class ReportDocumentTests
{
    static readonly ReportContext Context = ReportSetup
        .Services(new MemoryData(new Shop()))
        .As(Sales, Finance, HR, Warehouse);

    static FilterBuildError Refusal(string json) =>
        Assert.Single(Context.Post(json).Errors);

    const string NotUnderstood =
        "The report is not in a form that is understood.";
    const string Unreadable = "The report could not be read.";

    [Theory(
        DisplayName = "Nothing posted, or not a version 2 report, is refused"
    )]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{ "root": "accounts", "filter": { "type": "group" } }""")]
    [InlineData(
        """{ "version": 1, "root": "accounts", "filter": { "type": "group" } }"""
    )]
    [InlineData(
        """{ "version": 3, "root": "accounts", "filter": { "type": "group" } }"""
    )]
    [InlineData("""{ "version": 2, "root": "accounts" }""")]
    [InlineData("""{ "version": 2, "root": "accounts", "filter": null }""")]
    public void NotAReport(string? json) =>
        Assert.Equal(new FilterBuildError("", NotUnderstood), Refusal(json!));

    [Theory(DisplayName = "What is not JSON of the right shape can't be read")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData(
        """{ "version": "2", "root": "accounts", "filter": { "type": "group" } }"""
    )]
    [InlineData(
        """{ "version": 2, "root": ["accounts"], "filter": { "type": "group" } }"""
    )]
    [InlineData(
        """{ "version": 2, "root": "accounts", "filter": "Name == 'x'" }"""
    )]
    public void Unreadable_(string json) =>
        Assert.Equal(new FilterBuildError("", Unreadable), Refusal(json));

    [Fact(DisplayName = "A version 1 filter document is not a report")]
    public void VersionOneDocument() =>
        Assert.Equal(
            new FilterBuildError("", Unreadable),
            Refusal(Doc(Cond("Name", "Equal", ["x"])))
        );

    public static TheoryData<string> UnknownMembers() =>
        [
            // The top level, including the members later parts of the report builder will add
            """{ "version": 2, "root": "accounts", "filter": { "type": "group" }, "totals": [] }""",
            """{ "version": 2, "root": "accounts", "filter": { "type": "group" }, "groupBy": [] }""",
            """{ "version": 2, "root": "accounts", "filter": { "type": "group" }, "page": 2 }""",
            // A column and a sort key, including what a later column (a measure, a computed column) might carry
            """{ "version": 2, "root": "accounts", "filter": { "type": "group" }, "columns": [ { "field": "Name", "heading": "x" } ] }""",
            """{ "version": 2, "root": "accounts", "filter": { "type": "group" }, "columns": [ { "measure": "sum", "field": "Orders.Total" } ] }""",
            """{ "version": 2, "root": "accounts", "filter": { "type": "group" }, "columns": [ { "field": "Name", "expr": "Name + 1" } ] }""",
            """{ "version": 2, "root": "accounts", "filter": { "type": "group" }, "sort": [ { "field": "Name", "direction": "Asc", "nulls": "First" } ] }""",
            // The filter's group, a condition, a group inside it, and a manipulator
            """{ "version": 2, "root": "accounts", "filter": { "type": "group", "where": "1=1" } }""",
            """{ "version": 2, "root": "accounts", "filter": { "type": "group", "items": [ { "type": "condition", "field": "Name", "operation": "Equal", "values": ["x"], "sql": "1=1" } ] } }""",
            """{ "version": 2, "root": "accounts", "filter": { "type": "group", "items": [ { "type": "group", "extra": true, "items": [] } ] } }""",
            """{ "version": 2, "root": "accounts", "filter": { "type": "group", "items": [ { "type": "condition", "field": "Name", "operation": "Equal", "values": ["x"], "manipulators": [ { "name": "Trim", "method": "System.IO.File.Delete" } ] } ] } }""",
        ];

    [Theory(
        DisplayName = "A member that is not understood, at any level, refuses the report"
    )]
    [MemberData(nameof(UnknownMembers))]
    public void UnknownMemberRefused(string json) =>
        Assert.Equal(new FilterBuildError("", Unreadable), Refusal(json));

    [Fact(
        DisplayName = "The same reports without the unknown members are accepted"
    )]
    public void KnownMembersAccepted() =>
        Assert.True(
            Context
                .Post(
                    """{ "version": 2, "root": "accounts", "filter": { "type": "group", "items": [ { "type": "condition", "field": "Name", "operation": "Equal", "values": ["x"], "manipulators": [ { "name": "Trim" } ] }, { "type": "group", "items": [ { "type": "condition", "field": "Age", "operation": "IsNull" } ] } ] }, "columns": [ { "field": "Name" } ], "sort": [ { "field": "Name", "direction": "Asc" } ] }"""
                )
                .Succeeded
        );

    [Theory(DisplayName = "A $type, anywhere, refuses the report")]
    [InlineData(
        """{ "$type": "System.String", "version": 2, "root": "accounts", "filter": { "type": "group" } }"""
    )]
    [InlineData(
        """{ "version": 2, "root": "accounts", "filter": { "$type": "System.String", "type": "group" } }"""
    )]
    [InlineData(
        """{ "version": 2, "root": "accounts", "filter": { "type": "group", "items": [ { "$type": "TopMarksDevelopment.ExpressionBuilder.FilterStatement`1", "type": "condition", "field": "Name", "operation": "Equal", "values": ["x"] } ] } }"""
    )]
    [InlineData(
        """{ "version": 2, "root": "accounts", "filter": { "type": "group" }, "columns": [ { "$type": "System.String", "field": "Name" } ] }"""
    )]
    [InlineData(
        """{ "version": 2, "root": "accounts", "filter": { "type": "group" }, "sort": [ { "$type": "System.String", "field": "Name", "direction": "Asc" } ] }"""
    )]
    public void DollarTypeRefused(string json) =>
        Assert.Equal(new FilterBuildError("", Unreadable), Refusal(json));

    [Fact(
        DisplayName = "A member given twice refuses the report, rather than the last one winning"
    )]
    public void DuplicateMember() =>
        Assert.Equal(
            new FilterBuildError("", Unreadable),
            Refusal(
                """{ "version": 2, "root": "employers", "root": "accounts", "filter": { "type": "group" } }"""
            )
        );

    public static TheoryData<string, string> TypeNamesInEachMember() =>
        new()
        {
            { Report("System.String"), "root" },
            { Report(typeof(Account).FullName!), "root" },
            { Report(typeof(Account).AssemblyQualifiedName!), "root" },
            { Report("Account"), "root" },
            {
                Report("accounts", Cond("System.Type", "Equal", ["x"])),
                "filter.items[0]"
            },
            {
                Report("accounts", Cond("Name.GetType", "Equal", ["x"])),
                "filter.items[0]"
            },
            {
                Report(
                    "accounts",
                    Cond(
                        "Name",
                        typeof(TopMarksDevelopment.ExpressionBuilder.Operations.Equal).FullName!,
                        ["x"]
                    )
                ),
                "filter.items[0]"
            },
            {
                Report(
                    "accounts",
                    Group(
                        [Cond("Name", "Equal", ["x"])],
                        collection: "System.Collections.Generic.List`1"
                    )
                ),
                "filter.items[0]"
            },
            {
                Report(
                    "accounts",
                    Cond(
                        "Name",
                        "Equal",
                        ["x"],
                        manipulators: [new { name = "System.IO.File" }]
                    )
                ),
                "filter.items[0]"
            },
            { Shown("accounts", ["System.String"]), "columns[0]" },
            {
                Shown("accounts", [typeof(Account).AssemblyQualifiedName!]),
                "columns[0]"
            },
            { Shown("accounts", ["Id"], ("System.String", "Asc")), "sort[0]" },
            {
                Shown(
                    "accounts",
                    ["Id"],
                    ("Name", "System.ComponentModel.ListSortDirection")
                ),
                "sort[0]"
            },
        };

    [Theory(DisplayName = "A type name posted in any member is refused")]
    [MemberData(nameof(TypeNamesInEachMember))]
    public void TypeNameRefused(string json, string path)
    {
        var result = Context.Post(json);

        Assert.False(result.Succeeded);
        Assert.Equal(path, result.Errors[0].Path);
    }

    [Fact(DisplayName = "A filter that is not a group is refused where it is")]
    public void FilterMustBeAGroup() =>
        Assert.Equal(
            new FilterBuildError(
                "filter",
                "The filter must start with a group."
            ),
            Refusal(
                Serialize(
                    new
                    {
                        version = 2,
                        root = "accounts",
                        filter = Cond("Name", "Equal", ["x"]),
                        columns = new[] { new { field = "Id" } },
                    }
                )
            )
        );

    [Fact(
        DisplayName = "Version 2 reads its members whatever their case, as version 1 does"
    )]
    public void CaseOfMembers() =>
        Assert.True(
            Context
                .Post(
                    """{ "Version": 2, "ROOT": "accounts", "Filter": { "Type": "group" }, "Columns": [ { "Field": "Name" } ], "SORT": [ { "FIELD": "Name", "Direction": "Asc" } ] }"""
                )
                .Succeeded
        );

    [Fact(DisplayName = "The root key is matched exactly")]
    public void RootKeyIsExact() =>
        Assert.Equal("root", Refusal(Report("Accounts")).Path);

    #region Limits: one over each is refused

    [Fact(
        DisplayName = "A report longer than MaxPayloadLength is refused before it is read"
    )]
    public void Oversize()
    {
        var json = Report(
            "accounts",
            Cond("Name", "Equal", [new string('a', 70_000)])
        );

        Assert.Equal(
            new FilterBuildError("", "The report is too large."),
            Refusal(json)
        );
    }

    [Fact(DisplayName = "JSON nested more deeply than it may be is refused")]
    public void JsonTooDeep()
    {
        // Written by hand: the serializer would refuse to write it
        var group = """{ "type": "group", "items": [] }""";

        for (var i = 0; i < 40; i++)
            group = $$"""{ "type": "group", "items": [{{group}}] }""";

        Assert.Equal(
            new FilterBuildError("", Unreadable),
            Refusal(
                $$"""{ "version": 2, "root": "accounts", "filter": {{group}} }"""
            )
        );
    }

    [Fact(
        DisplayName = "Groups nested more deeply than MaxGroupDepth are refused"
    )]
    public void GroupsTooDeep()
    {
        object group = Group([Cond("Name", "Equal", ["x"])]);

        for (var i = 0; i < 5; i++)
            group = Group([group]);

        var result = Context.Post(Report("accounts", group));

        Assert.Contains(result.Errors, e =>
            e.Message == "Groups are nested too deeply."
        );
    }

    [Fact(DisplayName = "A report may have 30 conditions, not 31")]
    public void Conditions()
    {
        object[] Many(int n) =>
            [
                .. Enumerable
                    .Range(0, n)
                    .Select(_ => Cond("Name", "Equal", ["x"])),
            ];

        Assert.True(Context.Post(Report("accounts", Many(30))).Succeeded);
        Assert.Contains(Context.Post(Report("accounts", Many(31))).Errors, e =>
            e.Message == "A filter can have at most 30 conditions."
        );
    }

    [Fact(
        DisplayName = "Too many values, too long a value, too many adjustments and too long a path are refused"
    )]
    public void OtherLimits()
    {
        bool Refused(object condition) =>
            !Context.Post(Report("accounts", condition)).Succeeded;

        Assert.True(
            Refused(
                Cond(
                    "Name",
                    "In",
                    [.. Enumerable.Range(0, 51).Select(i => $"{i}")]
                )
            )
        );
        Assert.True(Refused(Cond("Name", "Equal", [new string('a', 501)])));
        Assert.True(
            Refused(
                Cond(
                    "Name",
                    "Equal",
                    ["x"],
                    manipulators:
                    [
                        .. Enumerable
                            .Range(0, 9)
                            .Select(_ => new { name = "Trim" }),
                    ]
                )
            )
        );
    }

    [Fact(
        DisplayName = "A path longer than MaxNavigationDepth is refused like one that does not exist"
    )]
    public void PathTooLong()
    {
        var context = ReportSetup
            .Services(new MemoryData(new Shop()), r =>
            {
                Configure(r);
                r.Filter.MaxNavigationDepth = 1;
            })
            .As(HR);

        var tooLong = context.Post(
            Report("accounts", Cond("Employer.Name", "Equal", ["x"]))
        );

        Assert.Equal(
            "\"Employer.Name\" is not a property that can be filtered on.",
            Assert.Single(tooLong.Errors).Message
        );
        Assert.True(
            Context
                .Post(Report("accounts", Cond("Employer.Name", "Equal", ["x"])))
                .Succeeded
        );
    }

    #endregion Limits: one over each is refused
}
