namespace ExpressionBuilder.Web.E2E;

using System.Text.Json;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

/// <summary>
/// The report builder's columns and sort in a browser, with the keyboard alone: every control is reached with Tab and
/// named after what it acts on, and focus goes somewhere sensible after every add, move and remove.
/// </summary>
[Collection(SampleAppCollection.Name)]
public class ReportColumnsTests(SampleApp app)
{
    public static TheoryData<string> Browsers => SampleAppCollection.Browsers;

    /// <summary>What a screen reader would call the focused control.</summary>
    static async Task<string> FocusedNameAsync(IPage page) =>
        await page.EvaluateAsync<string>(
            """
            () => {
                const e = document.activeElement;
                return e === document.body ? "(nothing)" : (e.getAttribute("aria-label") || e.textContent || e.tagName).trim();
            }
            """
        );

    /// <summary>Presses Tab (or Shift+Tab) until the focused control has this name.</summary>
    static async Task TabToAsync(
        IPage page,
        string name,
        bool back = false,
        int limit = 80
    )
    {
        for (var i = 0; i < limit; i++)
        {
            await page.Keyboard.PressAsync(back ? "Shift+Tab" : "Tab");

            if (await FocusedNameAsync(page) == name)
                return;
        }

        Assert.Fail(
            $"Tab never reached \"{name}\"; the last stop was \"{await FocusedNameAsync(page)}\""
        );
    }

    static async Task ExpectFocusAsync(IPage page, string name) =>
        Assert.Equal(name, await FocusedNameAsync(page));

    /// <summary>Chooses in the focused closed list by typing the start of an option, as a person does.</summary>
    static async Task TypeAsync(IPage page, string text)
    {
        // A list matches what is typed within about a second as one word: start a new one
        await page.WaitForTimeoutAsync(1100);
        await page.Keyboard.TypeAsync(text);
    }

    static ILocator Labels(IPage page, string part) =>
        page.Locator($"[data-eb-{part}] [data-eb-list] [data-eb-label]");

    static async Task<JsonElement> ReportAsync(IPage page) =>
        JsonDocument
            .Parse(
                await page.Locator("[data-eb-report-input]").InputValueAsync()
            )
            .RootElement;

    static ILocator Status(IPage page) =>
        page.Locator("[data-eb-report-status]");

