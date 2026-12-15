namespace ExpressionBuilder.Web.Tests.Reports;

using System.Collections;
using ExpressionBuilder.Web.Tests.Models;
using TopMarksDevelopment.ExpressionBuilder.Web;
using static ExpressionBuilder.Web.Tests.Reports.ReportSetup;
using static ExpressionBuilder.Web.Tests.TestData;

/// <summary>
/// The schema of a root, built for a user, is the one gate: what a user may not see is not in it, wherever it is
/// reached from, and a post that names it is refused as if it did not exist.
/// </summary>
[Collection("Operation catalog")]
public class ReportSchemaTests
{
    static readonly IServiceProvider Services = ReportSetup.Services(
        new MemoryData(new Shop())
    );

    static FilterSchema SchemaFor(string key, string[] roles)
    {
        var reports = Services.Options();
        var context = Services.As(roles);
        var access = reports.AccessFor(context);
        var root = reports.Find(key, context, access);

        Assert.NotNull(root);

        return reports.SchemaFor(root, access);
    }

    public static TheoryData<string, string[]> RootsAndUsers()
    {
        var data = new TheoryData<string, string[]>();

        foreach (var roles in Users)
        foreach (
            var root in Services
                .Options()
                .Roots(Services.As(roles))
                .Select(r => r.Key)
        )
            data.Add(root, roles);

        return data;
    }

    [Theory(
        DisplayName = "Every field of every class a root reaches is offered if and only if the user may see it"
    )]
    [MemberData(nameof(RootsAndUsers))]
    public void OfferedIfAndOnlyIfAllowed(string key, string[] roles)
    {
        var reports = Services.Options();
        var type = reports
            .Roots(Services.As(roles))
            .Single(r => r.Key == key)
            .Type;

        // Everything the class offers anyone, beside what this user is offered
        var everything = FilterSchema.For(type, reports.Filter);
        var forUser = SchemaFor(key, roles);
        var compared = 0;

        void Compare(
            string allId,
            string userId,
            Type clr,
            string where,
            HashSet<string> seen
        )
        {
            if (!seen.Add(allId))
                return;

            var userFields = forUser
                .Types[userId]
                .Fields.ToDictionary(f => f.Path);

            foreach (var field in everything.Types[allId].Fields)
            {
                var path = where + "/" + field.Path;
                var target = TargetOf(clr, field);
                var expected =
                    (field.Path.Length == 0 || Sees(clr, field.Path, roles))
                    && (target == null || SeesType(target, roles));

                compared++;
                Assert.True(
                    expected == userFields.ContainsKey(field.Path),
                    $"{path} for [{string.Join(", ", roles)}]: expected {(expected ? "offered" : "hidden")}"
                );

                if (
                    expected
                    && target != null
                    && field.ItemType != null
                    && userFields[field.Path].ItemType is { } next
                )
                    Compare(field.ItemType, next, target, path, seen);
            }

            // Nothing is offered that is not offered to everyone
            Assert.All(userFields.Keys, p =>
                Assert.Contains(everything.Types[allId].Fields, f =>
                    f.Path == p
                )
            );
        }

        Compare(everything.Root, forUser.Root, type, key, []);

        // At least every field of the root was compared
        Assert.True(compared >= everything.Types[everything.Root].Fields.Count);
    }

