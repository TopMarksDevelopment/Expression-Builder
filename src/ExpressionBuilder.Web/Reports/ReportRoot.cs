namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Linq.Expressions;
using TopMarksDevelopment.ExpressionBuilder.Api;

/// <summary>
/// Something that can be reported on, registered with <see cref="ReportBuilderOptions.AddRoot{T}"/>. A browser
/// chooses one by its <see cref="Key"/>; the class behind it is never sent or read.
/// </summary>
public abstract class ReportRoot
{
    private protected ReportRoot(string key, string label)
    {
        Key = key;
        Label = label;
    }

    /// <summary>
    /// What the browser posts to choose it, such as <c>orders</c>. It is permanent: a saved report names its
    /// root by it.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// What to call it, such as <c>Orders</c>.
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// The class that is reported on.
    /// </summary>
    internal abstract Type Type { get; }

    /// <summary>
    /// Whether the user may use it at all.
    /// </summary>
    internal abstract bool IsAuthorised(ReportContext context);

    /// <summary>
    /// The root's own query for the user, then the checked filter as a <c>Where</c> of its own, so that nothing
    /// in the filter can widen the root's scope.
    /// </summary>
    internal abstract IQueryable Query(
        ReportContext context,
        ICollection<IFilterItem> filter
    );
}

/// <summary>
/// A root, with its class known: everything generic about running a report happens here, so the class is
/// chosen by the application's code and never by what was posted.
/// </summary>
sealed class ReportRoot<T>(
    string key,
    string label,
    Func<ReportContext, IQueryable<T>> source,
    LambdaExpression orderKey,
    Func<ReportContext, bool>? authorise
) : ReportRoot(key, label)
    where T : class
{
    internal override Type Type => typeof(T);

    /// <summary>
    /// The property that makes the order of rows unique (used by paging, in a later part of the report builder).
    /// </summary>
    internal LambdaExpression OrderKey { get; } = orderKey;

    internal override bool IsAuthorised(ReportContext context) =>
        authorise?.Invoke(context) ?? true;

    internal override IQueryable Query(
        ReportContext context,
        ICollection<IFilterItem> filter
    )
    {
        var query = source(context)
            ?? throw new InvalidOperationException(
                $"The source of the report root \"{Key}\" gave no query. It must return one, such as db.Orders."
            );

        // A Where of its own: the scope AND (the user's filter), however the user's filter is joined
        return filter.Count == 0
            ? query
            : query.Where(new Filter<T> { Items = filter }.ToExpression());
    }
}
