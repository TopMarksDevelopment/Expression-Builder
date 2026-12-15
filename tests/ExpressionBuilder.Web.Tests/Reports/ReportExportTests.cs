namespace ExpressionBuilder.Web.Tests.Reports;

using System.ComponentModel.DataAnnotations;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TopMarksDevelopment.ExpressionBuilder.Web;
using static ExpressionBuilder.Web.Tests.Reports.ReportSetup;

/// <summary>
/// A report's download (slice d): the CSV file, byte for byte; the limit on its rows, checked before anything is sent;
/// its time limit; and that it streams.
/// </summary>
[Collection("Operation catalog")]
public class ReportExportTests
{
    public class Line
    {
        public int Id { get; set; }

        public string? Text { get; set; }

        [Display(Name = "=Total")]
        public decimal Amount { get; set; }

        public double Ratio { get; set; }

        [DataType(DataType.Date)]
        public DateTime Day { get; set; }

        public DateTime At { get; set; }

        public TimeOnly Opens { get; set; }

        public bool? Flag { get; set; }

        public Grade Grade { get; set; }

        public Guid Reference { get; set; }
    }

    public enum Grade
    {
        Low,

        [Display(Name = "High, \"top\"")]
        High,

        [Display(Name = "-Lowest")]
        Lowest,
    }

    static readonly string[] Texts =
    [
        "plain",
        "comma, inside",
        "a \"quote\" inside",
        "line\nbreak",
        "carriage\r\nreturn",
        "Zoë – 東京 🚲",
        "=SUM(A1:A2)",
        "+44 1234",
        "-1",
        "@cmd",
        "\tstarts with a tab",
        "\rstarts with a carriage return",
        "=HYPERLINK(\"http://example.com\", \"click, here\")",
        "",
    ];

    static List<Line> Lines() =>
        [
            .. Texts.Select(
                (text, i) =>
                    new Line
                    {
                        Id = i + 1,
                        Text = text,
                        Amount = i % 2 == 0 ? 1234.5m + i : -5m - i,
                        Ratio = i * 0.1,
                        Day = new DateTime(2026, 12, 10).AddDays(i),
                        At = new DateTime(2026, 12, 10, 9, 5, 3)
                            .AddMinutes(i)
                            .AddTicks(i == 1 ? 1_234_500 : 0),
                        Opens = new TimeOnly(8, 30),
                        Flag = (i % 3) switch
                        {
                            0 => true,
                            1 => false,
                            _ => null,
                        },
                        Grade = (Grade)(i % 3),
                        Reference = new Guid(i, 0, 0, new byte[8]),
                    }
            ),
            new Line { Id = Texts.Length + 1 },
        ];

    static IServiceProvider Services(
        IEnumerable<Line> lines,
        Action<ReportBuilderOptions>? also = null
    ) =>
        new ServiceCollection()
            .AddReportBuilder(reports =>
            {
                reports
                    .AddRoot<Line>("lines", "Lines")
                    .Source(_ => lines.AsQueryable())
                    .UniqueKey(l => l.Id);
                also?.Invoke(reports);
            })
            .BuildServiceProvider();

    static readonly string[] AllColumns =
    [
        "Id",
        "Text",
        "Amount",
        "Ratio",
        "Day",
        "At",
        "Opens",
        "Flag",
        "Grade",
        "Reference",
    ];

    static ReportQuery Compose(
        IServiceProvider services,
        params string[] columns
    )
    {
        var result = new ReportBuilderModel
        {
            Json = ReportRunTests.Definition(
                "lines",
                columns.Length == 0 ? AllColumns : columns
            ),
        }.Build(services.As());

        Assert.True(result.Succeeded, string.Join("; ", result.Errors));

        return result.Plan!.Compose();
    }