    [Theory(
        DisplayName = "Every value of every class a root reaches through relationships is accepted as a column and a sort if and only if the user may see it"
    )]
    [MemberData(nameof(RootsAndUsers))]
    public void ColumnsAndSortIfAndOnlyIfAllowed(string key, string[] roles)
    {
        var reports = Services.Options();
        var type = reports
            .Roots(Services.As(roles))
            .Single(r => r.Key == key)
            .Type;
        var everything = FilterSchema.For(type, reports.Filter);
        var context = Services.As(roles);
        var tried = 0;

        // Every path to a value that anyone could be offered, with whether this user may see each step on the way,
        // worked out from the rules (Sees, SeesType) and not from the schema built for the user
        void Walk(
            string typeId,
            Type clr,
            string prefix,
            bool visible,
            int depth
        )
        {
            foreach (var field in everything.Types[typeId].Fields)
            {
                var path =
                    prefix.Length == 0 ? field.Path : prefix + "." + field.Path;
                var target = TargetOf(clr, field);
                var seen =
                    visible
                    && Sees(clr, field.Path, roles)
                    && (target == null || SeesType(target, roles));

                if (field.Kind == FieldKind.Object)
                {
                    if (target != null && depth < everything.MaxNavigationDepth)
                        Walk(field.ItemType!, target, path, seen, depth + 1);

                    continue;
                }

                if (field.Kind == FieldKind.Collection)
                    continue;

                var result = context.Post(Shown(key, [path], (path, "Desc")));

                tried++;
                Assert.True(
                    seen == result.Succeeded,
                    $"{key}/{path} for [{string.Join(", ", roles)}]: expected {(seen ? "accepted" : "refused")}; {string.Join("; ", result.Errors)}"
                );

                if (seen)
                {
                    Assert.Equal(
                        path,
                        Assert.Single(result.Plan!.Columns).Path
                    );
                    Assert.Equal(
                        path,
                        Assert.Single(result.Plan.Sort).Field.Path
                    );
                }
                else
                    Assert.Equal(
                        ["columns[0]", "sort[0]"],
                        result.Errors.Select(e => e.Path)
                    );
            }
        }

        Walk(everything.Root, type, "", true, 1);

        Assert.True(tried > 0);
    }

    /// <summary>The class a relationship or a collection leads to, if it is one of the application's.</summary>
    static Type? TargetOf(Type owner, FieldSchema field)
    {
        if (
            field.Path.Length == 0
            || field.Kind is not (FieldKind.Object or FieldKind.Collection)
        )
            return null;

        var type = owner.GetProperty(field.Path)!.PropertyType;

        if (field.Kind == FieldKind.Collection)
            type = type.GetInterfaces()
                .Append(type)
                .First(i =>
                    i.IsGenericType
                    && i.GetGenericTypeDefinition() == typeof(IEnumerable<>)
                )
                .GetGenericArguments()[0];

        return
            type.Namespace?.StartsWith(
                "ExpressionBuilder",
                StringComparison.Ordinal
            ) == true
            ? type
            : null;
    }

    [Fact(
        DisplayName = "A restricted class is hidden through a relationship and a collection"
    )]
    public void TypeRuleThroughNavigation()
    {
        var accounts = SchemaFor("accounts", []);
        var orders = SchemaFor("orders", [Sales]);

        Assert.Null(accounts.FindField(accounts.Root, "Employer"));
        Assert.Null(accounts.FindField(accounts.Root, "Employer.Name"));
        Assert.Null(orders.FindField(orders.Root, "Lines"));

        var hr = SchemaFor("accounts", [HR]);

        Assert.NotNull(hr.FindField(hr.Root, "Employer.Name"));
    }

    public static TheoryData<
        string,
        string,
        string,
        string
    > RestrictedConditions() =>
        new()
        {
            // root, who may, what is posted, the name in the message
            {
                "accounts",
                Finance,
                Report("accounts", Cond("Balance", "GreaterThan", ["1"])),
                "Balance"
            },
            {
                "accounts",
                Finance,
                Report(
                    "accounts",
                    Group(
                        [Cond("Total", "GreaterThan", ["1"])],
                        collection: "Orders"
                    )
                ),
                "Total"
            },
            {
                "orders",
                Finance,
                Report("orders", Cond("Total", "GreaterThan", ["1"])),
                "Total"
            },
            {
                "accounts",
                HR,
                Report("accounts", Cond("Employer.Name", "Equal", ["x"])),
                "Employer.Name"
            },
            {
                "employers",
                HR,
                Report("employers", Cond("Name", "Equal", ["x"])),
                ""
            },
            {
                "orders",
                Warehouse,
                Report(
                    "orders",
                    Group([Cond("Sku", "Equal", ["x"])], collection: "Lines")
                ),
                "Lines"
            },
        };

    [Theory(
        DisplayName = "Every restricted property in a condition is refused for a user without the role, and works with it"
    )]
    [MemberData(nameof(RestrictedConditions))]
    public void RestrictedPropertyInACondition(
        string root,
        string role,
        string json,
        string name
    )
    {
        // Sales, so that the orders root itself may be used
        var refused = Services.As(Sales).Post(json);
        var allowed = Services.As(Sales, role).Post(json);

        Assert.False(refused.Succeeded);
        Assert.True(allowed.Succeeded, string.Join("; ", allowed.Errors));
        Assert.Equal(root, allowed.Plan!.Root.Key);

        if (name.Length > 0)
            Assert.Contains(refused.Errors, e =>
                e.Message.Contains($"\"{name}\"")
            );
    }

