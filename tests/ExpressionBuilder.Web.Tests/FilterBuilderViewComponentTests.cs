namespace ExpressionBuilder.Web.Tests;

using System.Text.Encodings.Web;
using ExpressionBuilder.Web.Sample.Models;
using ExpressionBuilder.Web.Tests.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// A schema that was already built (the report builder's, for one user and root) renders exactly as the
/// view component renders the class, through the real view engine of the sample app.
/// </summary>
[Collection("Operation catalog")]
public class FilterBuilderViewComponentTests(
    WebApplicationFactory<Program> factory
) : IClassFixture<WebApplicationFactory<Program>>
{
    const string Name = "Filter.Json";
    const string Id = "eb-test";
    const string Json = """{"items":[]}""";

    public static TheoryData<Type> Classes =>
        new() { typeof(Product), typeof(Person), typeof(Account) };

    [Theory(DisplayName = "A built schema renders as the class does")]
    [MemberData(nameof(Classes))]
    public async Task BuiltSchemaRendersAsTheClass(Type type)
    {
        using var scope = factory.Services.CreateScope();
        var options = scope
            .ServiceProvider.GetRequiredService<
                IOptions<FilterBuilderOptions>
            >()
            .Value;

        var fromClass = await RenderComponent(
            scope.ServiceProvider,
            new
            {
                name = Name,
                modelType = type,
                json = Json,
                id = Id,
            }
        );
        var fromSchema = await RenderView(
            scope.ServiceProvider,
            FilterBuilderViewComponent.ViewModel(
                Name,
                FilterSchema.For(type, options),
                Json,
                Id
            )
        );

        Assert.Contains("data-eb-filter-builder", fromClass);
        Assert.Equal(fromClass, fromSchema);
    }

    [Fact(DisplayName = "A built schema keeps settings of its own")]
    public async Task BuiltSchemaKeepsItsSettings()
    {
        using var scope = factory.Services.CreateScope();
        var options = new FilterBuilderOptions
        {
            MaxNavigationDepth = 1,
            Labels = new() { AddCondition = "Another rule" },
        };
        options.OperationLabels["Equal"] = "Matches";

        var fromClass = await RenderComponent(
            scope.ServiceProvider,
            new
            {
                name = Name,
                modelType = typeof(Account),
                options,
                id = Id,
            }
        );
        var fromSchema = await RenderView(
            scope.ServiceProvider,
            FilterBuilderViewComponent.ViewModel(
                Name,
                FilterSchema.For(typeof(Account), options),
                id: Id
            )
        );

        // In the markup, not only in the schema's JSON
        Assert.Contains("data-eb-add-condition>Another rule<", fromSchema);
        Assert.Contains("Matches", fromSchema);
        Assert.Equal(fromClass, fromSchema);
    }

    [Fact(DisplayName = "A built schema without an id is given one")]
    public void BuiltSchemaIsGivenAnId()
    {
        var schema = FilterSchema.For<Person>();

        var first = FilterBuilderViewComponent.ViewModel(Name, schema);
        var second = FilterBuilderViewComponent.ViewModel(Name, schema);

        Assert.Matches("^eb-[0-9a-f]{8}$", first.Id);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Same(schema.Labels, first.Labels);
        Assert.Equal(schema.ToJson(), first.SchemaJson);
    }

    static ViewContext NewViewContext(
        IServiceProvider services,
        TextWriter writer
    )
    {
        var http = new DefaultHttpContext { RequestServices = services };
        var action = new ActionContext(
            http,
            new RouteData(),
            new ActionDescriptor()
        );

        return new ViewContext(
            action,
            NullView.Instance,
            new ViewDataDictionary(
                new EmptyModelMetadataProvider(),
                new ModelStateDictionary()
            ),
            new TempDataDictionary(
                http,
                services.GetRequiredService<ITempDataProvider>()
            ),
            writer,
            new HtmlHelperOptions()
        );
    }

    /// <summary>Renders the view component for a class, as the tag helper does.</summary>
    static async Task<string> RenderComponent(
        IServiceProvider services,
        object arguments
    )
    {
        using var writer = new StringWriter();
        var helper = services.GetRequiredService<IViewComponentHelper>();
        ((IViewContextAware)helper).Contextualize(
            NewViewContext(services, writer)
        );

        var content = await helper.InvokeAsync(
            typeof(FilterBuilderViewComponent),
            arguments
        );
        content.WriteTo(writer, HtmlEncoder.Default);

        return writer.ToString();
    }

    /// <summary>Renders the view component's view with a model, as the report builder will.</summary>
    static async Task<string> RenderView(
        IServiceProvider services,
        FilterBuilderViewModel model
    )
    {
        using var writer = new StringWriter();
        var context = NewViewContext(services, writer);
        var found = services
            .GetRequiredService<ICompositeViewEngine>()
            .FindView(
                context,
                "Components/FilterBuilder/Default",
                isMainPage: false
            );
        Assert.True(found.Success, "The filter builder's view was not found");

        await found.View.RenderAsync(
            new ViewContext(
                context,
                found.View,
                new ViewDataDictionary<FilterBuilderViewModel>(
                    context.ViewData,
                    model
                ),
                writer
            )
        );

        return writer.ToString();
    }

    sealed class NullView : IView
    {
        public static readonly NullView Instance = new();

        public string Path => "";

        public Task RenderAsync(ViewContext context) => Task.CompletedTask;
    }
}
