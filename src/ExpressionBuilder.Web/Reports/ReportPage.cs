namespace TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// A page of a report's rows, made by <see cref="ReportQuery.ToPage"/>, to show with
/// <c>&lt;report-builder results="…"&gt;</c> or in markup of your own.
/// </summary>
public sealed class ReportPage
{
    internal ReportPage(
        int number,
        int firstRow,
        IReadOnlyList<FieldSchema> columns,
        IReadOnlyList<object?[]> rows,
        IReadOnlyList<IReadOnlyList<string>> text,
        bool hasMore,
        int? next,
        int? total
    )
    {
        Number = number;
        FirstRow = firstRow;
        Columns = columns;
        Rows = rows;
        Text = text;
        HasMore = hasMore;
        Next = next;
        Total = total;
    }

    /// <summary>The number of the page, from 1.</summary>
    public int Number { get; }

    /// <summary>The number of its first row among all the report's rows, from 1.</summary>
    public int FirstRow { get; }

    /// <summary>The columns, in order; a heading for each is its <see cref="FieldSchema.Label"/>.</summary>
    public IReadOnlyList<FieldSchema> Columns { get; }

    /// <summary>The rows, each with a cell for each of <see cref="Columns"/>, as they were read.</summary>
    public IReadOnlyList<object?[]> Rows { get; }

    /// <summary>
    /// The rows as text to show, a cell for each of <see cref="Columns"/>: numbers and dates as the current culture
    /// writes them, an enum member as its label, <see langword="true"/> and <see langword="false"/> as the filter
    /// builder's <see cref="FilterBuilderLabels.Yes"/> and <see cref="FilterBuilderLabels.No"/>, nothing for
    /// <see langword="null"/>, and long text shortened. Encode it as you show it, as Razor does.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> Text { get; }

    /// <summary>Whether there are rows after this page.</summary>
    public bool HasMore { get; }

    /// <summary>
    /// The number of the next page, or <see langword="null"/> if there are no more rows or the next page would be
    /// further than <see cref="ReportBuilderOptions.MaxOffset"/> allows.
    /// </summary>
    public int? Next { get; }

    /// <summary>How many rows match, if they were counted.</summary>
    public int? Total { get; }
}