    [Theory(
        DisplayName = "Reports: columns are added, moved and removed with the keyboard alone, with focus checked after each"
    )]
    [MemberData(nameof(Browsers))]
    public async Task ColumnsWithTheKeyboard(string engine)
    {
        var page = await app.OpenAsync(engine, "/Reports");

        // Add: focus goes back to the list a column is chosen from, for the next one
        await TabToAsync(page, "Column to add");
        await TypeAsync(page, "Name");
        await Expect(page.Locator("[data-eb-columns] [data-eb-field]"))
            .ToHaveValueAsync("Name");
        await TabToAsync(page, "Add column");
        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "columns")).ToHaveTextAsync(["Name"]);
        await ExpectFocusAsync(page, "Column to add");
        await Expect(Status(page)).ToHaveTextAsync("Column Name added.");

        await TypeAsync(page, "Price");
        await page.Keyboard.PressAsync("Tab");
        await ExpectFocusAsync(page, "Add column");
        await page.Keyboard.PressAsync("Space");
        await ExpectFocusAsync(page, "Column to add");

        // A relationship waits for Enter, then the list offers what it leads to
        await TypeAsync(page, "Supplier");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("[data-eb-columns] [data-eb-path]"))
            .ToBeVisibleAsync();
        await ExpectFocusAsync(page, "Column to add");
        await TypeAsync(page, "Country");
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "columns"))
            .ToHaveTextAsync(["Name", "Price", "Supplier › Country"]);
        await ExpectFocusAsync(page, "Column to add");

        // Move: focus stays on the button pressed, or on the other one once the column is at the end
        await TabToAsync(page, "Move Supplier › Country up");
        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "columns"))
            .ToHaveTextAsync(["Name", "Supplier › Country", "Price"]);
        await ExpectFocusAsync(page, "Move Supplier › Country up");
        await Expect(Status(page))
            .ToHaveTextAsync("Supplier › Country is now column 2 of 3.");

        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "columns"))
            .ToHaveTextAsync(["Supplier › Country", "Name", "Price"]);
        await ExpectFocusAsync(page, "Move Supplier › Country down");

        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "columns"))
            .ToHaveTextAsync(["Name", "Supplier › Country", "Price"]);
        await ExpectFocusAsync(page, "Move Supplier › Country down");

        // Remove: focus goes to the column now in its place, else the one before, else the list
        await page.Keyboard.PressAsync("Tab");
        await ExpectFocusAsync(page, "Remove column Supplier › Country");
        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "columns"))
            .ToHaveTextAsync(["Name", "Price"]);
        await ExpectFocusAsync(page, "Remove column Price");
        await Expect(Status(page))
            .ToHaveTextAsync("Column Supplier › Country removed.");

        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "columns")).ToHaveTextAsync(["Name"]);
        await ExpectFocusAsync(page, "Remove column Name");

        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "columns")).ToHaveCountAsync(0);
        await ExpectFocusAsync(page, "Column to add");
        Assert.Equal(
            0,
            (await ReportAsync(page)).GetProperty("columns").GetArrayLength()
        );
        Assert.Empty(await page.ProblemsAsync());
    }

    [Theory(
        DisplayName = "Reports: the sort is added, turned round and removed with the keyboard alone, with focus checked after each"
    )]
    [MemberData(nameof(Browsers))]
    public async Task SortWithTheKeyboard(string engine)
    {
        var page = await app.OpenAsync(engine, "/Reports");

        await TabToAsync(page, "Sort by");
        await TypeAsync(page, "Price");
        await page.Keyboard.PressAsync("Tab");
        await ExpectFocusAsync(page, "Add sort");
        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "sort")).ToHaveTextAsync(["Price"]);
        await ExpectFocusAsync(page, "Sort by");
        await Expect(Status(page)).ToHaveTextAsync("Sorted by Price.");

        await TypeAsync(page, "Name");
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "sort")).ToHaveTextAsync(["Price", "Name"]);
        await ExpectFocusAsync(page, "Sort by");

        // The direction is a list of its own, named after the property
        await TabToAsync(page, "Direction of Price");
        await TypeAsync(page, "Desc");
        await Expect(page.Locator("[data-eb-sort] [data-eb-direction]").First)
            .ToHaveValueAsync("Desc");

        await page.Keyboard.PressAsync("Tab");
        await ExpectFocusAsync(page, "Remove sort by Price");
        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "sort")).ToHaveTextAsync(["Name"]);
        await ExpectFocusAsync(page, "Remove sort by Name");
        await Expect(Status(page))
            .ToHaveTextAsync("No longer sorted by Price.");

        var sort = (await ReportAsync(page)).GetProperty("sort");

        Assert.Equal(1, sort.GetArrayLength());
        Assert.Equal("Name", sort[0].GetProperty("field").GetString());
        Assert.Equal("Asc", sort[0].GetProperty("direction").GetString());

        await page.Keyboard.PressAsync("Enter");

        await Expect(Labels(page, "sort")).ToHaveCountAsync(0);
        await ExpectFocusAsync(page, "Sort by");
        Assert.Empty(await page.ProblemsAsync());
    }

    [Theory(
        DisplayName = "Reports: a report with columns and sort is run, shows them in order, and keeps them"
    )]
    [MemberData(nameof(Browsers))]
    public async Task RunsWithColumnsAndSort(string engine)
    {
        var page = await app.OpenAsync(engine, "/Reports?root=suppliers");

        await TabToAsync(page, "Column to add");
        await TypeAsync(page, "Country");
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Enter");
        await TypeAsync(page, "Name");
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Enter");

        await TabToAsync(page, "Sort by");
        await TypeAsync(page, "Name");
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.PressAsync("Enter");
        await TabToAsync(page, "Direction of Name");
        await TypeAsync(page, "Desc");

        await TabToAsync(page, "Run");
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.Locator("[data-eb-report-results]"))
            .ToBeVisibleAsync();
        await Expect(page.Locator("thead th"))
            .ToHaveTextAsync(["Country", "Name"]);

        var expected = app
            .Catalog.Select(p => p.Supplier)
            .OfType<ExpressionBuilder.Web.Sample.Models.Supplier>()
            .DistinctBy(s => s.Name)
            .Select(s => s.Name)
            .OrderDescending()
            .ToList();

        Assert.Equal(
            expected,
            await page.Locator("tbody tr td:nth-child(2)").AllInnerTextsAsync()
        );

        // The page that comes back shows the same columns and sort, for the next run
        await Expect(Labels(page, "columns"))
            .ToHaveTextAsync(["Country", "Name"]);
        await Expect(Labels(page, "sort")).ToHaveTextAsync(["Name"]);
        await Expect(page.Locator("[data-eb-sort] [data-eb-direction]"))
            .ToHaveValueAsync("Desc");
        Assert.Empty(await page.ProblemsAsync());
    }
}
