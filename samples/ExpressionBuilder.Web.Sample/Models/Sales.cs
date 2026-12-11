namespace ExpressionBuilder.Web.Sample.Models;

using System.ComponentModel.DataAnnotations;
using TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// The orders and customers the Reports page reports on, in a database (SQLite, in memory). Each belongs to a
/// tenant: a user sees only their own tenant's.
/// </summary>
public class Customer
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string? Email { get; set; }

    public string Country { get; set; } = "";

    /// <summary>How much the customer may owe. Only Finance may see it (see Program.cs).</summary>
    [Display(Name = "Credit limit")]
    public decimal CreditLimit { get; set; }

    /// <summary>Whose customer it is: the app's rule, never the user's choice, so it is not offered.</summary>
    [FilterBuilderIgnore]
    public int TenantId { get; set; }

    public List<Order> Orders { get; set; } = [];
}

public class Order
{
    public int Id { get; set; }

    public string Reference { get; set; } = "";

    [DataType(DataType.Date)]
    public DateTime Placed { get; set; }

    public decimal Total { get; set; }

    public OrderStatus Status { get; set; }

    public string? Notes { get; set; }

    public int? CustomerId { get; set; }

    public Customer? Customer { get; set; }

    [FilterBuilderIgnore]
    public int TenantId { get; set; }

    /// <summary>A deleted order stays in the table; the database's query filter leaves it out of everything.</summary>
    [FilterBuilderIgnore]
    public bool Deleted { get; set; }
}

public enum OrderStatus
{
    Placed,
    Paid,
    Shipped,

    [Display(Name = "Cancelled by the customer")]
    Cancelled,
}
