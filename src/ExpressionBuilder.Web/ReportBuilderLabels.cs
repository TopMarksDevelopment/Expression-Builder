namespace TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// The text of the report builder, so it can be translated or reworded. The text of its filter is the filter
/// builder's (<see cref="FilterBuilderLabels"/>, in <see cref="ReportBuilderOptions.Filter"/>).
/// </summary>
/// <remarks>
/// These are used by the Razor view and by the script. Set them once, when you register the report builder,
/// and both pick them up.
/// </remarks>
public sealed class ReportBuilderLabels
{
    /// <summary>The name of the list of things that can be reported on, such as orders and customers.</summary>
    public string ReportOn { get; set; } = "Report on";

    /// <summary>
    /// Asked before choosing something else to report on would discard what has been chosen: the filter's
    /// conditions, the columns or the sort.
    /// </summary>
    public string ConfirmChange { get; set; } =
        "Your report will be discarded. Report on something else?";

    /// <summary>Shown instead of the report builder to a user who may not use any of its roots.</summary>
    public string NoRoots { get; set; } = "There is nothing you can report on.";

    /// <summary>The name of the columns part: the properties a report shows, in order.</summary>
    public string Columns { get; set; } = "Columns";

    /// <summary>The name of the list a column is chosen from.</summary>
    public string ColumnField { get; set; } = "Column to add";

    /// <summary>The button that adds the chosen property as a column.</summary>
    public string AddColumn { get; set; } = "Add column";

    /// <summary>The button that moves a column one place up; <c>{0}</c> is the column.</summary>
    public string MoveColumnUp { get; set; } = "Move {0} up";

    /// <summary>The button that moves a column one place down; <c>{0}</c> is the column.</summary>
    public string MoveColumnDown { get; set; } = "Move {0} down";

    /// <summary>The button that removes a column; <c>{0}</c> is the column.</summary>
    public string RemoveColumn { get; set; } = "Remove column {0}";

    /// <summary>Shown when no more columns can be added; <c>{0}</c> is how many a report can show.</summary>
    public string ColumnLimit { get; set; } =
        "A report can show up to {0} columns.";

    /// <summary>Announced when a column is added; <c>{0}</c> is the column.</summary>
    public string ColumnAdded { get; set; } = "Column {0} added.";

    /// <summary>Announced when a column is removed; <c>{0}</c> is the column.</summary>
    public string ColumnRemoved { get; set; } = "Column {0} removed.";

    /// <summary>
    /// Announced when a column is moved; <c>{0}</c> is the column, <c>{1}</c> its place now and <c>{2}</c> how many
    /// there are.
    /// </summary>
    public string ColumnMoved { get; set; } = "{0} is now column {1} of {2}.";

    /// <summary>The name of the sort part: the properties the rows are ordered by, the first first.</summary>
    public string Sort { get; set; } = "Sort";

    /// <summary>The name of the list a property to sort by is chosen from.</summary>
    public string SortField { get; set; } = "Sort by";

    /// <summary>The button that adds the chosen property to sort by.</summary>
    public string AddSort { get; set; } = "Add sort";

    /// <summary>The direction from the smallest, earliest or first in the alphabet.</summary>
    public string Ascending { get; set; } = "Ascending";

    /// <summary>The direction from the largest, latest or last in the alphabet.</summary>
    public string Descending { get; set; } = "Descending";

    /// <summary>The name of the list of a sort's direction; <c>{0}</c> is the property.</summary>
    public string SortDirection { get; set; } = "Direction of {0}";

    /// <summary>The button that stops sorting by a property; <c>{0}</c> is the property.</summary>
    public string RemoveSort { get; set; } = "Remove sort by {0}";

    /// <summary>Shown when no more properties can be sorted by; <c>{0}</c> is how many there can be.</summary>
    public string SortLimit { get; set; } =
        "A report can be sorted by up to {0} properties.";

    /// <summary>Announced when a property is added to the sort; <c>{0}</c> is the property.</summary>
    public string SortAdded { get; set; } = "Sorted by {0}.";

    /// <summary>Announced when a property is removed from the sort; <c>{0}</c> is the property.</summary>
    public string SortRemoved { get; set; } = "No longer sorted by {0}.";

    /// <summary>The name of the table of a page of the report's rows, which scrolls on its own when it is wide.</summary>
    public string Results { get; set; } = "Results";

    /// <summary>
    /// Says which rows are shown when they were not counted; <c>{0}</c> is the first and <c>{1}</c> the last.
    /// </summary>
    public string RowsShown { get; set; } = "Rows {0} to {1}";

    /// <summary>
    /// Says which rows are shown when they were counted; <c>{0}</c> is the first, <c>{1}</c> the last and <c>{2}</c>
    /// how many match.
    /// </summary>
    public string RowsShownOfTotal { get; set; } = "Rows {0} to {1} of {2}";

    /// <summary>Shown instead of the table when no row matches.</summary>
    public string NoRows { get; set; } = "No rows match.";

    /// <summary>The name of the pager, the buttons that show another page.</summary>
    public string Pages { get; set; } = "Pages";

    /// <summary>The button that shows the page before.</summary>
    public string PreviousPage { get; set; } = "Previous page";

    /// <summary>The button that shows the page after.</summary>
    public string NextPage { get; set; } = "Next page";

    /// <summary>Shown when there are more rows, but the next page would be too far into the report to show.</summary>
    public string MoreRows { get; set; } =
        "There are more rows than can be shown here: narrow the filter, or download the report.";

    /// <summary>
    /// The refusal of a download with too many rows; <c>{0}</c> is how many a download can have.
    /// </summary>
    public string ExportTooLarge { get; set; } =
        "There are too many rows to download: a download can have up to {0}. Narrow the filter.";

    /// <summary>The button that runs the report and shows its first page.</summary>
    public string Run { get; set; } = "Run";

    /// <summary>The button that downloads every row of the report as a CSV file.</summary>
    public string Download { get; set; } = "Download CSV";
}
