namespace ExpressionBuilder.Web.Sample.Data;

using ExpressionBuilder.Web.Sample.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// The sample's database. Its query filters are the app's own rules for related rows: a report's root has its scope
/// (<c>Source</c>), but an order's customer is reached through a relationship, so only a filter on the customer
/// itself keeps another tenant's customer out.
/// </summary>
public sealed class SalesDb(
    DbContextOptions<SalesDb> options,
    IHttpContextAccessor http
) : DbContext(options)
{
    /// <summary>The user's tenant, read by the query filters each time a query runs.</summary>
    public int Tenant => http.HttpContext?.User.Tenant() ?? 0;

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<Customer> Customers => Set<Customer>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder
            .Entity<Customer>()
            .HasQueryFilter(c => c.TenantId == Tenant);
        modelBuilder.Entity<Order>().HasQueryFilter(o => !o.Deleted);

        // SQLite keeps a decimal as text and can't order by it; as a double it can
        modelBuilder
            .Entity<Customer>()
            .Property(c => c.CreditLimit)
            .HasConversion<double>();
        modelBuilder
            .Entity<Order>()
            .Property(o => o.Total)
            .HasConversion<double>();
    }

    /// <summary>
    /// A database in memory that lives as long as the app: one connection is kept open, and each request's context
    /// opens its own to the same shared database.
    /// </summary>
    public static SqliteConnection Open()
    {
        var keeper = new SqliteConnection(
            $"Data Source=sales-{Guid.NewGuid():N};Mode=Memory;Cache=Shared"
        );

        keeper.Open();

        return keeper;
    }

    /// <summary>Two tenants' customers and orders, with a deleted order and an order whose customer is another tenant's.</summary>
    public void Seed()
    {
        Database.EnsureCreated();

        string[] names =
        [
            "Ashworth Cycles",
            "Brook & Sons",
            "Calder Outdoor",
            "Dale Bikes",
            "Eden Valley Sports",
            "Fell Runners",
        ];
        string[] countries = ["UK", "France", "Germany", "Spain"];

        var customers = names
            .Select(
                (name, i) =>
                    new Customer
                    {
                        Id = i + 1,
                        Name = name,
                        Email =
                            i % 3 == 0
                                ? null
                                : $"orders@{name.Split(' ')[0].ToLowerInvariant()}.example",
                        Country = countries[i % countries.Length],
                        CreditLimit = 1000m + i * 750m,
                        TenantId = 1,
                    }
            )
            .Append(
                new Customer
                {
                    Id = names.Length + 1,
                    Name = "Other Tenant Ltd",
                    Country = "UK",
                    CreditLimit = 99_999m,
                    TenantId = 2,
                }
            )
            .ToList();

        var start = new DateTime(2026, 1, 5);
        var orders = Enumerable
            .Range(1, 120)
            .Select(i => new Order
            {
                Id = i,
                Reference = $"SO-{1000 + i}",
                Placed = start.AddDays(i * 3 % 300),
                Total = Math.Round(25m + i * 37 % 900 + i % 7 * 0.25m, 2),
                Status = (OrderStatus)(i % 4),
                Notes =
                    i == 7
                        ? "<script>alert('A note is text, not markup')</script>"
                    : i % 10 == 0 ? "=HYPERLINK(\"http://example.com\")"
                    : i % 6 == 0 ? "Deliver to the back door, please"
                    : null,
                CustomerId = i % 9 == 0 ? null : (i % 6) + 1,
                TenantId = i > 110 ? 2 : 1,
                Deleted = i % 25 == 0,
            })
            .ToList();

        // Tenant 1's order for tenant 2's customer: the customer is left out by its query filter
        orders[1].CustomerId = names.Length + 1;

        Customers.AddRange(customers);
        Orders.AddRange(orders);
        SaveChanges();
    }
}
