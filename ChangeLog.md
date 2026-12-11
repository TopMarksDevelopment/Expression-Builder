<!--
Guiding Principles
- Changelogs are for humans, not machines.
- There should be an entry for every single version.
- The same types of changes should be grouped.
- Versions and sections should be linkable.
- The latest version comes first.
- The release date of each version is displayed.
- Mention whether you follow Semantic Versioning.

Types of changes
- Added for new features.
- Changed for changes in existing functionality.
- Deprecated for soon-to-be removed features.
- Removed for now removed features.
- Fixed for any bug fixes.
- Security in case of vulnerabilities.
- Breaking changes for break in new revision
- Other for notable changes that do not effect the functionality
 -->

# Changelog

All notable changes to this project will be documented in this file.

## [Unreleased]

<small>[Compare to the latest release][comp:unreleased]</small>

### Package: TopMarksDevelopment.ExpressionBuilder.Core

#### Changed

-   `protobuf-net` is updated to 3.4.51

### Package: TopMarksDevelopment.ExpressionBuilder.Web

#### Added

-   The first part of the report builder: a user can filter one of several classes the app registers, checked for that user. See [docs/report-builder.md](docs/report-builder.md)
    -   `services.AddReportBuilder(reports => …)` registers what can be reported on, and checks it at start-up: a root with no source or key, a key that is malformed or used twice, or a class that is not the app's stops the app from starting
    -   `ReportBuilderOptions`: `AddRoot<T>(key, label)`; `Restrict<T>(property, rule)` and `Restrict<T>(rule)`, which hide a property, or a whole class and everything that leads to it, from users a rule does not allow, wherever the class is reached; `Filter`, the filter's settings (30 conditions at most); and `Roots(context)`, the roots a user may use
    -   `ReportRootBuilder<T>`: `Source(ctx => query)` (required: the app's own scope, always applied first), `Key(x => x.Id)` (required) and `Authorise(ctx => …)`
    -   `ReportRoot` (`Key`, `Label`), `ReportContext` (the user and the request's services)
    -   `ReportBuilderModel` (`Json`, `Build(context)`), `ReportBuildResult` (`Plan`, `Errors`, `Succeeded`) and `ReportPlan` (`Root`, `Source()`: the root's query with the user's filter as a `Where` of its own, always for the context the plan was built with, so a plan can't be run for another user)
    -   The posted report is a version 2 document (`version`, `root`, `filter`). Unlike version 1, a member it does not understand, at any level, refuses it, as do a member given twice and a `$type`. A root the user may not use is refused as one that does not exist, and a hidden property as a missing one
-   The report builder's root picker: `<report-builder for="Report" />` shows the roots the user may use as links that choose one (`?root=key`), and the filter builder for the chosen root with only what that user may see. A `?root=` they may not use shows their first root, as one that does not exist does. Its script (`report-builder.js`, loaded only by a page with a report builder) posts the report and asks before a change of root discards its conditions, columns or sort. The sample app has a Reports page over two classes
    -   `ReportBuilderTagHelper` (`for`, `include-assets`)
    -   `ReportBuilderViewModel`, the model of its view (`Views/Shared/ReportBuilder/Default.cshtml`), which an app can replace as it can the filter builder's
    -   `ReportBuilderLabels` (`ReportOn`, `ConfirmChange`, `NoRoots`) and `ReportBuilderOptions.Labels`, for its text
-   The report builder's columns and sort: a user chooses the columns of a report, in order, and up to three properties to sort it by, each with the filter builder's path picker, and each checked through the schema built for that user, as the filter is. Columns are reordered with move up and move down buttons, and every change can be made with the keyboard alone. The sample app's Reports page shows the chosen columns, sorted
    -   The posted report gains `columns` (`[{ "field": "Customer.Name" }]`, at least one) and `sort` (`[{ "field": "Placed", "direction": "Desc" }]`, optional). A column or sort key must be a value the user may see (not a relationship or a collection, nor a path through one); anything else gets the message a missing property gets. Duplicates, and more than the limits allow, are refused
    -   `ReportPlan.Columns` (the schema's `FieldSchema` of each column: its path, label and kind) and `ReportPlan.Sort` (a `ReportSort` for each key: `Field` and `Direction`, a `ListSortDirection`), for an app's own projection
    -   `ReportBuilderOptions.MaxColumns` (25) and `MaxSorts` (3)
    -   `ReportBuilderViewModel.Json` (the posted report, so its columns and sort are shown again), `MaxColumns` and `MaxSorts`
    -   `ReportBuilderLabels`: `Columns`, `ColumnField`, `AddColumn`, `MoveUp`, `MoveDown`, `RemoveColumn`, `ColumnLimit`, `ColumnAdded`, `ColumnRemoved`, `ColumnMoved`, `Sort`, `SortField`, `AddSort`, `Ascending`, `Descending`, `SortDirection`, `RemoveSort`, `SortLimit`, `SortAdded` and `SortRemoved`

-   Running a report: a page of its results, a total, and a download as a CSV file, each composed by the library for the user the report was checked for and run by the app (such as with `ToListAsync`), so the library still does not depend on a database. The sample app's Reports page runs reports over EF Core and SQLite, with a tenant's scope, a soft delete, a column only Finance may see and an order whose customer is another tenant's
    -   `ReportPlan.Compose()` → `ReportQuery`: `Page` (the posted page, in the user's order then the root's key, with one row more if there is another), `Matching` (to count) and `Export` (every row, in order), each an `IQueryable<object?[]>` of only the chosen columns; `LinkToken(token)` (the page's time limit); `ToPage(rows, total)`; `CheckExport(count)`, which refuses a download over the limit before anything is sent; and `Csv(rows)`, an `IActionResult` that streams the file
    -   `ReportPage`: `Number`, `FirstRow`, `Columns`, `Rows`, `Text` (each cell as text to show), `HasMore`, `Next` and `Total`
    -   The CSV file is RFC 4180, UTF-8 with a byte order mark, with ISO 8601 dates, invariant numbers and enum labels; a text cell that starts with `=`, `+`, `-`, `@`, a tab or a carriage return starts with `'`, so a spreadsheet does not read it as a formula; it is named after the root and the date, and sent as an attachment with `nosniff`, typed `application/octet-stream` so that every browser downloads it (WebKit shows `text/csv` in the page, even as an attachment)
    -   `ReportBuilderModel.Page`, posted by the pager; a report must have at least one column
    -   `ReportBuilderOptions`: `PageSize` (50), `MaxOffset` (10,000), `PageTimeLimit` (30 s), `MaxExportRows` (50,000), `ExportTimeLimit` (120 s), `CsvByteOrderMark` (on) and `RefusalLogLevel` (`Warning`); `ReportRootBuilder<T>.RequireFilter()`
    -   `<report-builder>` gains `results` (a `ReportPage` to show, with a pager of submit buttons) and `download-action` (where *Download CSV* posts), and draws a *Run* button; `ReportBuilderViewModel` gains `PageName`, `DownloadAction` and `Results`
    -   `ReportBuilderLabels`: `Run`, `Download`, `Results`, `RowsShown`, `RowsShownOfTotal`, `NoRows`, `Pages`, `PreviousPage`, `NextPage`, `MoreRows` and `ExportTooLarge`
-   The report builder logs, through the request's `ILoggerFactory` (category `TopMarksDevelopment.ExpressionBuilder.Web.Reports`): why a report was refused (which root or property, where and why; the user is told only that it is not available), and each page and download (the root, the user, a hash of the report, the rows and the time taken). Never a value of a filter

#### Changed

-   `FilterBuilderLabels.AddCondition`, `AddGroup`, `RemoveGroup` and `Connector` are now formats: `{0}` is the name of the group (`Add condition to {0}`, `Add group to {0}`, `Remove {0}`) or, for `Connector`, of the item it follows (`How {0} connects to the next`). An app that sets its own text keeps working, but its buttons and connectors do not say which group or item they belong to until the text has a `{0}`
-   The script now writes the text of a group's `remove-group`, `add-condition` and `add-group` buttons, as it does the group's heading, so a customised view's text for them is replaced by the label
-   A group in brackets is headed by its number (`Group 2`), and a collection's group is named with the choice of any or every item (`Every item of Reviews where`), renamed when that changes
-   The path above a condition's property list is no longer labelled `Property` in the view; its buttons say where each one goes

#### Fixed

-   Controls in different groups had the same name, so a screen reader's list of elements, the VoiceOver rotor and voice control ("click Remove condition 1") could not tell them apart: numbering restarted in every group, and a group's buttons, the connectors and the values were not numbered at all. Conditions are now numbered across the whole filter, a value takes its condition's number (`Value 3`, `Value 3.2`), the options button and the choice of any or every item say whose they are, and a group's buttons and the connectors name their group or item
-   Choosing a collection of plain values (such as a list of tags) for a condition sent focus to the top of the page, as did a mistake found in one when the form was posted: focus went to the condition's property list, which is hidden for such a collection. Focus now goes to the first control that is not hidden or disabled
-   Arrowing through a condition's property list acted on every option it passed: the first collection turned the row into a group and the first relationship replaced the list, so the options below them could not be reached with the arrow keys, and typing a relationship's name followed it part way through (WCAG 3.2.2, On Input). A collection or relationship reached with the arrow keys or by typing now waits until it is committed with Enter or by leaving the list; one chosen with the mouse, or in an opened list, acts at once, and plain properties act as they did

## [1.0.0-rc.2] - 2026-12-05

<small>[Compare to previous release][comp:1.0.0-rc.2]</small>

### Breaking Changes (Overview)

-   The packages now target `net10.0` only; `net8.0` is no longer supported (its support ends in November 2026). Apps on .NET 8 or 9 should stay on the previous release or move to .NET 10
-   The assemblies now have the same names as their packages (`TopMarksDevelopment.ExpressionBuilder.Core.dll`, not `Core.Src.dll`). Types and namespaces are unchanged, so code recompiles as it is; anything that refers to an assembly by name (`InternalsVisibleTo`, `Assembly.Load("Core.Src")`) needs updating
-   `Operation` and `HelperMethods` are now `static class`es (they were `struct`s that only held static members). Source compatible; binary compatible code must be rebuilt
-   `Filter<T>.ToExpression()` keeps the values a filter compares with in variables (`x.Name == value(…).Value`) instead of constants (`x.Name == "a"`), so a database provider sends them as parameters. Results are the same; code that inspects the expression for `ConstantExpression`s should use `InlineValues()` (see Core below)
-   `IFilterGroup` has a new member, `Match`, so anything that implements it needs to add it (see Api below)
-   `TypeTracker` is obsolete and does nothing. Operations and manipulators are found by `OperationRegistry` / `ManipulatorRegistry`

### Changes (Overview)

-   Repository restructured: `src/` and `tests/` (mirroring each other), `samples/`, `docs/` and `ai/`. Package metadata, versions and the repetitive parts of the projects are declared once (`Directory.Build.props`, `Directory.Packages.props`)
-   The fluent methods of the operations (about 28,000 lines of copied code) are now generated at build time from templates. The public API is identical
-   XML documentation on the whole public API, with warnings treated as errors in CI
-   CI: formatting check, the web client's checks, coverage, and a check that the committed script is current. Dependabot and issue/PR templates added
-   Releases are published by nuget.org Trusted Publishing, from a build that holds no secret, after a reviewer approves the release environment; no NuGet key is stored. CI scans every commit for secrets
-   Benchmarks (BenchmarkDotNet) for building, compiling, serialising and finding operations, and for the web builder's schema and page, in `tools/ExpressionBuilder.Benchmarks`. They are not packed

### Package: TopMarksDevelopment.ExpressionBuilder.Web (new)

A ready-made filter builder for ASP.NET Core, for MVC and Razor Pages. Users pick a property or collection, a condition, a value and a connector, with groups and advanced options (match any/all, adjusting text) a click away; the form is posted to a page and `FilterBuilderModel.Build<T>()` turns it into a `Filter<T>`. See the [guide](./docs/web-filter-builder.md).

-   `<filter-builder for="Filter" type="typeof(Product)" />` tag helper, `FilterBuilder` view component and an overridable Razor view
-   `FilterBuilderModel`, `FilterBuilderOptions`, `FilterBuilderLabels`, `[FilterBuilderIgnore]`, `FilterSchema`, `OperationCatalog`
-   Operations and manipulators of your own, offered only when the app describes them (`OperationCatalog`, `ManipulatorCatalog`, `FilterBuilderOptions.AddOperation` / `AddManipulator`), listed in groups apart from the built-in ones, and unable to take a built-in name. A single builder can leave any operation or manipulator out (`ExcludeOperations`, `ExcludeManipulators`)
-   Restyling: every element the script creates is cloned from a `<template>` in the view (`item`, `value`, `manipulator`…), so the script adds no classes of its own. `data-eb-invalid-class` names the classes of an incomplete condition. See the [guide](./docs/web-filter-builder.md#changing-the-markup-and-the-look)
-   The posted form of an adjustment is `{ "name": "Replace", "args": ["find", "with"] }`
-   Related objects are followed step by step, not flattened into the list: the list of properties has *Properties*, *Collections* and *Relationships*, and choosing a relationship moves it into a path above the list, which then offers what it leads to. `FilterBuilderOptions.MaxNavigationDepth` (default 5 names) limits how far a path goes; it is part of the schema, so the script and the server agree
-   A group on a collection can require *any* item (the default) or *every* item to match (`"match": "All"` in the posted form). A collection can be reached through relationships (`Customer.Orders`)
-   `FilterBuilderModel.FromFilter` to show a saved filter in the builder
-   The heading of a group on a collection inside another collection's group names the whole chain (`of Contacts › Owner › Contacts where`), so a nested group says what it is about
-   The builder stays inside its container: a long property name no longer widens the condition row, and on a phone the builder (and the page) no longer scrolls sideways
-   The TypeScript front end ships as one script and stylesheet, served from the package. Light/dark themes, keyboard accessible, no framework
-   A posted filter is validated against the class being filtered, and sizes are limited. See [SECURITY.md](./SECURITY.md)

### Package: TopMarksDevelopment.ExpressionBuilder.Core

#### Added

-   `FilterGroup.Match` (from `IFilterGroup`): a group on a collection can require `Matches.All` of its items to satisfy it (`Enumerable.All`) instead of `Matches.Any` (`Enumerable.Any`, which is still what a group without one does). It is saved in JSON and protobuf only when it is set, so filters saved before this read as they always did. An empty collection satisfies `All`, as in LINQ
-   `OperationRegistry` and `ManipulatorRegistry`: find operations and manipulators by name, and register your own
-   `FilterExpressionExtensions.InlineValues()` writes a filter's values back into its expression as constants

#### Changed

-   `ToExpression()` makes Entity Framework Core (and other providers that parameterise captured variables) send values as SQL parameters, not text. Every different value used to be different SQL and a new entry in EF's query cache; now one plan and one cache entry serve all of them. `null`, `true`/`false` and the empty text stay in the expression, as they are part of a query's shape. A filter used on a list (`list.Where(filter)`, `ToFilterable()`) is still compiled from constants, which the expression compiler handles faster

#### Fixed

-   Saved filters (JSON and `byte[]`) failed to load if the operation they used had not been used in code yet: operations were only found among the assemblies that were already loaded. They are now found whether or not anything has used them yet
-   `IFilterable` and `IQueryFilterable`'s non-generic `OpenCollection(string)`, `CloseCollection()` and `CloseGroup()` called themselves until the stack overflowed
-   `FilterCollection` could not be given the values of another collection, and threw from `SyncRoot`/`IsSynchronized`
-   A manipulator argument that is a variable (`x => x.Name.Replace(term, "")`) threw an `InvalidCastException`; it can now be any value that does not depend on the item being filtered
-   Deserialising a filter no longer re-scans the assembly for each group, and its errors say what was wrong
-   A case-changing adjustment (`x => x.Name.ToUpper()`) made Contains, Ends with and Does not contain find nothing: the value was upper-cased but the property was folded to lower case afterwards. Case is now folded last on both sides, and Starts with, Does not start with and Does not end with apply adjustments to their values as the others do
-   Saved filters (JSON and `byte[]`) whose values are of a type from your application, such as your own enum, could not be read back: the type was saved by name without its assembly. It now says which assembly it is in (`App.Tier, App`, without a version). Types of the framework are saved as before, so nothing already saved changes

#### Security

-   A saved filter can no longer name a static method as a manipulator (`System.Environment.GetEnvironmentVariable`, ...): only methods of the value being changed are accepted

### Package: TopMarksDevelopment.ExpressionBuilder.Api

#### Breaking Changes

-   `IFilterGroup` now expects a `Match` property (`Matches?`): whether a group on a collection needs `Any` of its items to match (`null`, the default) or `All` of them. `FilterGroup` implements it; nothing else in this repository implements the interface

#### Added

-   `ExpressionExtensions.ConstantFor`, to compare a member with a value of a type that suits it

### Packages: Operations.Equal and Operations.NotEqual

#### Fixed

-   `Equal` and `NotEqual` threw "The binary operator Equal is not defined for Nullable&lt;int&gt; and Int32" for a nullable property (`int?`, `DateTime?`, `bool?`) compared with a plain value

### Package: TopMarksDevelopment.ExpressionBuilder

#### Added

-   Opt-in `<ExpressionBuilderImplicitUsings>true</ExpressionBuilderImplicitUsings>` project property, which adds `using TopMarksDevelopment.ExpressionBuilder.Operations;` (and the root namespace) to the whole project. Only needed to use operation types directly (`new Equal()`, `SmartSearch.SplitTerm`); fluent methods and `Operation.X` only ever needed the root namespace

#### Fixed

-   The README listed `IsNotNullNorWhiteSpace` (the operation is `IsNotNullOrWhiteSpace`) and left out `In` and `NotIn`

## [1.0.0-rc.1] - 2024-09-19

<small>[Compare to previous release][comp:1.0.0-rc.1]</small>

>&#x1F6C8; This is the first release candidate for the package. There should be minimal changes between this and the final v1.0.0 release - as such, this is considered production ready

### Breaking Changes (Overview)

-   `byte[]` and stream serialisation has changed, but is now significantly more robust (and simpler in its' implementation)
    -   As JSON filtering hasn't changed, you can retain any filters saved in `byte[]` form. Before upgrading convert them to JSON and then upgrade and revert them back
    -   Linked to this; `TypeTracker.DefaultFilterStatementTypes` has also been removed, as it is no longer required for serialisation

### Changes (Overview)

-   Formatted across the whole project
-   Removed unused/unnecessary `using` statements

### Package: TopMarksDevelopment.ExpressionBuilder.Api

#### Breaking Changes

-   `IFilterCollection`/`IFilterCollection<T?>` now expects an `AddRange` method

#### Added

-   Finally added all summary blocks 🎉
    (Chore: do the same to all other packages)

### Package: TopMarksDevelopment.ExpressionBuilder.Core

#### Breaking Changes

-   `byte[]` and stream serialisation has changed, but is now significantly more robust
    -   As JSON filtering hasn't changed, you can retain any filters saved in `byte[]` form. Before upgrading convert them to JSON and then upgrade and revert them back
    -   Linked to this; `TypeTracker.DefaultFilterStatementTypes` has also been removed, as it is no longer required for serialisation

#### Added

-   There's now a `.proto` file available [here](./src/ExpressionBuilder.Core/Proto/ExpressionBuilder.proto)
-   `FilterCollection` and `FilterCollection<T?>` include an `AddRange` method - supporting API Changes
-   Added new members for the serialisation changes
    -   `IProtoFilterItem` interface  
        Used on classes that build our filter (implementing the conversion between types)
    -   `IProtoConverter` interface  
        When your generic type is not a supported value, implementing this interface means we can still process it in `byte[]` serialisation
    -   `ProtoFilterStatement` class  
        The new class used for `byte[]` serialisation. This class does not have a generic type, so makes serialising a lot more simple and robust

#### Changes

-   Added JSON file test and renamed JSON tests
-   Removed tests associated with `TypeTracker.DefaultFilterStatementTypes` work

## [0.4.0-beta] - 2024-04-26

<small>[Compare to previous release][comp:0.4.0-beta]</small>

### Breaking Changes (Overview)

-   `IFilter` now requires a `Current` list to show the collection it's currently working on. This means that close chaining works better

### Package: TopMarksDevelopment.ExpressionBuilder.Api

#### Breaking changes

-   `IFilter` now requires a `Current` list to show the collection it's currently working on. This means that close chaining works better

#### Added

-   Added summary blocks to all the interfaces (Chore: more to do)

### Package: TopMarksDevelopment.ExpressionBuilder.Core

#### Fixed

-   Close chaining no longer carries through to the root filer.  
    _Fixes bug introduced in v0.3.0-beta_

#### Changes

-   Implemented new `IFilter.Current` property
-   Added test for some deeper close chaining  
    (as it's not a fix, but rather a check, it's in core-tests)
-   Removed some summary blocks that had been moved to the `Api` package

## [0.3.0-beta] - 2024-04-25

<small>[Compare to previous release][comp:0.3.0-beta]</small>

### Breaking Changes (Overview)

-   `IFilterStatement`
    -   Now has an `Options` property  
        This allows serialising to retain options applied to filters
    -   `Manipulators` has moved into the new `Options` property
-   `IEntityManipulator`
    -   Now requires methods to manipulate Properties/Fields AND raw values
-   `IOperation`
    -   Has new `Defaults` property
    -   `Match` has moved into `Defaults`
    -   `SkipNullMemberChecks` has moved into `Defaults` and is now called `NullHandler`
-   Operations can no longer have their null handler customised  
    This needs to be revisited, read the [discussion](https://github.com/TopMarksDevelopment/Expression-Builder/discussions/14)
-   Serialisation
    -   To accommodate the changes above, we now serialise `Options` - meaning current `Manipulators` will be lost.
    -   Serialisation could break if the order of types was different. To prevent this there is now a default order and a `TypeTracker.FilterStatementTypes` static property for customisation
-   `Equal` and `NotEqual`
    -   No longer do pre-emptive null checks as checking `null` is excluding actual matches
-   `DoesNotContain`, `DoesNotEndWith`, `DoesNotStartWith`
    -   Now do a pre-emptive "is null OR" check as it was excluding `null`s

### Package: TopMarksDevelopment.ExpressionBuilder(\* All)

#### Fixed

-   Actually fixed the paths for the icons and the links to GitHub source code

#### Changed

-   Compressed `icon.png` to reduce package size increase

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.\*Not\* (All Not Operations)

#### Changes

-   Barring `NotIn`, all `Not` operations no longer rely on their counter operation. This was just unnecessary as the expression access was often simpler

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.\* (All Operations)

#### Breaking changes

-   Reflected the changes made to `IOperation`:
    -   Has new `Defaults` property. `Match` has moved into `Defaults`. `SkipNullMemberChecks` has moved into `Defaults` and is now called `NullHandler`

### Package: TopMarksDevelopment.ExpressionBuilder.Api

#### Breaking changes

-   Made changes made to `IOperation`:
    -   Has new `Defaults` property. `Match` has moved into `Defaults`. `SkipNullMemberChecks` has moved into `Defaults` and is now called `NullHandler`

### Package: TopMarksDevelopment.ExpressionBuilder.Core

#### Breaking changes

-   Serialisation could break if the order of types was different. To prevent this there is now a default order and a `TypeTracker.FilterStatementTypes` static property for customisation

#### Fixed

-   Calling `ToString` on a manipulator now produces with the correct output string.
-   Manipulators that cause an underlying type change no longer throws an exception
-   Serialisation now adds core items based on the non-existence of `IFilterItem` rather than based on the values in the old `ProtoTypes` meaning serialisation could break in certain scenarios
-   Assigning an `OpenCollection` to a variable, then calling a further `OpenCollection` and `CloseCollection` in a chain would leave the variable in the `OpenCollection` state. This would apply further filters to the wrong class/property causing errors/miss-results

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.DoesNotContain

#### Breaking changes

-   Tweaked null check to allow null or a match. As results are excluded if they're null

#### Changes

-   No longer depends on `Contains`

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.DoesNotEndWith

#### Breaking changes

-   Tweaked null check to allow null or a match. As results are excluded if they're null

#### Changes

-   No longer depends on `EndsWith`

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.DoesNotStartWith

#### Breaking changes

-   Tweaked null check to allow null or a match. As results are excluded if they're null

#### Changes

-   No longer depends on `StartsWith`

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.Equal

#### Breaking changes

-   No longer does a null check first. As matching null will always return nothing

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.In

#### Fixed

-   We no longer try to convert `members` to nullable types if they're already nullable

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.IsNotEmpty

#### Breaking changes

-   Tweaked null check to allow null or a match. As results are excluded if they're null

#### Changes

-   No longer depends on `IsEmpty`

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.IsNotNull

#### Changes

-   No longer depends on `IsNull`

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.IsNotNullOrWhiteSpace

#### Changes

-   No longer depends on `IsNullOrWhiteSpace`

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.NotBetween

#### Breaking changes

-   Tweaked null check to allow null or a match. As results are excluded if they're null

#### Changes

-   No longer depends on `Between`

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.NotBetweenExclusive

#### Breaking changes

-   Tweaked null check to allow null or a match. As results are excluded if they're null

#### Changes

-   No longer depends on `BetweenExclusive`

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.NotEqual

#### Breaking changes

-   No longer does a null check first. As results are excluded if they're null

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.NotIn

#### Breaking changes

-   Tweaked null check to allow null or a match. As results are excluded if they're null

### Other (none-user facing)

#### Added

-   Completed adding all tests for the rest of the operations. Closes: [#1](https://github.com/TopMarksDevelopment/Expression-Builder/issues/1)
-   Added more tests to:
    -   `Core` package
    -   all the `Between` operations
    -   `DoesNotContain` operation
    -   `In` operation
    -   `NotIn` operation
    -   `SmartSearch` operation

#### Changes

-   To better identify and maintain tests that have been added after a fix, they have all been extracted into their own `Fix-Tests.cs` class - this should be the de facto moving forward
-   Converted tests to the preferred `TheroyData` method
-   Removed tests that are related to the (for-now) removed `SkipNullChecks` option
-   Improved on `build-and-test` by correcting `--no-restore` to `--no-build` during the test phase

## [0.2.1-beta] - 2024-03-06

<small>[Compare to previous release][comp:0.2.1-beta]</small>

### Package: TopMarksDevelopment.ExpressionBuilder(\* All)

#### Fixed

-   Fixed the paths for the icons and the links to GitHub source code

#### Changed

-   Updated the copyright year for NuGet packages and `License.md`

### Package: TopMarksDevelopment.ExpressionBuilder.Operations.\* (All Operations)

#### Changed

-   Moved all extension methods from the `TopMarksDevelopment.ExpressionBuilder.Api` namespace to `TopMarksDevelopment.ExpressionBuilder`, for easier access _(not technically "breaking" as the main package is always required to operate)_

## [0.2.0-beta] - 2024-02-28

<small>[Compare to previous release][comp:0.2.0-beta]</small>

### Package: TopMarksDevelopment.ExpressionBuilder.Api

#### Breaking Changes

-   Moved the `Connector` and `Matches` enumerators from `TopMarksDevelopment.ExpressionBuilder.Api` to `TopMarksDevelopment.ExpressionBuilder`, for easier access

### Package: TopMarksDevelopment.ExpressionBuilder

#### Fixed

-   Removed duplicated methods from `TopMarksDevelopment.ExpressionBuilder`, as they were already in the `TopMarksDevelopment.ExpressionBuilder.Api` namespace. This prevented you from using an `Add` extension method if you `use` both namespaces

### General changes (non-package related)

#### Changes

-   Added GitHub `FUNDING.yml` to hopefully get some support/funding 😜
-   (Non-user facing) Updated the GitHub workflows to use the current versions of `checkout` and `setup-dotnet`

## [0.1.0-beta] - 2024-02-28

**Initial release**

[unreleased]: https://github.com/TopMarksDevelopment/Expression-Builder/compare/v1.0.0-rc.2...HEAD
[comp:unreleased]: https://github.com/TopMarksDevelopment/Expression-Builder/compare/v1.0.0-rc.2...HEAD
[1.0.0-rc.2]: https://github.com/TopMarksDevelopment/Expression-Builder/releases/tag/v1.0.0-rc.2
[comp:1.0.0-rc.2]: https://github.com/TopMarksDevelopment/Expression-Builder/compare/v1.0.0-rc.1...v1.0.0-rc.2
[1.0.0-rc.1]: https://github.com/TopMarksDevelopment/Expression-Builder/releases/tag/v1.0.0-rc.1
[comp:1.0.0-rc.1]: https://github.com/TopMarksDevelopment/Expression-Builder/compare/v0.4.0-beta...v1.0.0-rc.1
[0.4.0-beta]: https://github.com/TopMarksDevelopment/Expression-Builder/releases/tag/v0.4.0-beta
[comp:0.4.0-beta]: https://github.com/TopMarksDevelopment/Expression-Builder/compare/v0.3.0-beta...v0.4.0-beta
[0.3.0-beta]: https://github.com/TopMarksDevelopment/Expression-Builder/releases/tag/v0.3.0-beta
[comp:0.3.0-beta]: https://github.com/TopMarksDevelopment/Expression-Builder/compare/v0.2.1-beta...v0.3.0-beta
[0.2.1-beta]: https://github.com/TopMarksDevelopment/Expression-Builder/releases/tag/v0.2.1-beta
[comp:0.2.1-beta]: https://github.com/TopMarksDevelopment/Expression-Builder/compare/v0.2.0-beta...v0.2.1-beta
[0.2.0-beta]: https://github.com/TopMarksDevelopment/Expression-Builder/releases/tag/v0.2.0-beta
[comp:0.2.0-beta]: https://github.com/TopMarksDevelopment/Expression-Builder/compare/v0.1.0-beta...v0.2.0-beta
[0.1.0-beta]: https://github.com/TopMarksDevelopment/Expression-Builder/releases/tag/v0.1.0-beta