    /// <summary>Runs the download as an action would: the response, and what stopped it, if anything did.</summary>
    static async Task<(
        HttpContext Http,
        byte[] Body,
        bool Aborted,
        Exception? Error
    )> Download(
        ReportQuery query,
        IAsyncEnumerable<object?[]>? rows = null,
        CancellationToken aborted = default
    )
    {
        var http = new DefaultHttpContext();
        var body = new MemoryStream();
        var lifetime = new AbortRecorder { RequestAborted = aborted };

        http.Features.Set<IHttpResponseFeature>(new StartedResponse(body));
        http.Features.Set<IHttpRequestLifetimeFeature>(lifetime);
        http.Response.Body = body;

        try
        {
            await query
                .Csv(rows ?? query.Export.ToAsyncEnumerable())
                .ExecuteResultAsync(
                    new ActionContext(
                        http,
                        new RouteData(),
                        new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()
                    )
                );

            return (http, body.ToArray(), lifetime.Aborted, null);
        }
        catch (Exception error)
        {
            return (http, body.ToArray(), lifetime.Aborted, error);
        }
    }

    /// <summary>
    /// The golden file in the source tree, found from the test's output folder as the other fixtures are (a path from
    /// the compiler is rewritten by a deterministic build, as CI's is).
    /// </summary>
    static string GoldenFile()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (
            directory != null
            && !File.Exists(
                Path.Combine(directory.FullName, "ExpressionBuilder.sln")
            )
        )
            directory = directory.Parent;

        Assert.NotNull(directory);

