namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Diagnostics;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>
/// What the report builder writes to the application's log, through the <see cref="ILoggerFactory"/> of the
/// request's services: why a report was refused (which the user is not told), and an entry for every page and
/// download. Neither ever holds a value from the filter.
/// </summary>
static class ReportLog
{
    /// <summary>The category of every entry, for an application to filter on.</summary>
    internal const string Category =
        "TopMarksDevelopment.ExpressionBuilder.Web.Reports";

    internal static readonly EventId Refused = new(1, "ReportRefused");
    internal static readonly EventId Ran = new(2, "ReportRun");

    /// <summary>The most of a posted name (a root's key or a path) that is written; the rest is cut.</summary>
    const int MaxName = 100;

    internal static ILogger For(ReportContext context) =>
        context.Services.GetService<ILoggerFactory>()?.CreateLogger(Category)
        ?? NullLogger.Instance;

    /// <summary>
    /// Identifies a definition in the log without holding it (it can contain values): the first 16 hexadecimal
    /// digits of the SHA-256 of what was posted. The same report posted again has the same id.
    /// </summary>
    internal static string Id(string? json) =>
        Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(json ?? ""))
        )[..16];

    /// <summary>Who ran it: the user's identifier claim, else their name.</summary>
    internal static string? UserId(ReportContext context) =>
        context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
        ?? context.User.Identity?.Name;

    internal static void Refusal(
        ILogger logger,
        LogLevel level,
        string reportId,
        ReportContext context,
        string? root,
        string part,
        string? name,
        string reason
    )
    {
        if (!logger.IsEnabled(level))
            return;

        logger.Log(
            level,
            Refused,
            "Report {ReportId} refused for user {UserId} on root {Root}: {Part} {Name}: {Reason}",
            reportId,
            UserId(context),
            Shorten(root),
            part,
            Shorten(name),
            reason
        );
    }

    internal static void Run(
        ILogger logger,
        ReportPlan plan,
        string kind,
        int? page,
        long rows,
        long started,
        bool completed
    )
    {
        if (!logger.IsEnabled(LogLevel.Information))
            return;

        logger.Log(
            LogLevel.Information,
            Ran,
            "Report {ReportId} run by user {UserId} on root {Root}: {Kind} {Page}, {Rows} rows in {DurationMs} ms, completed {Completed}",
            plan.Id,
            UserId(plan.Context),
            plan.Root.Key,
            kind,
            page,
            rows,
            Math.Round(Stopwatch.GetElapsedTime(started).TotalMilliseconds, 1),
            completed
        );
    }

    /// <summary>
    /// A posted name as it is logged: cut short, and with control characters replaced so that it can't start a
    /// line of its own in a text log.
    /// </summary>
    static string? Shorten(string? text)
    {
        if (text == null)
            return null;

        var shown = text.Length <= MaxName ? text : text[..MaxName] + "…";

        return string.Create(shown.Length, shown, static (span, from) =>
        {
            for (var i = 0; i < from.Length; i++)
                span[i] = char.IsControl(from[i]) ? '?' : from[i];
        });
    }
}
