namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Linq.Expressions;

/// <summary>
/// Describes a root that was added with <see cref="ReportBuilderOptions.AddRoot{T}"/>. <see cref="Source"/> and
/// <see cref="UniqueKey"/> must be given; <see cref="Microsoft.Extensions.DependencyInjection.ReportBuilderServiceCollectionExtensions.AddReportBuilder"/> throws
/// at start-up if either is missing.
/// </summary>
/// <typeparam name="T">The class that is reported on</typeparam>
public sealed class ReportRootBuilder<T>
    where T : class
{
    readonly string _key;
    readonly string _label;
    Func<ReportContext, IQueryable<T>>? _source;
    LambdaExpression? _orderKey;
    Func<ReportContext, bool>? _authorise;
    bool _requiresFilter;

    internal ReportRootBuilder(string key, string label)
    {
        _key = key;
        _label = label;
    }

    /// <summary>
    /// Where the rows come from, for a user: the application's own query, with every rule that must always
    /// apply (the user's tenant, soft deletion, rows they may see), such as
    /// <c>ctx => ctx.Services.GetRequiredService&lt;ShopDb&gt;().Orders.Where(o => o.TenantId == …)</c>.
    /// </summary>
    /// <remarks>
    /// A report's filter is applied after it, as a <c>Where</c> of its own, so it can narrow the source but never
    /// widen it. Related rows (an order's customer) are not scoped by it: use the database context's query filters
    /// for those.
    /// </remarks>
    /// <param name="source">Makes the query for a request</param>
    /// <returns>This builder, so calls can be chained</returns>
    public ReportRootBuilder<T> Source(
        Func<ReportContext, IQueryable<T>> source
    )
    {
        ArgumentNullException.ThrowIfNull(source);

        _source = source;

        return this;
    }

    /// <summary>
    /// A property that is unique for each row, such as <c>o => o.Id</c>. Rows are ordered by it last, so that
    /// pages of a report never overlap or leave a row out.
    /// </summary>
    /// <typeparam name="TKey">The type of the property</typeparam>
    /// <param name="key">The property</param>
    /// <returns>This builder, so calls can be chained</returns>
    /// <exception cref="ArgumentException">It is not a property of the class, such as <c>o => o.Id</c></exception>
    public ReportRootBuilder<T> UniqueKey<TKey>(Expression<Func<T, TKey>> key)
    {
        ArgumentNullException.ThrowIfNull(key);

        FilterBuilderOptions.PropertyOf(
            key,
            $"The key of the report root \"{_key}\" must be a property, such as x => x.Id.",
            nameof(key)
        );

        _orderKey = key;

        return this;
    }

    /// <summary>
    /// Decides whether a user may use this root at all. A root a user may not use is not offered to them, and
    /// choosing it is refused as if it did not exist. Without it, every user may.
    /// </summary>
    /// <param name="rule">The rule; keep it to the user's claims and roles</param>
    /// <returns>This builder, so calls can be chained</returns>
    public ReportRootBuilder<T> Authorize(Func<ReportContext, bool> rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        _authorise = rule;

        return this;
    }

    /// <summary>
    /// Refuses a report on this root that has no conditions, such as for a table too large to read whole. Without it,
    /// a report with no conditions reports on every row of the source.
    /// </summary>
    /// <returns>This builder, so calls can be chained</returns>
    public ReportRootBuilder<T> RequireFilter()
    {
        _requiresFilter = true;

        return this;
    }

    internal ReportRoot Build() =>
        new ReportRoot<T>(
            _key,
            _label,
            _source
                ?? throw new InvalidOperationException(
                    $"The report root \"{_key}\" has no source. Call .Source(ctx => …) with the query its rows come from."
                ),
            _orderKey
                ?? throw new InvalidOperationException(
                    $"The report root \"{_key}\" has no unique key. Call .UniqueKey(x => x.Id) with a property that is unique for each row."
                ),
            _authorise,
            _requiresFilter
        );
}
