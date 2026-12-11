namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

/// <summary>
/// A report's rows as a CSV file, written as they stream from the query: the response, not a buffer, holds them.
/// </summary>
sealed class ReportCsvResult(
    ReportPlan plan,
    IAsyncEnumerable<object?[]> rows,
    long started
) : IActionResult
{
    /// <summary>The file's name: the root's key (never the user's text) and today's date.</summary>
    internal string FileName { get; } =
        $"{plan.Root.Key}-{DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.csv";

    public async Task ExecuteResultAsync(ActionContext context)
    {
        var http = context.HttpContext;
        var response = http.Response;

        // Not text/csv: WebKit shows a text/* response it can display in the page, even when it is an attachment,
        // so the user would see the rows rather than get the file. The file's name says it is CSV, and its byte
        // order mark that it is UTF-8
        response.ContentType = "application/octet-stream";
        response.Headers[HeaderNames.ContentDisposition] =
            new ContentDispositionHeaderValue("attachment")
            {
                FileNameStar = FileName,
                FileName = FileName,
            }.ToString();
        response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(
            http.RequestAborted
        );

        limit.CancelAfter(plan.Options.ExportTimeLimit);

        try
        {
            await Write(plan, rows, response.Body, started, limit.Token);
        }
        catch when (response.HasStarted)
        {
            // Part of a file is out: drop the connection, so the download fails rather than looks complete
            http.Abort();
            throw;
        }
    }

    /// <summary>
    /// Writes the file to <paramref name="output"/>: the byte order mark if wanted, the headings, then each row as it
    /// comes. It stops with an exception, having logged the run, if there are more rows than a download can have or
    /// the token is cancelled.
    /// </summary>
    /// <returns>How many rows were written</returns>
    internal static async Task<long> Write(
        ReportPlan plan,
        IAsyncEnumerable<object?[]> rows,
        Stream output,
        long started,
        CancellationToken token
    )
    {
        var options = plan.Options;
        var written = 0L;
        var completed = false;

        // Kestrel does not allow writes that block, so everything here is asynchronous
        await using var writer = new StreamWriter(
            output,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            bufferSize: 16 * 1024,
            leaveOpen: true
        );
        var line = new StringBuilder();

        try
        {
            if (options.CsvByteOrderMark)
                await writer.WriteAsync('﻿');

            ReportFormatter.CsvHeadings(line, plan.Columns);
            await writer.WriteAsync(line, token);

            await foreach (var row in rows.WithCancellation(token))
            {
                // Checked before streaming (ReportQuery.CheckExport); this is in case rows were added since
                if (++written > options.MaxExportRows)
                    throw new InvalidOperationException(
                        $"The report has more than the {options.MaxExportRows} rows a download can have; it was counted before, so rows were added since."
                    );

                line.Clear();
                ReportFormatter.Csv(line, plan.Columns, row);
                await writer.WriteAsync(line, token);
            }

            await writer.FlushAsync(token);
            completed = true;

            return written;
        }
        finally
        {
            ReportLog.Run(
                ReportLog.For(plan.Context),
                plan,
                "export",
                null,
                Math.Min(written, options.MaxExportRows),
                started,
                completed
            );
        }
    }
}
