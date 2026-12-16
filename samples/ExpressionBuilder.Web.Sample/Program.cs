using ExpressionBuilder.Web.Sample.Customisation;
using ExpressionBuilder.Web.Sample.Data;
using ExpressionBuilder.Web.Sample.Models;
using Microsoft.EntityFrameworkCore;
using TopMarksDevelopment.ExpressionBuilder.Web;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();
builder.Services.AddSingleton<ProductCatalog>();

// The orders and customers the Reports page reports on: SQLite in memory, kept for as long as the app runs
var sales = SalesDb.Open();

builder.Services.AddHttpContextAccessor();
builder.Services.AddDbContext<SalesDb>(db =>
    db.UseSqlite(sales.ConnectionString)
);

// Optional. Say what the filter builder may do; the same settings are used to draw it and to check
// what it posts. Without this the defaults apply.
builder.Services.AddFilterBuilder(options =>
{
    options.MaxConditions = 30;
    options.OperationLabels["Equal"] = "Is";
    options.OperationLabels["NotEqual"] = "Is not";

    // An operation and a manipulator of the app's own, offered by this filter builder only. They are
    // listed under their own heading, apart from the built-in ones, and a browser can only choose them by
    // name. (ManipulatorCatalog.Register and OperationCatalog.Register offer them in every builder.)
    options.AddOperation<IsWeekend>(
        new OperationDescriptor(
            "IsWeekend",
            "Is at the weekend",
            ValueArity.None,
            new HashSet<FieldKind> { FieldKind.Date, FieldKind.DateTime }
        )
    );
    options.AddManipulator(
        ManipulatorDescriptor.For<IgnorePunctuation>("Ignore punctuation")
    );
});

// Optional. What the report builder (the Reports page) can report on: each root is chosen by its key, and its rows
// come from the app's own query, with its own rules (a tenant, soft deletes) applied before the user's filter.
builder.Services.AddReportBuilder(reports =>
{
    // In memory, as the search pages use them
    reports
        .AddRoot<Product>("products", "Products")
        .Source(ctx =>
            ctx.Services.GetRequiredService<ProductCatalog>()
                .Products.AsQueryable()
        )
        .UniqueKey(p => p.Id);

    reports
        .AddRoot<Supplier>("suppliers", "Suppliers")
        .Source(ctx =>
            ctx.Services.GetRequiredService<ProductCatalog>()
                .Products.Select(p => p.Supplier)
                .OfType<Supplier>()
                .DistinctBy(s => s.Name)
                .AsQueryable()
        )
        .UniqueKey(s => s.Name);

    // In the database. The source is the user's tenant; deleted orders are left out by the database's query
    // filter, and so is another tenant's customer reached through an order
    reports
        .AddRoot<Order>("orders", "Orders")
        .Source(ctx =>
            ctx.Services.GetRequiredService<SalesDb>()
                .Orders.AsNoTracking()
                .Where(o => o.TenantId == ctx.User.Tenant())
        )
        .UniqueKey(o => o.Id);

    reports
        .AddRoot<Customer>("customers", "Customers")
        .Source(ctx =>
            ctx.Services.GetRequiredService<SalesDb>()
                .Customers.AsNoTracking()
                .Where(c => c.TenantId == ctx.User.Tenant())
        )
        .UniqueKey(c => c.Id);

    // Wherever a customer is reached (as a root, or as an order's customer), only Finance sees its credit limit
    reports.Restrict<Customer>(
        c => c.CreditLimit,
        ctx => ctx.User.IsInRole(SampleUser.Finance)
    );
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<SalesDb>().Seed();

// Stands in for signing in: who the user is comes from a cookie the Reports page sets (Sam unless it is Fran)
app.Use(
    (context, next) =>
    {
        if (context.User.Identity?.IsAuthenticated != true)
            context.User = SampleUser.For(
                context.Request.Cookies[SampleUser.Cookie]
            );

        return next(context);
    }
);

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Home/Error");

app.UseRouting();

// Serves the sample's own files and the filter builder's script and stylesheet (/_content/...), in Development
// from the build and once published from what was published
app.MapStaticAssets();
app.MapControllerRoute("default", "{controller=Products}/{action=Index}/{id?}")
    .WithStaticAssets();
app.MapRazorPages().WithStaticAssets();

app.Lifetime.ApplicationStopped.Register(sales.Dispose);

app.Run();

// Lets the tests start the app
public partial class Program;
