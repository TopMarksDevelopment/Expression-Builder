namespace TopMarksDevelopment.ExpressionBuilder.Web;

using TopMarksDevelopment.ExpressionBuilder.Api;

/// <summary>
/// A report that was posted and checked for one user: its root and its filter. Nothing in it is text from the
/// browser. Make one with <see cref="ReportBuilderModel.Build"/>, for each request.
/// </summary>
public sealed class ReportPlan
{
    readonly ReportContext _context;

    internal ReportPlan(
        ReportRoot root,
        ICollection<IFilterItem> filter,
        ReportContext context
    )
    {
        Root = root;
        Filter = filter;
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
