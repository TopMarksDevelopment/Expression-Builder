namespace TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// What the report builder's view shows.
/// </summary>
/// <remarks>
/// If you replace <c>Views/Shared/ReportBuilder/Default.cshtml</c> with your own markup, this is its model. Keep the
/// <c>data-eb-*</c> attributes: they are how the script finds its parts.
/// </remarks>
public sealed class ReportBuilderViewModel
{
    /// <summary>
    /// The id of the element that holds the report builder.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// The name of the hidden input that is posted, such as <c>Report.Json</c>.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The roots this user may use, in the order they were added. Empty if there are none.
    /// </summary>
    public required IReadOnlyList<ReportRoot> Roots { get; init; }

    /// <summary>
    /// The root being reported on; <see langword="null"/> only when there are no <see cref="Roots"/>.
    /// </summary>
    public ReportRoot? Current { get; init; }

    /// <summary>
    /// The filter builder for the current root, built for this user. Render it with the filter builder's own view,
    /// <c>Components/FilterBuilder/Default</c>. <see langword="null"/> only when there are no <see cref="Roots"/>.
    /// </summary>
    public FilterBuilderViewModel? Filter { get; init; }

    /// <summary>
    /// The report that was posted, for the script to show its columns and sort again; <see langword="null"/> when
    /// none was posted, or it was for another root. It is what the browser sent, not checked: the script keeps only
    /// what the schema offers, and the server checks it again when it is posted.
    /// </summary>
    public string? Json { get; init; }

    /// <summary>
    /// The most columns a report can show (<see cref="ReportBuilderOptions.MaxColumns"/>).
    /// </summary>
    public int MaxColumns { get; init; }

    /// <summary>
    /// The most properties a report can be sorted by (<see cref="ReportBuilderOptions.MaxSorts"/>).
    /// </summary>
    public int MaxSorts { get; init; }

    /// <summary>
    /// The name that the pager's buttons post the page number as, such as <c>Report.Page</c>.
    /// </summary>
    public string PageName { get; init; } = "";

    /// <summary>
    /// Where the download button posts the report to (its <c>formaction</c>), such as <c>?handler=Csv</c>;
    /// <see langword="null"/> for no download button.
    /// </summary>
    public string? DownloadAction { get; init; }

    /// <summary>
    /// The page of results to show under the report builder, with a pager; <see langword="null"/> before a report
    /// has run.
    /// </summary>
    public ReportPage? Results { get; init; }

    /// <summary>
    /// The text of the report builder.
    /// </summary>
    public required ReportBuilderLabels Labels { get; init; }
}
