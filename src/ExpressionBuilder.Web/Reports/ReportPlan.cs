namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Diagnostics;
using TopMarksDevelopment.ExpressionBuilder.Api;

/// <summary>
/// A report that was posted and checked for one user: its root, its filter, its columns and its order. Nothing in
/// it is text from the browser. Make one with <see cref="ReportBuilderModel.Build"/>, for each request.
/// </summary>
public sealed class ReportPlan
{
    internal ReportPlan(
        ReportRoot root,
        ICollection<IFilterItem> filter,
        IReadOnlyList<FieldSchema> columns,
        IReadOnlyList<ReportSort> sort,
        ReportContext context,
        ReportBuilderOptions options,
        int page,
        string id
    )
    {
        Root = root;
        Filter = filter;
        Columns = columns;
        Sort = sort;
        Context = context;
        Options = options;
        Page = page;
        Id = id;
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
    /// <see cref="FieldSchema.Kind"/>. There is at least one.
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

    /// <summary>The user and the request it was checked for.</summary>
    internal ReportContext Context { get; }

    internal ReportBuilderOptions Options { get; }

    /// <summary>The page that was asked for, from 1; checked against the limit on how far a page can be.</summary>
    internal int Page { get; }

    /// <summary>Identifies the definition in the log (<see cref="ReportLog.Id"/>).</summary>
    internal string Id { get; }

    /// <summary>
    /// The rows of the report: the root's source, then the filter, as a <c>Where</c> of its own so it can only
    /// narrow the source. It is not run: run it as you run any query, such as with <c>ToListAsync</c>.
    /// </summary>
    /// <remarks>
    /// It always uses the <see cref="ReportContext"/> the plan was built with, because the filter was checked for
    /// that user: a plan can't be run for anyone else. Build a plan for each request.
    /// </remarks>
    /// <returns>An <see cref="IQueryable{T}"/> of the root's class</returns>
    public IQueryable Source() => Root.Query(Context, Filter);

    /// <summary>
    /// The queries that run the report for the user it was checked for: its page (the one that was posted, in
    /// <see cref="ReportBuilderModel.Page"/>), the count of every row that matches, and every row for a download.
    /// Each is the root's source, then the filter, then the order the user chose and the root's key, then the
    /// columns, as a row of cells. None is run: run them as you run any query.
    /// </summary>
    /// <example>
    /// <code>
    /// var query = plan.Compose();
    /// using var limit = query.LinkToken(HttpContext.RequestAborted);
    ///
    /// var rows = await query.Page.ToListAsync(limit.Token);
    /// var page = query.ToPage(rows);
    /// </code>
    /// </example>
    /// <returns>The queries, not yet run</returns>
    public ReportQuery Compose()
    {
        var started = Stopwatch.GetTimestamp();
        var size = Options.PageSize;
        var queries = Root.Compose(
            Context,
            Filter,
            Columns,
            Sort,
            (Page - 1) * size,
            // One more than a page: if it comes back, there is another page, and no count is needed to know it
            size + 1
        );

        return new ReportQuery(this, queries, size, started);
    }
}
