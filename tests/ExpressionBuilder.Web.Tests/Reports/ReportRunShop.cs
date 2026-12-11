namespace ExpressionBuilder.Web.Tests.Reports;

using ExpressionBuilder.Web.Tests.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// A shop big enough to page through: 240 accounts, made from a seed, with few distinct values in most properties so
/// that sorting by them leaves many ties, in SQLite and as the same objects in memory.
/// </summary>
/// <remarks>
/// Text is upper case letters, digits and spaces, so that the database's order (binary) and .NET's (by culture)
/// agree; the guide says a report sorts text as the database does.
/// </remarks>
public sealed class ReportRunShop : IDisposable
{
    public const int Count = 240;

    readonly SqliteConnection _connection = new("Filename=:memory:");

    public ReportRunShop()
    {
        _connection.Open();

        Context = new ShopContext(
            new DbContextOptionsBuilder<ShopContext>()
                .UseSqlite(_connection)
                .Options
        );
        Context.Database.EnsureCreated();
        Context.Accounts.AddRange(Seed());
        Context.SaveChanges();
        Context.ChangeTracker.Clear();

        Accounts =
        [
            .. Context
                .Accounts.AsNoTracking()
                .AsSplitQuery()
                .Include(a => a.Home)
                .Include(a => a.Employer)
                .Include(a => a.Orders)
                    .ThenInclude(o => o.Lines),
        ];

        // One employer object for each id, as the database has, so a list in memory is the same graph
        var employers = Accounts
            .Where(a => a.Employer != null)
            .GroupBy(a => a.Employer!.Id)
            .ToDictionary(g => g.Key, g => g.First().Employer!);

        foreach (var account in Accounts.Where(a => a.Employer != null))
            account.Employer = employers[account.Employer!.Id];
    }

    public ShopContext Context { get; }

    public List<Account> Accounts { get; }

    /// <summary>
    /// The same accounts in another order, so that rows which tie on every key the user chose come in an order that
    /// is not the key's: only the tie-break on the key puts them in one.
    /// </summary>
    public List<Account> Shuffled =>
        [.. Accounts.OrderBy(a => (a.Id * 7919) % 241)];

    public void Dispose()
    {
        Context.Dispose();
        _connection.Dispose();
    }

    static List<Account> Seed()
    {
        var random = new Random(20261210);
        string[] words = ["ALDER", "BIRCH", "CEDAR", "DAMSON", "ELM", "FIR"];
        string[] cities = ["LEEDS", "YORK", "BATH", "ELY"];
        var employers = Enumerable
            .Range(1, 5)
            .Select(i => new Employer { Id = i, Name = $"EMPLOYER {6 - i}" })
            .ToList();

        return
        [
            .. Enumerable
                .Range(1, Count)
                .Select(i => new Account
                {
                    Id = i,
                    Name =
                        $"{words[random.Next(words.Length)]} {random.Next(3)}",
                    Email =
                        random.Next(4) == 0
                            ? null
                            : $"USER{random.Next(20):00}@EXAMPLE.COM",
                    Age = random.Next(5) == 0 ? null : 20 + random.Next(4),
                    Balance = random.Next(-2, 3) * 12.5m,
                    Score = random.Next(4) * 0.5,
                    Born = new DateTime(1990, 1, 1).AddDays(random.Next(4)),
                    LastSeen =
                        random.Next(3) == 0
                            ? null
                            : new DateTime(2026, 1, 1, random.Next(3), 15, 0),
                    Opens = new TimeOnly(8 + random.Next(2), 0),
                    Active = random.Next(5) != 0,
                    Verified = random.Next(3) switch
                    {
                        0 => null,
                        1 => true,
                        _ => false,
                    },
                    Tier = (Tier)random.Next(3),
                    Reference = Guid.Empty,
                    Home = new Location
                    {
                        City = cities[random.Next(cities.Length)],
                        Postcode = random.Next(2) == 0 ? null : "AB1 2CD",
                    },
                    Employer =
                        random.Next(3) == 0
                            ? null
                            : employers[random.Next(employers.Count)],
                    Orders =
                    [
                        .. Enumerable
                            .Range(0, random.Next(3))
                            .Select(o => new Order
                            {
                                Id = i * 10 + o,
                                Reference = $"R{i:000}-{o}",
                                Placed = new DateTime(2025, 1, 1).AddDays(
                                    random.Next(30)
                                ),
                                Total = random.Next(1, 5) * 10m,
                            }),
                    ],
                }),
        ];
    }
}