        return Path.Combine(
            directory.FullName,
            "tests",
            "ExpressionBuilder.Web.Tests",
            "Reports",
            "Golden",
            "lines.csv"
        );
    }

    [Fact(
        DisplayName = "Export: a golden file, with commas, quotes, line breaks, Unicode, a byte order mark and every formula trigger"
    )]
    public async Task GoldenFileMatches()
    {
        var (http, body, _, error) = await Download(Compose(Services(Lines())));
        var golden = await File.ReadAllBytesAsync(GoldenFile());

        // To see what changed: Encoding.UTF8.GetString(body)
        Assert.Null(error);
        Assert.Equal(golden, body);
        Assert.Equal("application/octet-stream", http.Response.ContentType);
        Assert.Equal("nosniff", http.Response.Headers.XContentTypeOptions);
        Assert.Matches(
            @"^attachment; filename\*=UTF-8''lines-\d{4}-\d{2}-\d{2}\.csv; filename=lines-\d{4}-\d{2}-\d{2}\.csv$",
            http.Response.Headers.ContentDisposition.ToString()
        );
    }

    [Fact(
        DisplayName = "Export: the golden file's cells, read back: each formula trigger starts with ' and numbers are written as numbers"
    )]
    public void GoldenFileExplained()
    {
        var text = Encoding.UTF8.GetString(File.ReadAllBytes(GoldenFile()));

        Assert.StartsWith(
            "﻿Id,Text,'=Total,Ratio,Day,At,Opens,Flag,Grade,Reference\r\n",
            text
        );

        foreach (
            var neutralised in new[]
            {
                ",'=SUM(A1:A2),",
                ",'+44 1234,",
                ",'-1,",
                ",'@cmd,",
                ",'\tstarts with a tab,",
                "\"'\rstarts with a carriage return\"",
                "\"'=HYPERLINK(\"\"http://example.com\"\", \"\"click, here\"\")\"",
                ",'-Lowest,",
            }
        )
            Assert.Contains(neutralised, text);

        // A negative number is a number, not a formula; an enum is its label, quoted when it needs to be
        Assert.Contains(",-6,", text);
        Assert.Contains(",\"High, \"\"top\"\"\",", text);
        Assert.Contains(
            ",2026-12-10,2026-12-10T09:05:03,08:30:00,true,Low,",
            text
        );
        Assert.Contains(",2026-12-10T09:06:03.12345,", text);
        Assert.Contains("\"line\nbreak\"", text);
        Assert.Contains("\"carriage\r\nreturn\"", text);
        Assert.Contains("Zoë – 東京 🚲", text);
    }

    [Fact(
        DisplayName = "Export: without a byte order mark when it is turned off"
    )]
    public async Task NoByteOrderMark()
    {
        var (_, body, _, _) = await Download(
            Compose(Services(Lines(), r => r.CsvByteOrderMark = false), "Id")
        );

        Assert.Equal("Id\r\n1\r\n", Encoding.UTF8.GetString(body)[..7]);
    }

    [Fact(
        DisplayName = "Export: the cap refuses before streaming, by the count, and lets a report at the cap through"
    )]
    public void CapRefusesBeforeStreaming()
    {
        var query = Compose(Services(Lines(), r => r.MaxExportRows = 5), "Id");

        Assert.Null(query.CheckExport(5));
        Assert.Equal(
            new FilterBuildError(
                "",
                "There are too many rows to download: a download can have up to 5. Narrow the filter."
            ),
            query.CheckExport(6)
        );
    }

    [Fact(
        DisplayName = "Export: rows that turn up past the cap (added after the count) stop the file and drop the connection, so no file looks complete"
    )]
    public async Task CapIsCheckedAgainWhileStreaming()
    {
        var query = Compose(Services(Lines(), r => r.MaxExportRows = 5), "Id");

        var (_, body, aborted, error) = await Download(query);

        Assert.IsType<InvalidOperationException>(error);
        Assert.True(aborted);
        Assert.StartsWith("\uFEFFId\r\n1\r\n", Encoding.UTF8.GetString(body));
    }

    [Fact(
        DisplayName = "Export: the time limit stops a download that takes longer, and the connection is dropped"
    )]
    public async Task TimeLimitStopsTheDownload()
    {
        var query = Compose(
            Services(Lines(), r =>
                r.ExportTimeLimit = TimeSpan.FromMilliseconds(100)
            ),
            "Id"
        );

        var (_, _, aborted, error) = await Download(query, Slow());

        Assert.IsAssignableFrom<OperationCanceledException>(error);
        Assert.True(aborted);

        static async IAsyncEnumerable<object?[]> Slow(
            [EnumeratorCancellation] CancellationToken token = default
        )
        {
            for (var i = 0; ; i++)
            {
                await Task.Delay(20, token);

                yield return [i];
            }
        }
    }

    [Fact(DisplayName = "Export: a request that is aborted stops the download")]
    public async Task RequestAbortedStopsTheDownload()
    {
        using var aborted = new CancellationTokenSource();
        var query = Compose(Services(Lines()), "Id");

        aborted.Cancel();

        var (_, _, _, error) = await Download(
            query,
            query.Export.ToAsyncEnumerable(),
            aborted.Token
        );

        Assert.IsAssignableFrom<OperationCanceledException>(error);
    }

    [Fact(
        DisplayName = "Export: it streams; what is written reaches the response as it goes, so memory does not grow with the rows"
    )]
    public async Task Streams()
    {
        const int rows = 200_000;
        var counting = new CountingStream();
        var query = Compose(
            Services(Lines(), r => r.MaxExportRows = rows),
            "Id",
            "Text"
        );
        var behind = new List<long>();

        async IAsyncEnumerable<object?[]> Many()
        {
            long expected = 0;

            for (var i = 0; i < rows; i++)
            {
                var row = new object?[] { i, "some text in every row" };

                // How far the response is behind what was handed over: at most the writer's buffer
                if (i % 10_000 == 0)
                    behind.Add(expected - counting.Written);

                expected += $"{i},some text in every row\r\n".Length;

                yield return row;
            }

            await Task.CompletedTask;
        }

        var written = await ReportCsvResult.Write(
            query.Plan,
            Many(),
            counting,
            0,
            CancellationToken.None
        );

        Assert.Equal(rows, written);
        Assert.True(counting.Written > rows * 25L);

        // The buffer is 16K characters: nothing like the 6 MB of the file is ever held back
        Assert.All(behind, b => Assert.InRange(b, 0, 64 * 1024));
    }

    /// <summary>Counts what is written to it, and keeps none of it.</summary>
    sealed class CountingStream : Stream
    {
        public long Written { get; private set; }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => Written;

        public override long Position
        {
            get => Written;
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) =>
            throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            Written += count;

        public override ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            Written += buffer.Length;

            return ValueTask.CompletedTask;
        }
    }

    /// <summary>A response that counts as started once anything is written, as a server's does.</summary>
    sealed class StartedResponse(MemoryStream body) : HttpResponseFeature
    {
        public override bool HasStarted => body.Length > 0;
    }

    sealed class AbortRecorder : IHttpRequestLifetimeFeature
    {
        public bool Aborted { get; private set; }

        public CancellationToken RequestAborted { get; set; }

        public void Abort() => Aborted = true;
    }
}
