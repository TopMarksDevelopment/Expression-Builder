namespace ExpressionBuilder.Web.Tests.Reports;

using ExpressionBuilder.Web.Tests.Models;
using Microsoft.Extensions.DependencyInjection;
using TopMarksDevelopment.ExpressionBuilder.Web;
using static ExpressionBuilder.Web.Tests.Reports.ReportSetup;

/// <summary>
/// Registering roots: every mistake throws while the application starts (in <c>AddReportBuilder</c>), with a message
/// that says what to do, rather than on the first request.
/// </summary>
[Collection("Operation catalog")]
public class ReportRegistrationTests
{
    static Exception Registering(Action<ReportBuilderOptions> configure) =>
        Record.Exception(() =>
            new ServiceCollection().AddReportBuilder(configure)
        ) ?? throw new Xunit.Sdk.XunitException("Registering did not throw");

    static ReportRootBuilder<Account> Complete(
        ReportBuilderOptions reports,
        string key = "accounts"
    ) =>
        reports
            .AddRoot<Account>(key, "Accounts")
            .Source(_ => Enumerable.Empty<Account>().AsQueryable())
            .UniqueKey(a => a.Id);

    [Fact(
        DisplayName = "A key used twice throws, and says each root needs its own"
    )]
    public void DuplicateKey()
    {
        var error = Registering(r =>
        {
            Complete(r);
            Complete(r);
        });

        Assert.IsType<ArgumentException>(error);
        Assert.Contains(
            "already a report root with the key \"accounts\"",
            error.Message
        );
    }

    [Theory(
        DisplayName = "A malformed key throws, and says what a key looks like"
    )]
    [InlineData("")]
    [InlineData("Accounts")]
    [InlineData("1accounts")]
    [InlineData("-accounts")]
    [InlineData("accounts!")]
    [InlineData("my accounts")]
    [InlineData("accounts\n")]
    [InlineData("System.String")]
    [InlineData("abcdefghijabcdefghijabcdefghijabcdefghija")]
    public void MalformedKey(string key)
    {
        var error = Registering(r => Complete(r, key));

        Assert.IsType<ArgumentException>(error);
        Assert.Contains("lower-case letter", error.Message);
    }

    [Fact(DisplayName = "The longest key (40 characters) is accepted")]
    public void LongestKey() =>
        new ServiceCollection().AddReportBuilder(r =>
            Complete(r, "a" + new string('-', 38) + "z")
        );

    [Fact(
        DisplayName = "A root with no source throws, and says to call Source"
    )]
    public void MissingSource()
    {
        var error = Registering(r =>
            r.AddRoot<Account>("accounts", "Accounts").UniqueKey(a => a.Id)
        );

        Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("\"accounts\" has no source", error.Message);
        Assert.Contains(".Source(", error.Message);
    }

    [Fact(
        DisplayName = "A root with no unique key throws, and says to call UniqueKey"
    )]
    public void MissingKey()
    {
        var error = Registering(r =>
            r.AddRoot<Account>("accounts", "Accounts")
                .Source(_ => Enumerable.Empty<Account>().AsQueryable())
        );

        Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("\"accounts\" has no unique key", error.Message);
        Assert.Contains(".UniqueKey(", error.Message);
    }

    [Fact(DisplayName = "A key that is not a property throws")]
    public void KeyNotAProperty()
    {
        var error = Registering(r =>
            r.AddRoot<Account>("accounts", "Accounts").UniqueKey(a => a.Id + 1)
        );

        Assert.IsType<ArgumentException>(error);
        Assert.Contains("must be a property", error.Message);
    }

    [Fact(
        DisplayName = "A root that is not a class of the application's throws"
    )]
    public void NotAClass()
    {
        var text = Registering(r => r.AddRoot<string>("text", "Text"));
        var list = Registering(r => r.AddRoot<List<Account>>("lists", "Lists"));

        Assert.IsType<ArgumentException>(text);
        Assert.IsType<ArgumentException>(list);
        Assert.Contains("must be a class of the application's", text.Message);
    }

    [Fact(DisplayName = "A label is required")]
    public void MissingLabel() =>
        Assert.IsType<ArgumentException>(
            Registering(r => r.AddRoot<Account>("accounts", " "))
        );

