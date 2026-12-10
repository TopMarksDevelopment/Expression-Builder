namespace ExpressionBuilder.Web.Tests.Reports;

using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using TopMarksDevelopment.ExpressionBuilder.Web;
using static ExpressionBuilder.Web.Tests.TestData;

/// <summary>
/// The sample's Reports page running reports over EF Core and SQLite (slice d): a tenant's scope, a soft delete that is
/// the database's own query filter, a column only Finance may see, and an order whose customer is another tenant's.
/// The sample seeds 120 orders: 110 in tenant 1, of which 4 (every 25th) are deleted, so Sam sees 106.
/// </summary>
[Collection("Operation catalog")]
public partial class ReportSampleTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    const int Visible = 106;

    static readonly string[] Deleted =
    [
        "SO-1025",
        "SO-1050",
        "SO-1075",
        "SO-1100",
    ];

    [GeneratedRegex(
        "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\""
    )]
    private static partial Regex Token();

    /// <summary>A client that sends the cookie of one of the sample's people, and the cookies the page gives it.</summary>
    sealed class Visitor(WebApplicationFactory<Program> app, string who = "sam")
    {
        readonly HttpClient _client = app.CreateClient(
            new WebApplicationFactoryClientOptions { HandleCookies = false }
        );

        /// <summary>Posts a report to the page (or to a handler), with the anti-forgery token, as the form does.</summary>
        public async Task<HttpResponseMessage> Post(
            string json,
            int? page = null,
            string handler = "",
            bool token = true
        )
        {
            var cookies = new List<string> { $"sample-user={who}" };
            var form = new Dictionary<string, string>
            {
                ["Report.Json"] = json,
            };

            if (page != null)
                form["Report.Page"] = page.Value.ToString();

            if (token)
            {
                using var get = new HttpRequestMessage(
                    HttpMethod.Get,
                    "/Reports"
                );

                get.Headers.Add("Cookie", cookies[0]);

                var response = await _client.SendAsync(get);

                cookies.AddRange(
                    response.Headers.TryGetValues("Set-Cookie", out var set)
                        ? set.Select(c => c.Split(';')[0])
                        : []
                );
                form["__RequestVerificationToken"] = WebUtility.HtmlDecode(
                    Token()
                        .Match(await response.Content.ReadAsStringAsync())
                        .Groups[1]
                        .Value
                );
            }

            using var post = new HttpRequestMessage(
                HttpMethod.Post,
                "/Reports" + handler
            )
            {
                Content = new FormUrlEncodedContent(form),
            };

            post.Headers.Add("Cookie", string.Join("; ", cookies));

            return await _client.SendAsync(post);
        }
    }

    static async Task<string> Html(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith(
            "text/html",
            response.Content.Headers.ContentType?.MediaType
        );

        return await response.Content.ReadAsStringAsync();
    }

    static List<List<string>> Cells(string html)
    {
        var body = Regex.Match(
            html,
            "<tbody>(.*?)</tbody>",
            RegexOptions.Singleline
        );

        return
        [
            .. Regex
                .Matches(
                    body.Groups[1].Value,
                    "<tr>(.*?)</tr>",
                    RegexOptions.Singleline
                )
                .Select(row =>
                    Regex
                        .Matches(row.Groups[1].Value, "<td[^>]*>([^<]*)</td>")
                        .Select(c => WebUtility.HtmlDecode(c.Groups[1].Value))
                        .ToList()
                ),
        ];
    }

    static string Summary(string html) =>
        WebUtility.HtmlDecode(
            Regex
                .Match(
                    html,
                    "<p class=\"eb-report-summary\" role=\"status\">\\s*([^<]*?)\\s*</p>"
                )
                .Groups[1]
                .Value
        );

    static string Orders(params object[] items) =>
        ReportRunTests.Definition(
            "orders",
            ["Reference", "Customer.Name", "Status", "Notes"],
            ["Reference"],
            items
        );

    [Fact(
        DisplayName = "Sample: a report over the database shows a page of the tenant's orders that are not deleted, with the total and a pager"
    )]
    public async Task RunsOverTheDatabase()
    {
        var client = new Visitor(factory);
        var first = await Html(await client.Post(Orders()));
        var second = await Html(await client.Post(Orders(), page: 2));
        var third = await Html(await client.Post(Orders(), page: 3));

        Assert.Equal($"Rows 1 to 50 of {Visible}", Summary(first));
        Assert.Equal($"Rows 51 to 100 of {Visible}", Summary(second));
        Assert.Equal($"Rows 101 to {Visible} of {Visible}", Summary(third));
        Assert.Equal(50, Cells(first).Count);
        Assert.Equal("SO-1001", Cells(first)[0][0]);

        // The pager posts the form again with a page number, and only offers the pages there are
        Assert.Matches(
            "<button[^>]*name=\"Report.Page\" value=\"2\"[^>]*>Next page</button>",
            first
        );
        Assert.DoesNotContain(">Previous page<", first);
        Assert.Matches(
            "name=\"Report.Page\" value=\"1\"[^>]*>Previous page<",
            second
        );
        Assert.DoesNotContain(">Next page<", third);

        var rows = new[] { first, second, third }.SelectMany(Cells).ToList();
        var references = rows.Select(r => r[0]).ToList();

        Assert.Equal(Visible, references.Distinct().Count());
        Assert.Empty(references.Intersect(Deleted));
        Assert.DoesNotContain(references, r => int.Parse(r[3..]) > 1110);

        // An enum is its label
        Assert.Contains(rows, r => r[2] == "Cancelled by the customer");
    }

    [Fact(
        DisplayName = "Sample: a filter true for every row can't widen the tenant's scope, for the page, the count or the download"
    )]
    public async Task ScopeCannotBeWidened()
    {
        var json = Orders(
            Cond("Reference", "StartsWith", ["SO"], connector: "Or"),
            Cond("Reference", "IsNotNull")
        );
        var client = new Visitor(factory);

        Assert.Equal(
            $"Rows 1 to 50 of {Visible}",
            Summary(await Html(await client.Post(json)))
        );

        var csv = await (
            await client.Post(json, handler: "?handler=Csv")
        ).Content.ReadAsStringAsync();

        // The headings, then a line for each order (a note can have a line break inside its quotes, these do not)
        Assert.Equal(
            Visible + 1,
            csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length
        );
        Assert.DoesNotContain(Deleted, csv.Contains);
    }

    [Fact(
        DisplayName = "Sample: an order whose customer is another tenant's shows no customer: the database's query filter on customers keeps it out"
    )]
    public async Task RelatedRowsFromAnotherTenant()
    {
        var client = new Visitor(factory);
        var json = Orders(Cond("Reference", "Equal", ["SO-1002"]));
        var row = Assert.Single(Cells(await Html(await client.Post(json))));

        Assert.Equal(["SO-1002", "", "Shipped", ""], row);

        var csv = await (
            await client.Post(Orders(), handler: "?handler=Csv")
        ).Content.ReadAsStringAsync();

        Assert.DoesNotContain("Other Tenant", csv);
        Assert.Contains("\r\nSO-1002,,Shipped,\r\n", csv);
    }

    [Fact(
        DisplayName = "Sample: a customer's credit limit is refused to Sam as if it did not exist, and shown to Finance"
    )]
    public async Task FinanceOnlyColumn()
    {
        var json = ReportRunTests.Definition(
            "customers",
            ["Name", "CreditLimit"],
            ["Name"]
        );
        var sam = await Html(await new Visitor(factory, "sam").Post(json));
        var fran = await Html(await new Visitor(factory, "fran").Post(json));

        Assert.Contains(
            "&quot;CreditLimit&quot; is not a property that can be shown.",
            sam
        );
        Assert.DoesNotContain("data-eb-report-results", sam);

        // Six customers in Fran's tenant; the other tenant's is not one of them
        Assert.Equal("Rows 1 to 6 of 6", Summary(fran));
        Assert.Equal("Ashworth Cycles", Cells(fran)[0][0]);
        Assert.Equal(1000m.ToString(), Cells(fran)[0][1]);
        Assert.DoesNotContain(Cells(fran), r => r[0] == "Other Tenant Ltd");
    }

    [Fact(
        DisplayName = "Sample: a download is a CSV file named after the root, with a byte order mark and formulas neutralised"
    )]
    public async Task DownloadsACsvFile()
    {
        var response = await new Visitor(factory).Post(
            Orders(),
            handler: "?handler=Csv"
        );
        var bytes = await response.Content.ReadAsByteArrayAsync();
        var text = Encoding.UTF8.GetString(bytes);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // A type a browser downloads rather than shows: WebKit shows any text/* in the page, attachment or not
        Assert.Equal(
            "application/octet-stream",
            response.Content.Headers.ContentType?.MediaType
        );
        Assert.Equal(
            "attachment",
            response.Content.Headers.ContentDisposition?.DispositionType
        );
        Assert.Matches(
            @"^orders-\d{4}-\d{2}-\d{2}\.csv$",
            response.Content.Headers.ContentDisposition?.FileName
        );
        Assert.Equal(
            ["nosniff"],
            response.Headers.GetValues("X-Content-Type-Options")
        );
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.StartsWith(
            "﻿Reference,Customer › Name,Status,Notes\r\nSO-1001,",
            text
        );
        Assert.Contains(
            ",\"'=HYPERLINK(\"\"http://example.com\"\")\"\r\n",
            text
        );
        Assert.DoesNotContain(",=HYPERLINK", text);
    }

    [Fact(
        DisplayName = "Sample: a download with more rows than the limit is refused before anything is sent, with a message on the page"
    )]
    public async Task DownloadOverTheCapIsRefused()
    {
        var app = factory.WithWebHostBuilder(_ => { });

        app.Services.GetRequiredService<ReportBuilderOptions>().MaxExportRows =
            100;

        var html = await Html(
            await new Visitor(app).Post(Orders(), handler: "?handler=Csv")
        );

        Assert.Contains(
            "There are too many rows to download: a download can have up to 100. Narrow the filter.",
            html
        );
    }

    [Fact(
        DisplayName = "Sample: text that looks like markup is shown as text in the table"
    )]
    public async Task MarkupInACellIsText()
    {
        var html = await Html(
            await new Visitor(factory).Post(
                Orders(Cond("Reference", "Equal", ["SO-1007"]))
            )
        );

        Assert.Contains("&lt;script&gt;alert(", html);
        Assert.DoesNotContain("<script>alert(", html);
        Assert.Equal(
            "<script>alert('A note is text, not markup')</script>",
            Assert.Single(Cells(html))[3]
        );
    }

    [Theory(
        DisplayName = "Sample: running and downloading need the anti-forgery token, as the filter builder's posts do"
    )]
    [InlineData("")]
    [InlineData("?handler=Csv")]
    public async Task NeedsTheAntiForgeryToken(string handler) =>
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (
                await new Visitor(factory).Post(
                    Orders(),
                    handler: handler,
                    token: false
                )
            ).StatusCode
        );
}
