namespace TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// The outcome of checking a posted report.
/// </summary>
public sealed class ReportBuildResult
{
    internal ReportBuildResult(
        ReportPlan? plan,
        IReadOnlyList<FilterBuildError> errors
    )
    {
        Plan = plan;
        Errors = errors;
    }

    /// <summary>
    /// The report, if there were no errors.
    /// </summary>
    public ReportPlan? Plan { get; }

    /// <summary>
    /// What is wrong with the posted report. Empty if it was fine.
    /// </summary>
    /// <remarks>
    /// A root or a property that the user may not use gets the same message as one that does not exist.
    /// </remarks>
    public IReadOnlyList<FilterBuildError> Errors { get; }

    /// <summary>
    /// Whether the report was checked and can be run.
    /// </summary>
    public bool Succeeded => Plan != null;
}
