namespace ExpressionBuilder.Web.Tests.Reports;

using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using ExpressionBuilder.Web.Sample.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// The sample's Reports page over HTTP: <c>&lt;report-builder&gt;</c> as a visitor meets it, with the sample's own
/// roots, and with the shop's roots and rules for a user given by the request.
/// </summary>
[Collection("Operation catalog")]
public partial class ReportPageTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    const string Roles = "X-Test-Roles";

    /// <summary>The sample, reporting on the shop's roots (<see cref="ReportSetup"/>) for a user with the roles of a header.</summary>
    WebApplicationFactory<Program> Shop() =>
        factory.WithWebHostBuilder(host =>
            host.ConfigureTestServices(services =>
            {
                services.RemoveAll<ReportBuilderOptions>();
                services.AddSingleton<IShopData>(
                    new MemoryData(new Models.Shop())
                );
                services.AddReportBuilder(ReportSetup.Configure);
                services.AddTransient<IStartupFilter, UserFromHeader>();
            })
        );

    sealed class UserFromHeader : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(
            Action<IApplicationBuilder> next
        ) =>
            app =>
            {
                app.Use(
                    (context, then) =>
                    {
                        // Signed in, with a name as the anti-forgery token needs, and the roles of the header
                        context.User = new(
                            new ClaimsIdentity(
                                ReportSetup
                                    .User(
                                        context
                                            .Request.Headers[Roles]
                                            .ToString()
                                            .Split(
                                                ',',
                                                StringSplitOptions.RemoveEmptyEntries
                                            )
                                    )
                                    .Claims.Append(
                                        new Claim(ClaimTypes.Name, "tester")
                                    ),
                                "Test"
                            )
                        );

                        return then();
                    }
                );
                next(app);
            };
    }

    static async Task<string> Get(
        HttpClient client,
        string url,
        params string[] roles
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        request.Headers.Add(Roles, string.Join(",", roles));

        var response = await client.SendAsync(request);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync()
        );

        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>The links of the picker: key, label and whether it is the current one.</summary>
    static List<(string Key, string Label, bool Current)> Picker(string html) =>
        [
            .. PickerLink()
                .Matches(html)
                .Select(m =>
                    (
                        m.Groups["key"].Value,
                        m.Groups["label"].Value,
                        m.Groups["current"].Success
                    )
                ),
        ];

    /// <summary>The page with what differs on every request (ids made up for it, the anti-forgery token) taken out.</summary>
    static string Stable(string html) => Unstable().Replace(html, "");

    [GeneratedRegex(
        "<a class=\"eb-report-root\" href=\"\\?root=(?<key>[^\"]+)\"(?<current> aria-current=\"page\")? data-eb-report-link>(?<label>[^<]+)</a>"
    )]
    private static partial Regex PickerLink();

    [GeneratedRegex("eb-[0-9a-f]{8}|name=\"__RequestVerificationToken\"[^>]*")]
    private static partial Regex Unstable();

    [GeneratedRegex(
        "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\""
    )]
    private static partial Regex Token();

    [GeneratedRegex(
        "<script type=\"application/json\" data-eb-schema>(.*?)</script>",
        RegexOptions.Singleline
    )]
    private static partial Regex Schema();

    #region The sample's roots

    [Fact(
        DisplayName = "Reports page: lists the sample's classes, the first chosen, with the scripts and its filter"
    )]
    public async Task ShowsTheSamplesRoots()
    {
        var html = await factory.CreateClient().GetStringAsync("/Reports");

        Assert.Equal(
            [
                ("products", "Products", true),
                ("suppliers", "Suppliers", false),
                ("orders", "Orders", false),
                ("customers", "Customers", false),
            ],
            Picker(html)
        );
        Assert.Contains(
            "<nav class=\"eb-report-picker\" aria-label=\"Report on\">",
            html
        );
        Assert.Contains("js/filter-builder.js?v=", html);
        Assert.Contains("js/report-builder.js?v=", html);
        Assert.Contains("\"Price\"", Schema().Match(html).Groups[1].Value);
        Assert.Contains(
            "name=\"Report.Json\" data-eb-report-input data-eb-report-root=\"products\"",
            html
        );
        Assert.Contains(
            "<input type=\"hidden\" name=\"\" data-eb-input />",
            html
        );
    }

    [Fact(DisplayName = "Reports page: ?root= shows that class's filter")]
    public async Task ChoosesARoot()
    {
        var html = await factory
            .CreateClient()
            .GetStringAsync("/Reports?root=suppliers");
        var schema = Schema().Match(html).Groups[1].Value;

        Assert.Equal(
            [
                ("products", "Products", false),
                ("suppliers", "Suppliers", true),
                ("orders", "Orders", false),
                ("customers", "Customers", false),
            ],
            Picker(html)
        );
        Assert.Contains("\"Country\"", schema);
        Assert.DoesNotContain("\"Price\"", schema);
    }

    [Fact(DisplayName = "Reports page: the report script is served")]
    public async Task ServesTheScript()
    {
        var response = await factory
            .CreateClient()
            .GetAsync(
                "/_content/TopMarksDevelopment.ExpressionBuilder.Web/js/report-builder.js"
            );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            "javascript",
            response.Content.Headers.ContentType?.MediaType
        );
        Assert.Contains(
            "data-eb-report-builder",
            await response.Content.ReadAsStringAsync()
        );
    }

    [Fact(
        DisplayName = "Reports page: a posted report runs on its root and the page stays on it, with its filter"
    )]
    public async Task RunsAPostedReport()
    {
        var client = factory.CreateClient();
        var page = await client.GetStringAsync("/Reports");
        var catalog = factory
            .Services.GetRequiredService<ProductCatalog>()
            .Products;
        var country = catalog.First(p => p.Supplier != null).Supplier!.Country;
        var report = ReportSetup.Serialize(
            new
            {
                version = 2,
                root = "suppliers",
                filter = new
                {
                    type = "group",
                    connector = "And",
                    items = new[]
                    {
                        new
                        {
                            type = "condition",
                            field = "Country",
                            operation = "Equal",
                            values = new[] { country },
                        },
                    },
                },
                columns = new[]
                {
                    new { field = "Name" },
                    new { field = "Country" },
                },
            }
        );

        var response = await client.PostAsync(
            "/Reports",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Report.Json"] = report,
                    ["__RequestVerificationToken"] = WebUtility.HtmlDecode(
                        Token().Match(page).Groups[1].Value
                    ),
                }
            )
        );
        var html = await response.Content.ReadAsStringAsync();
        var expected = catalog
            .Select(p => p.Supplier)
            .OfType<Supplier>()
            .Where(s => s.Country == country)
            .Select(s => s.Name)
            .Distinct()
            .Order()
            .ToList();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            [
                ("products", "Products", false),
                ("suppliers", "Suppliers", true),
                ("orders", "Orders", false),
                ("customers", "Customers", false),
            ],
            Picker(html)
        );
        Assert.Contains($"&quot;values&quot;:[&quot;{country}&quot;]", html);
        Assert.All(Cells(html), r => Assert.Equal(country, r[1]));
        Assert.Equal(expected, Cells(html).Select(r => r[0]).Order());
        Assert.NotEmpty(expected);
    }

    /// <summary>The headings of the results table.</summary>
    static List<string> Headings(string html) =>
        [
            .. Regex
                .Matches(html, "<th scope=\"col\"[^>]*>([^<]*)</th>")
                .Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)),
        ];

    /// <summary>The cells of the results table, row by row, as text.</summary>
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

    /// <summary>Posts a report from the page, with its anti-forgery token, and gives back the page that comes back.</summary>
    static async Task<string> PostReport(HttpClient client, string report)
    {
        var page = await client.GetStringAsync("/Reports");
        var response = await client.PostAsync(
            "/Reports",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Report.Json"] = report,
                    ["__RequestVerificationToken"] = WebUtility.HtmlDecode(
                        Token().Match(page).Groups[1].Value
                    ),
                }
            )
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadAsStringAsync();
    }

    [Fact(
        DisplayName = "Reports page: the columns and the sort are there to choose, with their limits and templates"
    )]
    public async Task ShowsColumnsAndSort()
    {
        var html = await factory.CreateClient().GetStringAsync("/Reports");

        Assert.Matches(
            "<fieldset class=\"[^\"]*\" data-eb-columns data-eb-max=\"25\"",
            html
        );
        Assert.Matches(
            "<fieldset class=\"[^\"]*\" data-eb-sort data-eb-max=\"3\"",
            html
        );
        Assert.Contains(
            "<legend class=\"eb-report-part-title\">Columns</legend>",
            html
        );
        Assert.Contains("aria-label=\"Column to add\"", html);
        Assert.Contains("aria-label=\"Sort by\"", html);
        Assert.Contains("data-eb-move-up=\"Move {0} up\"", html);
        Assert.Contains("<template data-eb-template=\"column\">", html);
        Assert.Contains("<template data-eb-template=\"sort\">", html);
        Assert.Contains("A report can show up to 25 columns.", html);
        Assert.Contains("role=\"status\" data-eb-report-status", html);
    }

    [Fact(
        DisplayName = "Reports page: a posted report shows its chosen columns, in order, sorted, and keeps them for the script"
    )]
    public async Task RunsWithColumnsAndSort()
    {
        var catalog = factory
            .Services.GetRequiredService<ProductCatalog>()
            .Products;
        var report = ReportSetup.Shown(
            "suppliers",
            ["Country", "Name"],
            ("Country", "Asc"),
            ("Name", "Desc")
        );

        var html = await PostReport(factory.CreateClient(), report);
        var expected = catalog
            .Select(p => p.Supplier)
            .OfType<Supplier>()
            .DistinctBy(s => s.Name)
            .OrderBy(s => s.Country)
            .ThenByDescending(s => s.Name)
            .Select(s => s.Name)
            .ToList();

        Assert.Equal(["Country", "Name"], Headings(html));
        Assert.Equal(expected, Cells(html).Select(r => r[1]));
        Assert.NotEmpty(expected);

        // The report is given back to the script, to show its columns and sort again
        Assert.Contains(
            $"value=\"{WebUtility.HtmlEncode(report)}\" data-eb-report-input",
            html
        );
    }

    [Fact(
        DisplayName = "Reports page: markup posted as a column or sort is refused and shown as text, never as markup"
    )]
    public async Task PostedMarkupIsEncoded()
    {
        const string Markup = "</script><script>alert(1)</script>";

        var html = await PostReport(
            factory.CreateClient(),
            ReportSetup.Shown("suppliers", [Markup], (Markup, "Asc"))
        );

        Assert.DoesNotContain("<script>alert(1)", html);
        Assert.Contains(
            "is not a property that can be shown.",
            WebUtility.HtmlDecode(html)
        );
        Assert.Contains(
            "is not a property that can be sorted by.",
            WebUtility.HtmlDecode(html)
        );
        Assert.DoesNotContain("data-eb-report-results", html);
    }

    #endregion

    #region Roots for a user

    [Theory(
        DisplayName = "Reports page: a user sees only the roots they may use"
    )]
    [InlineData("", "accounts")]
    [InlineData("Sales", "accounts,orders")]
    [InlineData("HR", "accounts,employers")]
    [InlineData("Sales,HR", "accounts,orders,employers")]
    public async Task OnlyAllowedRoots(string roles, string expected)
    {
        var html = await Get(
            Shop().CreateClient(),
            "/Reports",
            roles.Split(',', StringSplitOptions.RemoveEmptyEntries)
        );

        Assert.Equal(expected.Split(','), Picker(html).Select(l => l.Key));
        Assert.Equal("accounts", Picker(html).Single(l => l.Current).Key);
    }

    [Theory(
        DisplayName = "Reports page: an unknown and a disallowed ?root= give the same page, on the first root"
    )]
    [InlineData("orders")]
    [InlineData("employers")]
    [InlineData("ORDERS")]
    [InlineData("%3Cscript%3E")]
    public async Task UnknownAndDisallowedLookAlike(string requested)
    {
        var client = Shop().CreateClient();
        var unknown = await Get(client, "/Reports?root=does-not-exist");
        var html = await Get(client, "/Reports?root=" + requested);
        var first = await Get(client, "/Reports");

        Assert.Equal(Stable(unknown), Stable(html));
        Assert.Equal(Stable(first), Stable(html));
        Assert.Equal("accounts", Picker(html).Single(l => l.Current).Key);
    }

    [Fact(
        DisplayName = "Reports page: the filter offers what the user may see, and nothing else"
    )]
    public async Task TheFilterIsTheUsers()
    {
        var client = Shop().CreateClient();
        var everyone = Schema()
            .Match(await Get(client, "/Reports?root=accounts"))
            .Groups[1]
            .Value;
        var finance = Schema()
            .Match(
                await Get(client, "/Reports?root=accounts", ReportSetup.Finance)
            )
            .Groups[1]
            .Value;

        Assert.DoesNotContain("\"Balance\"", everyone);
        Assert.Contains("\"Balance\"", finance);
    }

    [Fact(
        DisplayName = "Reports page: a user with no roots is told so, with no filter builder or scripts"
    )]
    public async Task NoRoots()
    {
        var html = await factory
            .WithWebHostBuilder(host =>
                host.ConfigureTestServices(services =>
                {
                    services.RemoveAll<ReportBuilderOptions>();
                    services.AddReportBuilder(r =>
                        r.AddRoot<Product>("products", "Products")
                            .Source(_ =>
                                Enumerable.Empty<Product>().AsQueryable()
                            )
                            .UniqueKey(p => p.Id)
                            .Authorize(_ => false)
                    );
                })
            )
            .CreateClient()
            .GetStringAsync("/Reports");

        Assert.Contains(
            "<p class=\"eb-report-none\">There is nothing you can report on.</p>",
            html
        );
        Assert.DoesNotContain("data-eb-filter-builder", html);
        Assert.DoesNotContain("report-builder.js", html);
    }

    #endregion
}
