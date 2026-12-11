namespace ExpressionBuilder.Web.E2E;

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

/// <summary>
/// The report builder's root picker in a browser: choosing what to report on with the keyboard, the filter that
/// follows the choice, and the question before conditions are discarded.
/// </summary>
[Collection(SampleAppCollection.Name)]
public partial class ReportBuilderTests(SampleApp app)
{
    [GeneratedRegex(@"/Reports\?root=suppliers$")]
    private static partial Regex OnSuppliers();

    public static TheoryData<string> Browsers => SampleAppCollection.Browsers;

    static ILocator Root(IPage page, string label) =>
        page.Locator("[data-eb-report-builder] nav")
            .GetByRole(AriaRole.Link, new() { Name = label, Exact = true });

    /// <summary>The names the property list of a condition offers.</summary>
    static async Task<IReadOnlyList<string>> PropertiesAsync(ILocator row) =>
        await row.Locator("[data-eb-field] option").AllInnerTextsAsync();

    /// <summary>The report, as it is about to be posted.</summary>
    static async Task<JsonElement> ReportAsync(IPage page) =>
        JsonDocument
            .Parse(
                await page.Locator("[data-eb-report-input]").InputValueAsync()
            )
            .RootElement;

    /// <summary>
    /// Moves focus to a root's link from the keyboard, tabbing forward from the top of the page: Firefox does not
    /// wrap from the last control on the page back to the first, as Chromium does, so tabbing on from wherever focus
    /// was left (in the filter, below the picker) never reaches it. WebKit leaves links out of the Tab order unless the
    /// platform is told otherwise (as Safari does), so there the link is focused directly and only Enter is the
    /// keyboard's.
    /// </summary>
    static async Task FocusRootAsync(IPage page, string engine, string label)
    {
        var link = Root(page, label);

        if (engine == "webkit")
        {
            await link.FocusAsync();

            return;
        }

        // The first thing on the page that takes focus: the sample's own navigation, above the report builder
        await page.Locator("body a[href]").First.FocusAsync();

        for (var i = 0; i < 20; i++)
        {
            await page.Keyboard.PressAsync("Tab");

            if (
                await link.EvaluateAsync<bool>(
                    "e => e === document.activeElement"
                )
            )
                return;
        }

        Assert.Fail($"Tab never reached the link to {label}");
    }

    [Theory(
        DisplayName = "Reports: a root is chosen with the keyboard, and the filter offers that root's fields"
    )]
    [MemberData(nameof(Browsers))]
    public async Task ChooseARootWithTheKeyboard(string engine)
    {
        var page = await app.OpenAsync(engine, "/Reports");
        var builder = new Builder(page);

        await Expect(Root(page, "Products"))
            .ToHaveAttributeAsync("aria-current", "page");
        Assert.Contains(
            "Price",
            await PropertiesAsync(await builder.AddConditionAsync())
        );

        // Remove it again, so there is nothing to lose
        await page.Locator("[data-eb-remove]").ClickAsync();

        await FocusRootAsync(page, engine, "Suppliers");
        await page.Keyboard.PressAsync("Enter");

        await Expect(page).ToHaveURLAsync(OnSuppliers());
        await Expect(Root(page, "Suppliers"))
            .ToHaveAttributeAsync("aria-current", "page");
        await Expect(Root(page, "Products"))
            .Not.ToHaveAttributeAsync("aria-current", "page");

        var fields = await PropertiesAsync(await builder.AddConditionAsync());

        Assert.Contains("Country", fields);
        Assert.DoesNotContain("Price", fields);
        Assert.Equal(
            "suppliers",
            (await ReportAsync(page)).GetProperty("root").GetString()
        );
        Assert.Empty(await page.ProblemsAsync());
    }