    [Fact(
        DisplayName = "A hidden property gets the message a property that does not exist gets"
    )]
    public void HiddenAndMissingAreTheSame()
    {
        var context = Services.As();

        var hidden = context
            .Post(Report("accounts", Cond("Balance", "Equal", ["1"])))
            .Errors;
        var missing = context
            .Post(Report("accounts", Cond("Balanze", "Equal", ["1"])))
            .Errors;
        var hiddenType = context
            .Post(Report("accounts", Cond("Employer.Name", "Equal", ["1"])))
            .Errors;
        var missingType = context
            .Post(Report("accounts", Cond("Employez.Name", "Equal", ["1"])))
            .Errors;

        Assert.Equal(
            missing.Select(e => (e.Path, e.Message.Replace("Balanze", "?"))),
            hidden.Select(e => (e.Path, e.Message.Replace("Balance", "?")))
        );
        Assert.Equal(
            missingType.Select(e =>
                (e.Path, e.Message.Replace("Employez", "?"))
            ),
            hiddenType.Select(e => (e.Path, e.Message.Replace("Employer", "?")))
        );
        Assert.Equal("filter.items[0]", Assert.Single(hidden).Path);
    }

    [Fact(
        DisplayName = "A hidden property is absent from every root that reaches it"
    )]
    public void RuleFollowsTheType()
    {
        // Order.Total: as the orders root, and through accounts' collection of orders
        var orders = SchemaFor("orders", [Sales]);
        var accounts = SchemaFor("accounts", [Sales]);
        var accountOrders = accounts
            .FindField(accounts.Root, "Orders")!
            .ItemType!;

        Assert.Null(orders.FindField(orders.Root, "Total"));
        Assert.Null(accounts.FindField(accountOrders, "Total"));
        Assert.NotNull(accounts.FindField(accountOrders, "Reference"));
    }

    [Fact(
        DisplayName = "FilterBuilderIgnore and Exclude beat a rule that allows"
    )]
    public void IgnoreBeatsPermission()
    {
        var services = ReportSetup.Services(new MemoryData(new Shop()), r =>
        {
            r.AddRoot<Person>("people", "People")
                .Source(_ => People().AsQueryable())
                .UniqueKey(p => p.Id);
            r.Filter.Exclude<Person>(p => p.Name);
            r.Restrict<Person>(p => p.Secret, _ => true);
            r.Restrict<Person>(p => p.Name, _ => true);
        });
        var reports = services.Options();
        var context = services.As();
        var access = reports.AccessFor(context);
        var schema = reports.SchemaFor(
            reports.Find("people", context, access)!,
            access
        );

        Assert.Null(schema.FindField(schema.Root, "Secret"));
        Assert.Null(schema.FindField(schema.Root, "Name"));
        Assert.False(
            context
                .Post(Report("people", Cond("Secret", "Equal", ["x"])))
                .Succeeded
        );
        Assert.False(
            context
                .Post(Report("people", Cond("Name", "Equal", ["x"])))
                .Succeeded
        );
    }

    [Fact(
        DisplayName = "A root with no rules has exactly the schema of FilterSchema.For, and of the script's fixture"
    )]
    public void NoRulesIsTheSameSchema()
    {
        var services = ReportSetup.Services(new MemoryData(new Shop()), r =>
        {
            r.AddRoot<Person>("people", "People")
                .Source(_ => People().AsQueryable())
                .UniqueKey(p => p.Id);
            // Rules on other classes change nothing for this one
            Configure(r);
        });
        var reports = services.Options();
        var context = services.As();
        var access = reports.AccessFor(context);
        var json = reports
            .SchemaFor(reports.Find("people", context, access)!, access)
            .ToJson();

        Assert.Equal(FilterSchema.For<Person>().ToJson(), json);
        Assert.Equal(
            SchemaContractTests.Normalise(
                File.ReadAllText(SchemaContractTests.FixturePath())
            ),
            SchemaContractTests.Normalise(SchemaContractTests.Format(json))
        );
    }
}
