namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.ComponentModel;

/// <summary>
/// A key that a report's rows are ordered by: a property the user may see, and which way. One is in
/// <see cref="ReportPlan.Sort"/> for each key that was posted and checked.
/// </summary>
public sealed class ReportSort
{
    internal ReportSort(FieldSchema field, ListSortDirection direction)
    {
        Field = field;
        Direction = direction;
    }

    /// <summary>
    /// The property, as the schema built for the user has it: its whole <see cref="FieldSchema.Path"/> from the
    /// root (<c>Customer.Name</c>) and a label that shows the way (<c>Customer › Name</c>).
    /// </summary>
    public FieldSchema Field { get; }

    /// <summary>
    /// Which way to order it.
    /// </summary>
    public ListSortDirection Direction { get; }
}
