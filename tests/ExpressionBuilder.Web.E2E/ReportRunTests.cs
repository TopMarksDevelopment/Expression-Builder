namespace ExpressionBuilder.Web.E2E;

using System.Text;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

/// <summary>
/// Running a report in a browser (slice d): the results table and its pager, and the download, over the sample's
/// orders in SQLite (106 that Sam may see). The pager and the download are plain submit buttons: nothing about them
/// needs the script.
/// </summary>
[Collection(SampleAppCollection.Name)]
public class ReportRunTests(SampleApp app)
{
    public static TheoryData<string> Browsers => SampleAppCollection.Browsers;

    /// <summary>Adds columns with the column picker, as a person does with the mouse.</summary>
    static async Task AddColumnsAsync(IPage page, params string[] fields)
    {
        foreach (var field in fields)
        {
            await page.Locator("[data-eb-columns] [data-eb-field]")
                .SelectOptionAsync(field);
            await page.Locator("[data-eb-columns] [data-eb-add]").ClickAsync();
        }
    }

    static ILocator Summary(IPage page) => page.Locator(".eb-report-summary");

    [Theory(
        DisplayName = "Reports: run a report, page through it, and the results keep the columns chosen"
    )]
    [MemberData(nameof(Browsers))]
    public async Task RunAndPage(string engine)
    {
        var page = await app.OpenAsync(engine, "/Reports?root=orders");

        await AddColumnsAsync(page, "Reference", "Status");
        await page.GetByRole(AriaRole.Button, new() { Name = "Run" })
            .ClickAsync();

        await Expect(Summary(page)).ToHaveTextAsync("Rows 1 to 50 of 106");
        await Expect(page.Locator(".eb-report-table thead th"))
            .ToHaveTextAsync(["Reference", "Status"]);
        await Expect(page.Locator(".eb-report-table tbody tr"))
            .ToHaveCountAsync(50);

        await page.GetByRole(AriaRole.Button, new() { Name = "Next page" })
            .ClickAsync();

        await Expect(Summary(page)).ToHaveTextAsync("Rows 51 to 100 of 106");
        await Expect(
                page.Locator("[data-eb-columns] [data-eb-list] [data-eb-label]")
            )
            .ToHaveTextAsync(["Reference", "Status"]);

        await page.GetByRole(AriaRole.Button, new() { Name = "Next page" })
            .ClickAsync();

        await Expect(Summary(page)).ToHaveTextAsync("Rows 101 to 106 of 106");
        await Expect(
                page.GetByRole(AriaRole.Button, new() { Name = "Next page" })
            )
            .ToHaveCountAsync(0);

        // Pressing Enter in a field submits with the form's first submit button: Run, never the pager
        Assert.Equal(
            "Run",
            await page.Locator("[data-eb-report-input]")
                .EvaluateAsync<string>(
                    "i => i.form.querySelector('button[type=submit], input[type=submit]').textContent.trim()"
                )
        );

        Assert.Empty(await page.ProblemsAsync());
    }

    [Theory(
        DisplayName = "Reports: download the CSV, and it is the report's every row, in its order, with its columns"
    )]
    [MemberData(nameof(Browsers))]
    public async Task Download(string engine)
    {
        var page = await app.OpenAsync(engine, "/Reports?root=orders");

        await AddColumnsAsync(page, "Reference", "Notes");
        await page.Locator("[data-eb-sort] [data-eb-field]")
            .SelectOptionAsync("Reference");
        await page.Locator("[data-eb-sort] [data-eb-add]").ClickAsync();
        await page.Locator("[data-eb-sort] [data-eb-direction]")
            .SelectOptionAsync("Desc");

        var download = await page.RunAndWaitForDownloadAsync(() =>
            page.GetByRole(AriaRole.Button, new() { Name = "Download CSV" })
                .ClickAsync()
        );
        var path = await download.PathAsync();
        var bytes = await File.ReadAllBytesAsync(path!);
        var lines = Encoding.UTF8.GetString(bytes).Split("\r\n");

        Assert.Matches(
            @"^orders-\d{4}-\d{2}-\d{2}\.csv$",
            download.SuggestedFilename
        );
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("﻿Reference,Notes", lines[0]);

        // 106 rows and the empty end of the last line; the highest reference first
        Assert.Equal(108, lines.Length);
        Assert.Equal(
            "SO-1110,\"'=HYPERLINK(\"\"http://example.com\"\")\"",
            lines[1]
        );
        Assert.StartsWith("SO-1001,", lines[^2]);

        // The page stays as it was: a download is not a run
        await Expect(page.Locator("[data-eb-report-results]"))
            .ToHaveCountAsync(0);
        Assert.Empty(await page.ProblemsAsync());
    }
}
