namespace TopMarksDevelopment.ExpressionBuilder.Web;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

/// <summary>
/// Renders the filter builder. Use it from a view (<c>&lt;vc:filter-builder .../&gt;</c> or
/// <c>Component.InvokeAsync("FilterBuilder", ...)</c>), or through the <c>&lt;filter-builder&gt;</c>
/// tag helper, which is easier.
/// </summary>
/// <param name="defaults">The settings registered with <c>AddFilterBuilder</c></param>
public class FilterBuilderViewComponent(IOptions<FilterBuilderOptions> defaults)
    : ViewComponent
{
    /// <summary>
    /// Renders the filter builder for a class.
    /// </summary>
    /// <param name="name">The name of the hidden input that is posted, such as <c>Filter.Json</c></param>
    /// <param name="modelType">The class being filtered</param>
    /// <param name="json">The filter to start with</param>
    /// <param name="options">Settings for this one; the registered settings if omitted</param>
    /// <param name="id">The id of the element; made up if omitted</param>
    public IViewComponentResult Invoke(
        string name,
        Type modelType,
        string? json = null,
        FilterBuilderOptions? options = null,
        string? id = null
    )
    {
        options ??= defaults.Value;

        return View(
            ViewModel(name, FilterSchema.For(modelType, options), json, id)
        );
    }

    /// <summary>
    /// What the view shows for a schema that was already built, such as the report builder's schema
    /// for one user and root. Rendering <c>Components/FilterBuilder/Default</c> with it gives the same
    /// markup as <see cref="Invoke"/> gives for the class.
    /// </summary>
    /// <remarks>
    /// Internal rather than a second <c>Invoke</c>: a view component may have only one, and a public
    /// view component of its own would be API that 1.0 freezes for a caller in this assembly.
    /// </remarks>
    internal static FilterBuilderViewModel ViewModel(
        string name,
        FilterSchema schema,
        string? json = null,
        string? id = null
    ) =>
        new()
        {
            Id = id ?? "eb-" + Guid.NewGuid().ToString("N")[..8],
            Name = name,
            Json = json,
            SchemaJson = schema.ToJson(),
            // The schema's labels are the options' labels (SchemaBuilder keeps the same instance)
            Labels = schema.Labels,
        };
}
