namespace TopMarksDevelopment.ExpressionBuilder.Web;

using TopMarksDevelopment.ExpressionBuilder.Api;

/// <summary>
/// A report that was posted and checked for one user: its root, its filter, its columns and its order. Nothing in
/// it is text from the browser. Make one with <see cref="ReportBuilderModel.Build"/>, for each request.
/// </summary>
public sealed class ReportPlan
{
    readonly ReportContext _context;

    internal ReportPlan(
        ReportRoot root,
        ICollection<IFilterItem> filter,
        IReadOnlyList<FieldSchema> columns,
        IReadOnlyList<ReportSort> sort,
        ReportContext context
    )
    {
        Root = root;
        Filter = filter;
        Columns = columns;
        Sort = sort;
        _context = context;
    }

    /// <summary>
    /// What it reports on.
    /// </summary>
    public ReportRoot Root { get; }

    /// <summary>
    /// The checked filter, for the root's class.
    /// </summary>
    internal ICollection<IFilterItem> Filter { get; }

    /// <summary>
    /// The columns to show, in the order the user chose. Each is a property the user may see, from the schema built
    /// for them: its whole <see cref="FieldSchema.Path"/> from the root (<c>Customer.Name</c>), a
    /// <see cref="FieldSchema.Label"/> for its heading (<c>Customer › Name</c>) and its
    /// <see cref="FieldSchema.Kind"/>. Empty if none were chosen.
    /// </summary>
    /// <remarks>
    /// Never a relationship or a collection, only a value; and never a path the schema does not offer, so a
    /// projection of your own can read each one without checking it again.
    /// </remarks>
    public IReadOnlyList<FieldSchema> Columns { get; }

    /// <summary>
    /// What to order the rows by, most significant first. Each is a property the user may see, whether or not it is
    /// one of the <see cref="Columns"/>. Empty if no order was chosen.
    /// </summary>
    public IReadOnlyList<ReportSort> Sort { get; }

    /// <summary>
    /// The rows of the report: the root's source, then the filter, as a <c>Where</c> of its own so it can only
    /// narrow the source. It is not run: run it as you run any query, such as with <c>ToListAsync</c>.
    /// </summary>
    /// <remarks>
    /// It always uses the <see cref="ReportContext"/> the plan was built with, because the filter was checked for
    /// that user: a plan can't be run for anyone else. Build a plan for each request.
    /// </remarks>
    /// <returns>An <see cref="IQueryable{T}"/> of the root's class</returns>
    public IQueryable Source() => Root.Query(_context, Filter);
}