    [Theory(
        DisplayName = "Reports: changing root asks before discarding conditions; no stays, yes resets the filter"
    )]
    [MemberData(nameof(Browsers))]
    public async Task ChangingRootAsksFirst(string engine)
    {
        var page = await app.OpenAsync(engine, "/Reports");
        var builder = new Builder(page);
        var asked = new List<string>();
        var answer = false;

        page.Dialog += async (_, dialog) =>
        {
            asked.Add(dialog.Message);

            if (answer)
                await dialog.AcceptAsync();
            else
                await dialog.DismissAsync();
        };

        await Builder.FillAsync(
            await builder.AddConditionAsync(),
            "Name",
            "Contains",
            "bike"
        );

        await FocusRootAsync(page, engine, "Suppliers");
        await page.Keyboard.PressAsync("Enter");

        // No: still on products, with the condition
        await Expect(page.Locator("[data-eb-condition]")).ToHaveCountAsync(1);
        Assert.EndsWith("/Reports", page.Url);
        Assert.Equal(
            ["Your report will be discarded. Report on something else?"],
            asked
        );
        Assert.Equal(
            1,
            (await ReportAsync(page))
                .GetProperty("filter")
                .GetProperty("items")
                .GetArrayLength()
        );

        // Yes: on suppliers, with an empty filter
        answer = true;
        await Root(page, "Suppliers").FocusAsync();
        await page.Keyboard.PressAsync("Enter");

        await Expect(page).ToHaveURLAsync(OnSuppliers());
        await Expect(page.Locator("[data-eb-condition]")).ToHaveCountAsync(0);
        Assert.Equal(2, asked.Count);

        var report = await ReportAsync(page);

        Assert.Equal("suppliers", report.GetProperty("root").GetString());
        Assert.Equal(
            0,
            report.GetProperty("filter").GetProperty("items").GetArrayLength()
        );
    }

    [Theory(
        DisplayName = "Reports: changing root asks before discarding only columns, or only a sort"
    )]
    [MemberData(nameof(Browsers))]
    public async Task ChangingRootAsksFirstForColumnsAndSort(string engine)
    {
        var page = await app.OpenAsync(engine, "/Reports");
        var asked = new List<string>();
        var answer = false;

        page.Dialog += async (_, dialog) =>
        {
            asked.Add(dialog.Message);

            if (answer)
                await dialog.AcceptAsync();
            else
                await dialog.DismissAsync();
        };

        async Task AddAsync(string part, string field)
        {
            await page.Locator($"[data-eb-{part}] [data-eb-field]")
                .SelectOptionAsync(field);
            await page.Locator($"[data-eb-{part}] [data-eb-add]").ClickAsync();
        }

        ILocator Items(string part) =>
            page.Locator($"[data-eb-{part}] [data-eb-list] [data-eb-item]");

        // Only a column, and no: still on products, with the column
        await AddAsync("columns", "Name");
        await FocusRootAsync(page, engine, "Suppliers");
        await page.Keyboard.PressAsync("Enter");

        await Expect(Items("columns")).ToHaveCountAsync(1);
        Assert.EndsWith("/Reports", page.Url);
        Assert.Equal(
            ["Your report will be discarded. Report on something else?"],
            asked
        );

        // Only a sort, and yes: on suppliers, with neither
        await Items("columns").Locator("[data-eb-remove]").ClickAsync();
        await AddAsync("sort", "Price");
        answer = true;
        await FocusRootAsync(page, engine, "Suppliers");
        await page.Keyboard.PressAsync("Enter");

        await Expect(page).ToHaveURLAsync(OnSuppliers());
        Assert.Equal(2, asked.Count);

        var report = await ReportAsync(page);

        Assert.Equal("suppliers", report.GetProperty("root").GetString());
        Assert.Equal(0, report.GetProperty("columns").GetArrayLength());
        Assert.Equal(0, report.GetProperty("sort").GetArrayLength());
        Assert.Empty(await page.ProblemsAsync());
    }

    [Theory(
        DisplayName = "Reports: a report on the chosen root is posted, run and shown again"
    )]
    [MemberData(nameof(Browsers))]
    public async Task RunsAReport(string engine)
    {
        var page = await app.OpenAsync(engine, "/Reports?root=suppliers");
        var builder = new Builder(page);
        var country = app
            .Catalog.First(p => p.Supplier != null)
            .Supplier!.Country;

        await Builder.FillAsync(
            await builder.AddConditionAsync(),
            "Country",
            "Equals",
            country
        );

        // A report shows at least one column
        await page.Locator("[data-eb-columns] [data-eb-field]")
            .SelectOptionAsync("Name");
        await page.Locator("[data-eb-columns] [data-eb-add]").ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Run" })
            .ClickAsync();

        await Expect(page.Locator("[data-eb-report-results]"))
            .ToBeVisibleAsync();

        var expected = app
            .Catalog.Select(p => p.Supplier)
            .OfType<ExpressionBuilder.Web.Sample.Models.Supplier>()
            .Where(s => s.Country == country)
            .Select(s => s.Name)
            .Distinct()
            .Order()
            .ToList();
        var shown = (
            await page.Locator("tbody tr td:first-child").AllInnerTextsAsync()
        )
            .Order()
            .ToList();

        Assert.Equal(expected, shown);
        await Expect(Root(page, "Suppliers"))
            .ToHaveAttributeAsync("aria-current", "page");
        await Expect(page.Locator("[data-eb-condition]")).ToHaveCountAsync(1);
        Assert.Empty(await page.ProblemsAsync());
    }
}
