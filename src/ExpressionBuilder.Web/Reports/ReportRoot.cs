namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.ComponentModel;
using System.Linq.Expressions;
using System.Reflection;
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
    /// Whether a report on it must have at least one condition.
    /// </summary>
    internal abstract bool RequiresFilter { get; }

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

    /// <summary>
    /// The queries of a report: <see cref="Query"/>, then the order (ending with the root's key), then the chosen
    /// columns as a row of cells.
    /// </summary>
    internal abstract ReportQueries Compose(
        ReportContext context,
        ICollection<IFilterItem> filter,
        IReadOnlyList<FieldSchema> columns,
        IReadOnlyList<ReportSort> sort,
        int skip,
        int take
    );
}

/// <summary>The queries <see cref="ReportRoot.Compose"/> makes, not yet run.</summary>
internal sealed record ReportQueries(
    IQueryable<object?[]> Page,
    IQueryable<object?[]> Matching,
    IQueryable<object?[]> Export
);

/// <summary>
/// A root, with its class known: everything generic about running a report happens here, so the class is
/// chosen by the application's code and never by what was posted.
/// </summary>
sealed class ReportRoot<T>(
    string key,
    string label,
    Func<ReportContext, IQueryable<T>> source,
    LambdaExpression orderKey,
    Func<ReportContext, bool>? authorise,
    bool requiresFilter
) : ReportRoot(key, label)
    where T : class
{
    static readonly MethodInfo OrderByMethod = QueryableMethod(
        nameof(Queryable.OrderBy)
    );
    static readonly MethodInfo OrderByDescendingMethod = QueryableMethod(
        nameof(Queryable.OrderByDescending)
    );
    static readonly MethodInfo ThenByMethod = QueryableMethod(
        nameof(Queryable.ThenBy)
    );
    static readonly MethodInfo ThenByDescendingMethod = QueryableMethod(
        nameof(Queryable.ThenByDescending)
    );

    internal override Type Type => typeof(T);

    internal override bool RequiresFilter => requiresFilter;

    /// <summary>
    /// The property that makes the order of rows unique: every order ends with it, so pages never overlap or skip.
    /// </summary>
    internal LambdaExpression OrderKey { get; } = orderKey;

    internal override bool IsAuthorised(ReportContext context) =>
        authorise?.Invoke(context) ?? true;

    internal override IQueryable Query(
        ReportContext context,
        ICollection<IFilterItem> filter
    ) => Scoped(context, filter);

    IQueryable<T> Scoped(ReportContext context, ICollection<IFilterItem> filter)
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

    internal override ReportQueries Compose(
        ReportContext context,
        ICollection<IFilterItem> filter,
        IReadOnlyList<FieldSchema> columns,
        IReadOnlyList<ReportSort> sort,
        int skip,
        int take
    )
    {
        var scoped = Scoped(context, filter);
        var item = Expression.Parameter(typeof(T), "x");

        // Only the chosen columns are read; a related object on the way may be missing, which a list in memory
        // would throw on and a database does not mind (the SQL is the same with the guard)
        var row = Expression.Lambda<Func<T, object?[]>>(
            Expression.NewArrayInit(
                typeof(object),
                columns.Select(c => Read(item, c.Path, typeof(object)))
            ),
            item
        );

        var ordered = scoped.Expression;

        for (var i = 0; i < sort.Count; i++)
        {
            var key = Read(item, sort[i].Field.Path, null);
            var descending = sort[i].Direction == ListSortDirection.Descending;
            var method = (i, descending) switch
            {
                (0, false) => OrderByMethod,
                (0, true) => OrderByDescendingMethod,
                (_, false) => ThenByMethod,
                _ => ThenByDescendingMethod,
            };

            ordered = Expression.Call(
                method.MakeGenericMethod(typeof(T), key.Type),
                ordered,
                Expression.Quote(Expression.Lambda(key, item))
            );
        }

        // The key last, so rows that tie on everything else still come in one order, page after page
        ordered = Expression.Call(
            (sort.Count == 0 ? OrderByMethod : ThenByMethod).MakeGenericMethod(
                typeof(T),
                OrderKey.ReturnType
            ),
            ordered,
            Expression.Quote(OrderKey)
        );

        var all = scoped.Provider.CreateQuery<T>(ordered);

        return new ReportQueries(
            all.Skip(skip).Take(take).Select(row),
            scoped.Select(row),
            all.Select(row)
        );
    }

    /// <summary>
    /// Reads a path of property names (<c>Customer.Name</c>) that the schema offered, with a null check at each
    /// related object on the way. <paramref name="type"/> is what to read it as; <see langword="null"/> is its own
    /// type, made nullable if a related object on the way can be missing.
    /// </summary>
    static Expression Read(ParameterExpression item, string path, Type? type)
    {
        var names = path.Split('.');
        var steps = new List<Expression>(names.Length);
        Expression current = item;

        foreach (var name in names)
            steps.Add(current = Expression.Property(current, name));

        var value = steps[^1];
        var guarded = steps
            .Take(steps.Count - 1)
            .Where(s =>
                !s.Type.IsValueType
                || Nullable.GetUnderlyingType(s.Type) != null
            )
            .ToList();

        type ??=
            guarded.Count > 0
            && value.Type.IsValueType
            && Nullable.GetUnderlyingType(value.Type) == null
                ? typeof(Nullable<>).MakeGenericType(value.Type)
                : value.Type;

        Expression result =
            value.Type == type ? value : Expression.Convert(value, type);

        // From the innermost out: x.A == null ? null : (x.A.B == null ? null : x.A.B.C)
        for (var i = guarded.Count - 1; i >= 0; i--)
            result = Expression.Condition(
                Expression.Equal(
                    guarded[i],
                    Expression.Constant(null, guarded[i].Type)
                ),
                Expression.Constant(null, type),
                result
            );

        return result;
    }

    static MethodInfo QueryableMethod(string name) =>
        typeof(Queryable)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == name && m.GetParameters().Length == 2);
}
