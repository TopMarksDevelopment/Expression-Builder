namespace TopMarksDevelopment.ExpressionBuilder.Web;

using TopMarksDevelopment.ExpressionBuilder.Api;

/// <summary>
/// A report that was posted and checked for one user: its root and its filter. Nothing in it is text from the
/// browser. Make one with <see cref="ReportBuilderModel.Build"/>, for each request.
/// </summary>
public sealed class ReportPlan
{
    internal ReportPlan(ReportRoot root, ICollection<IFilterItem> filter)
    {
        Root = root;
        Filter = filter;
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
    /// The rows of the report: the root's source for this request, then the filter, as a <c>Where</c> of its own
    /// so it can only narrow the source. It is not run: run it as you run any query, such as with
    /// <c>ToListAsync</c>.
    /// </summary>
    /// <param name="context">
    /// The request the plan was built for. The filter was checked for its user, so don't build a plan for one user
    /// and use it for another.
    /// </param>
    /// <returns>An <see cref="IQueryable{T}"/> of the root's class</returns>
    public IQueryable Source(ReportContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return Root.Query(context, Filter);
    }
}
