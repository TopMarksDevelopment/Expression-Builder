namespace TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// The text of the report builder, so it can be translated or reworded. The text of its filter is the filter
/// builder's (<see cref="FilterBuilderLabels"/>, in <see cref="ReportBuilderOptions.Filter"/>).
/// </summary>
/// <remarks>
/// These are used by the Razor view and by the script. Set them once, when you register the report builder,
/// and both pick them up.
/// </remarks>
public sealed class ReportBuilderLabels
{
    /// <summary>The name of the list of things that can be reported on, such as orders and customers.</summary>
    public string ReportOn { get; set; } = "Report on";

    /// <summary>
    /// Asked before choosing something else to report on would discard the filter's conditions.
    /// </summary>
    public string ConfirmChange { get; set; } =
        "Your conditions will be discarded. Report on something else?";

    /// <summary>Shown instead of the report builder to a user who may not use any of its roots.</summary>
    public string NoRoots { get; set; } = "There is nothing you can report on.";
}
