namespace Microsoft.Extensions.DependencyInjection;

using TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// Registers the report builder.
/// </summary>
public static class ReportBuilderServiceCollectionExtensions
{
    /// <summary>
    /// Registers what can be reported on, and who may see what. The settings are checked here, so a mistake in
    /// them (a root with no source or key, a key used twice) stops the application at start-up.
    /// </summary>
    /// <example>
    /// <code>
    /// services.AddReportBuilder(reports =>
    /// {
    ///     reports.AddRoot&lt;Order&gt;("orders", "Orders")
    ///         .Source(ctx => ctx.Services.GetRequiredService&lt;ShopDb&gt;().Orders.AsNoTracking())
    ///         .UniqueKey(o => o.Id);
    ///
    ///     reports.Restrict&lt;Customer&gt;(c => c.CreditLimit, ctx => ctx.User.IsInRole("Finance"));
    /// });
    /// </code>
    /// </example>
    /// <param name="services">The services</param>
    /// <param name="configure">Adds the roots and rules</param>
    /// <returns>The services, so calls can be chained</returns>
    /// <exception cref="InvalidOperationException">
    /// A root is not complete, there are no roots, or the report builder is already registered
    /// </exception>
    public static IServiceCollection AddReportBuilder(
        this IServiceCollection services,
        Action<ReportBuilderOptions> configure
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        if (services.Any(s => s.ServiceType == typeof(ReportBuilderOptions)))
            throw new InvalidOperationException(
                "The report builder is already registered. Add every root in one call to AddReportBuilder."
            );

        var reports = new ReportBuilderOptions();

        configure(reports);
        reports.Register();

        return services.AddSingleton(reports);
    }
}
