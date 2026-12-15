using Consumer.Models;
using TopMarksDevelopment.ExpressionBuilder.Web;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages();

// Two classes to report on, so choosing one changes what the filter offers
builder.Services.AddReportBuilder(reports =>
{
    reports
        .AddRoot<Product>("products", "Products")
        .Source(_ => Product.All.AsQueryable())
        .UniqueKey(p => p.Id);

    reports
        .AddRoot<Maker>("makers", "Makers")
        .Source(_ => Maker.All.AsQueryable())
        .UniqueKey(m => m.Name);
});

var app = builder.Build();

// As strict as a site can reasonably be: nothing inline, nothing from anywhere else
app.Use(
    async (context, next) =>
    {
        context.Response.Headers.ContentSecurityPolicy =
            "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; "
            + "connect-src 'self'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";

        await next();
    }
);

// The older way of serving static files, which is what many apps still have
app.UseStaticFiles();
app.UseRouting();
app.MapRazorPages();

app.Run();
