namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Security.Claims;

/// <summary>
/// Who is asking for a report, and the services of their request. The report builder's rules (
/// <see cref="ReportRootBuilder{T}.Source"/>, <see cref="ReportRootBuilder{T}.Authorise"/> and
/// <see cref="ReportBuilderOptions.Restrict{T}(Func{ReportContext, bool})"/>) are given it.
/// </summary>
/// <example>
/// <code>
/// var context = new ReportContext(User, HttpContext.RequestServices);
/// </code>
/// </example>
public sealed class ReportContext
{
    /// <summary>
    /// Makes the context of one request.
    /// </summary>
    /// <param name="user">The user, such as <c>HttpContext.User</c></param>
    /// <param name="services">The request's services, such as <c>HttpContext.RequestServices</c></param>
    public ReportContext(ClaimsPrincipal user, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(services);

        User = user;
        Services = services;
    }

    /// <summary>
    /// The user.
    /// </summary>
    public ClaimsPrincipal User { get; }

    /// <summary>
    /// The request's services, for a root's source to find its <c>DbContext</c> in.
    /// </summary>
    public IServiceProvider Services { get; }
}
