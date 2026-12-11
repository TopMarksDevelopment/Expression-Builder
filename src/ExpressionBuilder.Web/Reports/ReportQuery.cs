namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Globalization;
using Microsoft.AspNetCore.Mvc;

/// <summary>
/// The queries that run a report, made by <see cref="ReportPlan.Compose"/> for the user it was checked for. The
/// library makes them; your code runs them (such as with Entity Framework's <c>ToListAsync</c> and
/// <c>CountAsync</c>), so the library does not depend on a database.
/// </summary>
/// <remarks>
/// Each row is an array with a cell for each of <see cref="ReportPlan.Columns"/>, in order. Every query starts from
/// the root's source, with its rules, and the filter is a <c>Where</c> of its own after it, so the filter can only
/// narrow the source.
/// </remarks>
public sealed class ReportQuery
{
    readonly ReportPlan _plan;
    readonly int _size;
    readonly long _started;

    internal ReportQuery(
        ReportPlan plan,
        ReportQueries queries,
        int size,
        long started
    )
    {
        _plan = plan;
        _size = size;
        _started = started;
        Page = queries.Page;
        Matching = queries.Matching;
        Export = queries.Export;
    }

    /// <summary>The report the queries are for.</summary>
    internal ReportPlan Plan => _plan;

    /// <summary>
    /// The page that was asked for, in order, with one row more than a page holds if there is another page.
    /// Give what it returns to <see cref="ToPage"/>.
    /// </summary>
    public IQueryable<object?[]> Page { get; }

    /// <summary>
    /// Every row that matches, in no order, to count (such as with <c>CountAsync</c>): for a total under the
    /// table, and before a download, for <see cref="CheckExport"/>. Run it only when it is needed; it is a second
    /// query.
    /// </summary>
    public IQueryable<object?[]> Matching { get; }

    /// <summary>
    /// Every row that matches, in order, for a download: give it to <see cref="Csv"/> as it streams (such as with
    /// <c>AsAsyncEnumerable</c>), after <see cref="CheckExport"/> has passed its count.
    /// </summary>
    public IQueryable<object?[]> Export { get; }

    /// <summary>
    /// A token that is cancelled when <paramref name="token"/> is, or when a page has taken
    /// <see cref="ReportBuilderOptions.PageTimeLimit"/>. Pass it when you run <see cref="Page"/> and
    /// <see cref="Matching"/>; a query that is not given it has no time limit.
    /// </summary>
    /// <param name="token">The request's own, such as <c>HttpContext.RequestAborted</c></param>
    /// <returns>Its source; dispose of it once the queries have run</returns>
    public CancellationTokenSource LinkToken(CancellationToken token)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(token);

        source.CancelAfter(_plan.Options.PageTimeLimit);

        return source;
    }

    /// <summary>
    /// The page to show, from the rows <see cref="Page"/> returned: at most a page of them, whether there are more,
    /// and the text of each cell.
    /// </summary>
    /// <param name="rows">What <see cref="Page"/> returned</param>
    /// <param name="total">How many rows match, if you counted <see cref="Matching"/></param>
    /// <returns>The page</returns>
    public ReportPage ToPage(IReadOnlyList<object?[]> rows, int? total = null)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var hasMore = rows.Count > _size;
        var shown = hasMore ? rows.Take(_size).ToList() : rows;
        var formatter = new ReportFormatter(
            _plan.Options.Filter.Labels,
            CultureInfo.CurrentCulture
        );
        var page = new ReportPage(
            _plan.Page,
            (_plan.Page - 1) * _size + 1,
            _plan.Columns,
            shown,
            [.. shown.Select(r => formatter.Page(_plan.Columns, r))],
            hasMore,
            // The next page only if it is within the limit on how far a page can be
            hasMore && _plan.Page * _size <= _plan.Options.MaxOffset
                ? _plan.Page + 1
                : null,
            total
        );

        ReportLog.Run(
            ReportLog.For(_plan.Context),
            _plan,
            "page",
            _plan.Page,
            shown.Count,
            _started,
            completed: true
        );

        return page;
    }

    /// <summary>
    /// Checks whether every row that matches can be downloaded. Count <see cref="Matching"/> first, and refuse the
    /// download if this gives an error: a file cut short at the limit would look complete.
    /// </summary>
    /// <param name="matching">How many rows match (the count of <see cref="Matching"/>)</param>
    /// <returns>Why the download is refused, or <see langword="null"/> if it can go ahead</returns>
    public FilterBuildError? CheckExport(int matching)
    {
        var limit = _plan.Options.MaxExportRows;

        if (matching <= limit)
            return null;

        ReportLog.Refusal(
            ReportLog.For(_plan.Context),
            _plan.Options.RefusalLogLevel,
            _plan.Id,
            _plan.Context,
            _plan.Root.Key,
            "export",
            null,
            $"{matching} rows is more than the {limit} a download can have"
        );

        return new FilterBuildError(
            "",
            string.Format(
                CultureInfo.CurrentCulture,
                _plan.Options.Labels.ExportTooLarge,
                limit
            )
        );
    }

    /// <summary>
    /// A download of the report as a CSV file, for an action or a page handler to return. It streams the rows as they
    /// come, with the columns' headings first, and gives up (and drops the connection, so no file that looks
    /// complete is left) if it takes more than <see cref="ReportBuilderOptions.ExportTimeLimit"/> or there turn out to
    /// be more rows than <see cref="ReportBuilderOptions.MaxExportRows"/>.
    /// </summary>
    /// <remarks>
    /// The file is UTF-8 (with a byte order mark unless <see cref="ReportBuilderOptions.CsvByteOrderMark"/> is off),
    /// with dates in ISO 8601, numbers as the invariant culture writes them, an enum member as its label and
    /// <c>true</c> or <c>false</c>. A text cell that a spreadsheet would read as a formula (it starts with <c>=</c>,
    /// <c>+</c>, <c>-</c>, <c>@</c>, a tab or a carriage return) starts with <c>'</c> instead. The file is named
    /// after the root's key and today's date.
    /// </remarks>
    /// <example>
    /// <code>
    /// var count = await query.Matching.CountAsync(limit.Token);
    ///
    /// if (query.CheckExport(count) is { } refused)
    ///     return BadRequest(refused.Message);
    ///
    /// return query.Csv(query.Export.AsAsyncEnumerable());
    /// </code>
    /// </example>
    /// <param name="rows">The rows of <see cref="Export"/>, as they stream</param>
    /// <returns>The result to return</returns>
    public IActionResult Csv(IAsyncEnumerable<object?[]> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        return new ReportCsvResult(_plan, rows, _started);
    }
}
