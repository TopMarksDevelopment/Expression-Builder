namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

/// <summary>
/// The report builder's settings: what can be reported on (its roots), who may see what, and the filter builder's
/// settings for its filter. They are given to
/// <see cref="Microsoft.Extensions.DependencyInjection.ReportBuilderServiceCollectionExtensions.AddReportBuilder"/> once, at start-up, and can't be changed
/// after it.
/// </summary>
/// <remarks>
/// A posted report is untrusted input. It chooses a root by its key and a property by its path, and each is looked
/// up in what is registered here, for the user who posted it; it never names a class.
/// </remarks>
public sealed partial class ReportBuilderOptions
{
    readonly List<(string Key, Func<ReportRoot> Build)> _added = [];
    readonly List<(Type Type, Func<ReportContext, bool> Rule)> _typeRules = [];
    readonly List<(
        Type Type,
        string Property,
        Func<ReportContext, bool> Rule
    )> _propertyRules = [];
    IReadOnlyList<ReportRoot>? _roots;

    internal ReportBuilderOptions() { }

    /// <summary>
    /// The settings of the report's filter: its operations, its text, what is left out for everyone (
    /// <see cref="FilterBuilderOptions.Exclude{T}"/>) and its limits. A report allows 30 conditions, not the
    /// filter builder's 100, as it is run more often than a search is.
    /// </summary>
    public FilterBuilderOptions Filter { get; } = new() { MaxConditions = 30 };

    /// <summary>
    /// The text of the report builder around its filter (whose text is <see cref="FilterBuilderOptions.Labels"/>
    /// of <see cref="Filter"/>), so it can be translated or reworded.
    /// </summary>
    public ReportBuilderLabels Labels { get; } = new();

    /// <summary>
    /// The most columns a report can show. Each is read for every row, so width is cost.
    /// </summary>
    public int MaxColumns { get; set; } = 25;

    /// <summary>
    /// The most properties a report's rows can be ordered by.
    /// </summary>
    public int MaxSorts { get; set; } = 3;