    [Fact(DisplayName = "No roots at all throws, and says to add one")]
    public void NoRoots() =>
        Assert.Contains("AddRoot", Registering(_ => { }).Message);

    [Fact(
        DisplayName = "Registering twice throws, rather than one quietly winning"
    )]
    public void RegisteredTwice()
    {
        var services = new ServiceCollection().AddReportBuilder(r =>
            Complete(r)
        );
        var error = Record.Exception(() =>
            services.AddReportBuilder(r => Complete(r, "other"))
        );

        Assert.IsType<InvalidOperationException>(error);
    }

    [Fact(DisplayName = "The settings can't be changed once registered")]
    public void FrozenOnceRegistered()
    {
        var reports = Services(new MemoryData(new Shop())).Options();

        Assert.Throws<InvalidOperationException>(() =>
            Complete(reports, "more")
        );
        Assert.Throws<InvalidOperationException>(() =>
            reports.Restrict<Account>(_ => false)
        );
        Assert.Throws<InvalidOperationException>(() =>
            reports.Restrict<Account>(a => a.Name, _ => false)
        );
    }

    [Fact(DisplayName = "A restricted property must be a property")]
    public void RestrictNotAProperty() =>
        Assert.IsType<ArgumentException>(
            Registering(r => r.Restrict<Account>(a => a.Name.Length, _ => true))
        );

    [Fact(
        DisplayName = "Checking a report without registering says to register"
    )]
    public void NotRegistered()
    {
        var context = new ReportContext(
            User(),
            new ServiceCollection().BuildServiceProvider()
        );

        var error = Assert.Throws<InvalidOperationException>(() =>
            context.Post(Report("accounts"))
        );

        Assert.Contains("AddReportBuilder", error.Message);
    }

    [Fact(
        DisplayName = "A user is offered only the roots they may use, in order"
    )]
    public void RootsForAUser()
    {
        var services = Services(new MemoryData(new Shop()));

        string[] Keys(params string[] roles) =>
            [
                .. services
                    .Options()
                    .Roots(services.As(roles))
                    .Select(r => r.Key),
            ];

        Assert.Equal(["accounts"], Keys());
        Assert.Equal(["accounts", "orders"], Keys(Sales));
        // Employers are a class only HR may see, so the root is theirs alone
        Assert.Equal(["accounts", "employers"], Keys(HR));
        Assert.Equal(["accounts", "orders", "employers"], Keys(Sales, HR));
        Assert.Equal(
            "Accounts",
            services.Options().Roots(services.As()).Single().Label
        );
    }

    [Theory(
        DisplayName = "An unknown key and a root the user may not use get exactly the same refusal"
    )]
    [InlineData("orders")] // Authorize says no
    [InlineData("employers")] // the class is restricted
    public void UnknownAndNotAllowedAreTheSame(string notAllowed)
    {
        var context = Services(new MemoryData(new Shop())).As();

        var refused = context.Post(Report(notAllowed)).Errors;
        var unknown = context.Post(Report("nothing-here")).Errors;
        var missing = context
            .Post(
                Serialize(
                    new
                    {
                        version = 2,
                        filter = new
                        {
                            type = "group",
                            items = Array.Empty<object>(),
                        },
                    }
                )
            )
            .Errors;

        Assert.Equal(unknown, refused);
        Assert.Equal(unknown, missing);
        Assert.Equal(
            [
                new FilterBuildError(
                    "root",
                    "That is not something that can be reported on."
                ),
            ],
            refused
        );
    }

    [Fact(DisplayName = "A user who may use a root gets a plan for it")]
    public void AllowedRoot()
    {
        var plan = Services(new MemoryData(new Shop()))
            .As(Sales)
            .Plan(Report("orders"));

        Assert.Equal("orders", plan.Root.Key);
        Assert.Equal("Orders", plan.Root.Label);
    }

    [Fact(
        DisplayName = "Each rule is asked at most once for a schema, however often it is reached"
    )]
    public void RulesAskedOnce()
    {
        var asked = 0;
        var services = Services(new MemoryData(new Shop()), r =>
        {
            Configure(r);
            // A rule on every class: reached by every root and every relationship
            r.Restrict<object>(_ =>
            {
                asked++;
                return true;
            });
        });

        services.As(Finance).Plan(Report("accounts"));

        Assert.Equal(1, asked);
    }
}
