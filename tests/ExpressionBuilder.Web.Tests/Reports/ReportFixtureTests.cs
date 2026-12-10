namespace ExpressionBuilder.Web.Tests.Reports;

using System.ComponentModel;
using ExpressionBuilder.Web.Tests.Models;
using Microsoft.Extensions.DependencyInjection;
using TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// The other half of the report script's contract tests: the reports it posts when a user fills in the interface
/// (<c>client/test/fixtures/posted/report-*.json</c>, written over the schema of <see cref="Person"/>) must be
/// accepted for a root over the same people, with the columns and sort the user chose, in order.
/// </summary>
[Collection("Operation catalog")]
public class ReportFixtureTests
{
    static readonly ReportContext Context = new ServiceCollection()
        .AddReportBuilder(reports =>
            reports
                .AddRoot<Person>("people", "People")
                .Source(_ => TestData.People().AsQueryable())
                .Key(p => p.Id)
        )
        .BuildServiceProvider()
        .As();

    /// <summary>The fixture; who it should find; its columns; and its sort, a "-" before a key that is descending.</summary>
    public static TheoryData<string, int[], string[], string[]> Scenarios =>
        new()
        {
            { "report-nothing-chosen", [1, 2, 3, 4], [], [] },
            // Age over 30, three columns (one moved up, one removed), sorted by country (down) then age
            {
                "report-columns-and-sort",
                [1, 2],
                ["Name", "Home.Country.Name", "Employer.Name"],
                ["-Home.Country.Name", "Age"]
            },
        };

    [Theory(
        DisplayName = "What the report script posts is accepted, finds the right people and keeps the columns and sort in order"
    )]
    [MemberData(nameof(Scenarios))]
    public void ScriptOutputIsAcceptedByTheServer(
        string name,
        int[] expected,
        string[] columns,
        string[] sort
    )
    {
        var json = File.ReadAllText(
            Path.Combine(PostedFixtureTests.FixtureFolder(), name + ".json")
        );

        var result = Context.Post(json);

        Assert.True(result.Succeeded, string.Join("; ", result.Errors));

        var plan = result.Plan!;

        Assert.Equal<int>(
            expected,
            plan.Source().Cast<Person>().Select(p => p.Id).Order()
        );
        Assert.Equal(columns, plan.Columns.Select(c => c.Path));
        Assert.Equal(
            sort,
            plan.Sort.Select(s =>
                (s.Direction == ListSortDirection.Descending ? "-" : "")
                + s.Field.Path
            )
        );
    }

    [Fact(
        DisplayName = "Every report fixture the script writes has an expectation here"
    )]
    public void NoFixtureIsLeftUntested()
    {
        var known = Scenarios.Select(s => (string)s[0]).Order().ToList();
        var written = Directory
            .GetFiles(PostedFixtureTests.FixtureFolder(), "report-*.json")
            .Select(f => Path.GetFileNameWithoutExtension(f))
            .Order()
            .ToList();

        Assert.Equal<string>(known, written);
    }
}