    /// <summary>
    /// How many rows a page of a report shows: 1 to 200, 50 unless changed.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not from 1 to 200</exception>
    public int PageSize
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 200);
            field = value;
        }
    } = 50;

    /// <summary>
    /// How many rows can come before a page: 10,000 unless changed. A database reads and discards every row before
    /// the page, so a page further on is refused; the user narrows the filter, or downloads the report.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">It is negative</exception>
    public int MaxOffset
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = 10_000;

    /// <summary>
    /// How long a page (and the count of a report's rows) may take: 30 seconds unless changed. It is applied by
    /// <see cref="ReportQuery.LinkToken"/>, and only if you pass that token when you run the query; set your
    /// database's command timeout too.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not positive, nor <see cref="Timeout.InfiniteTimeSpan"/></exception>
    public TimeSpan PageTimeLimit
    {
        get;
        set => field = TimeLimit(value);
    } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The most rows a download can have: 50,000 unless changed. A report with more is refused before anything is
    /// sent (<see cref="ReportQuery.CheckExport"/>), never cut short, as a file that looks complete but is not is
    /// worse than none.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">It is less than 1</exception>
    public int MaxExportRows
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    } = 50_000;

    /// <summary>
    /// How long a download may take: 120 seconds unless changed. <see cref="ReportQuery.Csv"/> applies it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not positive, nor <see cref="Timeout.InfiniteTimeSpan"/></exception>
    public TimeSpan ExportTimeLimit
    {
        get;
        set => field = TimeLimit(value);
    } = TimeSpan.FromSeconds(120);

    /// <summary>
    /// Whether a download starts with a byte order mark, which Excel needs to read UTF-8: on unless changed.
    /// </summary>
    public bool CsvByteOrderMark { get; set; } = true;

    /// <summary>
    /// The level at which a refused report is logged, with what was refused and why: <see cref="LogLevel.Warning"/>
    /// unless changed. The user is told only that a root or a property is not available, whether it is missing,
    /// hidden from them or not allowed; the log says which. It never holds the filter's values.
    /// </summary>
    public LogLevel RefusalLogLevel { get; set; } = LogLevel.Warning;

    static TimeSpan TimeLimit(TimeSpan value)
    {
        if (value <= TimeSpan.Zero && value != Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "A time limit must be more than zero, or Timeout.InfiniteTimeSpan for none."
            );

        return value;
    }

    /// <summary>
    /// Adds something that can be reported on.
    /// </summary>
    /// <typeparam name="T">The class whose rows are reported on</typeparam>
    /// <param name="key">
    /// What the browser posts to choose it: a lower-case letter, then up to 39 lower-case letters, digits or
    /// hyphens, such as <c>orders</c>. A saved report names its root by it, so don't change it once used.
    /// </param>
    /// <param name="label">What to call it, such as <c>Orders</c></param>
    /// <returns>A builder to give its <c>Source</c> and <c>UniqueKey</c> (both required) and who may use it</returns>
    /// <exception cref="ArgumentException">The key is not in the form above, or is already used</exception>
    /// <exception cref="InvalidOperationException">The settings are already registered</exception>
    public ReportRootBuilder<T> AddRoot<T>(string key, string label)
        where T : class
    {
        ThrowIfRegistered();
        ArgumentNullException.ThrowIfNull(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);

        if (!KeyPattern().IsMatch(key))
            throw new ArgumentException(
                $"\"{key}\" can't be the key of a report root: use a lower-case letter, then up to 39 lower-case letters, digits or hyphens, such as \"orders\".",
                nameof(key)
            );

        if (_added.Any(a => a.Key == key))
            throw new ArgumentException(
                $"There is already a report root with the key \"{key}\". Each root needs a key of its own.",
                nameof(key)
            );

        if (!SchemaBuilder.IsNavigation(typeof(T)))
            throw new ArgumentException(
                $"The report root \"{key}\" can't report on {typeof(T).Name}: a root must be a class of the application's, such as an entity."
            );

        var builder = new ReportRootBuilder<T>(key, label);

        _added.Add((key, builder.Build));

        return builder;
    }

    /// <summary>
    /// Shows a property only to the users a rule allows, wherever its class is reached: as a root, or through a
    /// relationship from another root. To everyone else it is as if it did not exist.
    /// </summary>
    /// <typeparam name="T">The class that has the property (its subclasses are restricted too)</typeparam>
    /// <param name="property">The property, such as <c>c => c.CreditLimit</c></param>
    /// <param name="rule">Whether a user may see it; keep it to the user's claims and roles</param>
    /// <returns>These settings, so calls can be chained</returns>
    /// <exception cref="InvalidOperationException">The settings are already registered</exception>
    public ReportBuilderOptions Restrict<T>(
        Expression<Func<T, object?>> property,
        Func<ReportContext, bool> rule
    )
        where T : class
    {
        ThrowIfRegistered();
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(rule);

        var info = FilterBuilderOptions.PropertyOf(
            property,
            "The expression must be a property, such as c => c.CreditLimit",
            nameof(property)
        );

        _propertyRules.Add((typeof(T), info.Name, rule));

        return this;
    }

    /// <summary>
    /// Shows a whole class only to the users a rule allows: to everyone else, its properties, every relationship and
    /// collection that leads to it, and a root of it, are as if they did not exist.
    /// </summary>
    /// <typeparam name="T">The class (its subclasses are restricted too)</typeparam>
    /// <param name="rule">Whether a user may see it; keep it to the user's claims and roles</param>
    /// <returns>These settings, so calls can be chained</returns>
    /// <exception cref="InvalidOperationException">The settings are already registered</exception>
    public ReportBuilderOptions Restrict<T>(Func<ReportContext, bool> rule)
        where T : class
    {
        ThrowIfRegistered();
        ArgumentNullException.ThrowIfNull(rule);

        _typeRules.Add((typeof(T), rule));

        return this;
    }

    /// <summary>
    /// The roots a user may use, in the order they were added.
    /// </summary>
    /// <param name="context">The user and their request</param>
    /// <returns>The roots, such as for links to choose one</returns>
    /// <exception cref="InvalidOperationException">The settings are not registered yet</exception>
    internal IReadOnlyList<ReportRoot> Roots(ReportContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return Roots(context, AccessFor(context));
    }

    internal IReadOnlyList<ReportRoot> Roots(
        ReportContext context,
        SchemaAccess access
    ) => [.. RegisteredRoots.Where(r => IsAllowed(r, context, access))];

    IReadOnlyList<ReportRoot> RegisteredRoots =>
        _roots
        ?? throw new InvalidOperationException(
            "The report builder is not registered yet. Call services.AddReportBuilder(…) at start-up."
        );

    /// <summary>
    /// The root a key chooses, if the user may use it. A root they may not use is not found, as a key that does not
    /// exist is not.
    /// </summary>
    internal ReportRoot? Find(
        string? key,
        ReportContext context,
        SchemaAccess access
    ) =>
        RegisteredRoots.FirstOrDefault(r =>
            r.Key == key && IsAllowed(r, context, access)
        );

    /// <summary>Why a key found no root the user may use, for the log; the user is told only that it is not there.</summary>
    internal string WhyNotFound(
        string? key,
        ReportContext context,
        SchemaAccess access
    ) =>
        RegisteredRoots.FirstOrDefault(r => r.Key == key) switch
        {
            null => "there is no root with this key",
            var r when !access.AllowsType(r.Type) =>
                "its class is hidden from this user (Restrict)",
            _ => "Authorize refused this user",
        };

    static bool IsAllowed(
        ReportRoot root,
        ReportContext context,
        SchemaAccess access
    ) => access.AllowsType(root.Type) && root.IsAuthorized(context);

    /// <summary>
    /// What a user may see. Each rule is asked at most once, and only when something it covers is reached.
    /// </summary>
    internal SchemaAccess AccessFor(ReportContext context)
    {
        var answers = new Dictionary<Func<ReportContext, bool>, bool>(
            ReferenceEqualityComparer.Instance
        );

        bool Allows(Func<ReportContext, bool> rule)
        {
            if (!answers.TryGetValue(rule, out var allowed))
                answers[rule] = allowed = rule(context);

            return allowed;
        }

        return new SchemaAccess(
            type =>
                _typeRules.All(r =>
                    !r.Type.IsAssignableFrom(type) || Allows(r.Rule)
                ),
            (reachedOn, property) =>
                _propertyRules.All(r =>
                    r.Property != property.Name
                    || !r.Type.IsAssignableFrom(reachedOn)
                    || Allows(r.Rule)
                )
        );
    }

    /// <summary>
    /// The schema of a root for a user: what they may filter on, show and sort by.
    /// </summary>
    internal FilterSchema SchemaFor(ReportRoot root, SchemaAccess access) =>
        FilterSchema.For(root.Type, Filter, access);

    /// <summary>
    /// Checks every root is complete, and stops the settings from changing: they are shared by every request.
    /// </summary>
    internal void Register()
    {
        ThrowIfRegistered();

        if (_added.Count == 0)
            throw new InvalidOperationException(
                "The report builder has nothing to report on. Add a root with reports.AddRoot<T>(key, label)."
            );

        _roots = [.. _added.Select(a => a.Build())];
    }

    void ThrowIfRegistered()
    {
        if (_roots != null)
            throw new InvalidOperationException(
                "The report builder's settings can't be changed once it is registered."
            );
    }

    [GeneratedRegex(@"^[a-z][a-z0-9-]{0,39}\z")]
    private static partial Regex KeyPattern();
}
