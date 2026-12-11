import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { isValue, move, readLayout, reportJson } from "../src/report.js";
import { all, choose, click, one, optionTexts, personSchema, press, renderReport } from "./helpers.js";

type ReportPage = ReturnType<typeof renderReport>;

const LIMITS = { columns: 25, sort: 3 };

function part(page: ReportPage, which: "columns" | "sort"): HTMLElement {
    return one(page.report, `[data-eb-${which}]`);
}

function picker(page: ReportPage, which: "columns" | "sort"): HTMLSelectElement {
    return one<HTMLSelectElement>(part(page, which), "[data-eb-field]");
}

function addButton(page: ReportPage, which: "columns" | "sort"): HTMLButtonElement {
    return one<HTMLButtonElement>(part(page, which), "[data-eb-add]");
}

function items(page: ReportPage, which: "columns" | "sort"): HTMLElement[] {
    return all(part(page, which), "[data-eb-list] [data-eb-item]");
}

function labels(page: ReportPage, which: "columns" | "sort"): string[] {
    return items(page, which).map((i) => one(i, "[data-eb-label]").textContent ?? "");
}

function posted(page: ReportPage): { columns: { field: string }[]; sort: { field: string; direction: string }[] } {
    return JSON.parse(page.input.value);
}

/** Chooses a property in a part's picker, following the relationships on the way, and adds it. */
function add(page: ReportPage, which: "columns" | "sort", path: string): void {
    const names = path.split(".");
    const top = part(page, which).querySelector<HTMLButtonElement>("[data-eb-path-step]:not(:disabled)");

    // From the root's own properties: the list stays in a relationship after adding from it
    if (top && !top.closest("[hidden]")) click(top);

    for (const relationship of names.slice(0, -1)) choose(picker(page, which), `relationship:${relationship}`);

    choose(picker(page, which), names.at(-1)!);
    click(addButton(page, which));
}

function focused(page: ReportPage): Element | null {
    return page.document.activeElement;
}

describe("report columns and sort: model", () => {
    const schema = personSchema();

    it("writes the columns and the sort into the report, in order", () => {
        const json = reportJson("people", "", {
            columns: ["Name", "Home.City"],
            sort: [
                { field: "Age", direction: "Desc" },
                { field: "Name", direction: "Asc" },
            ],
        });

        assert.deepEqual(JSON.parse(json), {
            version: 2,
            root: "people",
            filter: { type: "group", connector: "And", items: [] },
            columns: [{ field: "Name" }, { field: "Home.City" }],
            sort: [
                { field: "Age", direction: "Desc" },
                { field: "Name", direction: "Asc" },
            ],
        });
    });

    it("takes as a value only what the server does: a property, through relationships, within the depth", () => {
        for (const path of ["Name", "Born", "Favourite", "Home.City", "Home.Country.Name", "Employer.Name", "Home.Country.Head.Name"])
            assert.equal(isValue(schema, path), true, path);

        for (const path of [
            "",
            "Home", // a relationship
            "Contacts", // a collection
            "Tags", // a collection of plain values
            "Contacts.Value", // through a collection
            "Employer.Branches.Town",
            "Name.Length", // through a plain value
            "Nope",
            "Home..City",
            "Home.Country.Head.Home.Country.Name", // six names, one more than the schema allows
        ])
            assert.equal(isValue(schema, path), false, path);
    });

    it("shows a posted report's columns and sort again, leaving out what the schema doesn't offer", () => {
        const layout = readLayout(
            JSON.stringify({
                version: 2,
                root: "people",
                columns: [{ field: "Name" }, { field: "Contacts" }, { field: "Nope" }, { field: "Name" }, { field: "Home.City" }, "Age", null],
                sort: [
                    { field: "Age", direction: "Desc" },
                    { field: "Home", direction: "Asc" },
                    { field: "Age", direction: "Asc" },
                    { field: "Name", direction: "Sideways" },
                    { field: "Email" },
                    { field: "Born", direction: "Asc" },
                ],
            }),
            schema,
            LIMITS,
        );

        assert.deepEqual(layout, {
            columns: ["Name", "Home.City"],
            sort: [
                { field: "Age", direction: "Desc" },
                { field: "Born", direction: "Asc" },
            ],
        });
    });

    it("shows no more of a posted report than the limits allow", () => {
        const layout = readLayout(
            JSON.stringify({
                columns: [{ field: "Name" }, { field: "Age" }, { field: "Email" }],
                sort: [
                    { field: "Age", direction: "Desc" },
                    { field: "Name", direction: "Asc" },
                ],
            }),
            schema,
            { columns: 2, sort: 1 },
        );

        assert.deepEqual(layout, { columns: ["Name", "Age"], sort: [{ field: "Age", direction: "Desc" }] });
    });

    it("shows nothing of a report that can't be read", () => {
        for (const json of [undefined, null, "", "not json", "[]", "{}", '{"columns":"Name"}'])
            assert.deepEqual(readLayout(json, schema, LIMITS), { columns: [], sort: [] }, String(json));
    });

    it("moves an item one place, and never past either end", () => {
        const list = ["a", "b", "c"];

        assert.equal(move(list, 0, 1), true);
        assert.deepEqual(list, ["b", "a", "c"]);
        assert.equal(move(list, 2, -1), true);
        assert.deepEqual(list, ["b", "c", "a"]);
        assert.equal(move(list, 0, -1), false);
        assert.equal(move(list, 2, 1), false);
        assert.equal(move(list, 5, -1), false);
        assert.deepEqual(list, ["b", "c", "a"]);
    });
});

describe("report columns", () => {
    it("offers the values and the relationships of the root, not its collections or whether a relationship is set", () => {
        const page = renderReport();
        const select = picker(page, "columns");
        const groups = [...select.querySelectorAll("optgroup")].map((g) => g.label);

        assert.equal(select.getAttribute("aria-label"), "Column to add");
        assert.ok(optionTexts(select).includes("Name"));
        assert.ok(optionTexts(select).includes("Home address"));
        assert.ok(!optionTexts(select).includes("Contacts"));
        assert.ok(!optionTexts(select).includes("Tags"));
        assert.equal(groups.length, 2);
        assert.ok(!groups.includes(personSchema().labels.collections));

        // Following a relationship offers what it leads to, and nothing that asks whether it is set
        choose(select, "relationship:Home");

        assert.ok(optionTexts(select).includes("City"));
        assert.ok(!optionTexts(select).some((t) => t.includes(personSchema().labels.relationshipItself.replace("{0}", ""))));
        assert.equal(all(part(page, "columns"), "[data-eb-path-step]").length, 2);
    });

    it("adds a property only once one is chosen, and announces it", () => {
        const page = renderReport();

        assert.equal(addButton(page, "columns").disabled, true);
        assert.equal(one(part(page, "columns"), "[data-eb-list]").hidden, true);

        choose(picker(page, "columns"), "Name");

        assert.equal(addButton(page, "columns").disabled, false);

        click(addButton(page, "columns"));

        assert.deepEqual(labels(page, "columns"), ["Name"]);
        assert.deepEqual(posted(page).columns, [{ field: "Name" }]);
        assert.equal(one(page.report, "[data-eb-report-status]").textContent, "Column Name added.");
        assert.equal(addButton(page, "columns").disabled, true);
        assert.equal(page.builder.json, page.input.value);
    });

    it("puts focus back on the list a column is chosen from after adding one, which no longer offers it", () => {
        const page = renderReport();

        add(page, "columns", "Name");

        assert.equal(focused(page), picker(page, "columns"));
        assert.ok(!optionTexts(picker(page, "columns")).includes("Name"));
    });

    it("adds a property through relationships, with a label that shows the way, and stays where it was", () => {
        const page = renderReport();

        add(page, "columns", "Home.Country.Name");

        assert.deepEqual(labels(page, "columns"), ["Home address › Country › Name"]);
        assert.deepEqual(posted(page).columns, [{ field: "Home.Country.Name" }]);

        // Still in Country, for its next property
        assert.ok(optionTexts(picker(page, "columns")).includes("Head"));
        assert.ok(!optionTexts(picker(page, "columns")).includes("Name"));
    });

    it("waits for Enter before following a relationship reached with the arrow keys, as the filter's list does", () => {
        const page = renderReport();
        const select = picker(page, "columns");

        press(select, "ArrowDown", "relationship:Home");

        assert.ok(optionTexts(select).includes("Name"), "not followed yet");
        assert.equal(addButton(page, "columns").disabled, true);

        press(select, "Enter");

        assert.ok(optionTexts(picker(page, "columns")).includes("City"));
        assert.equal(focused(page), picker(page, "columns"));
    });

    it("names every button after its column, and disables the moves that would go past an end", () => {
        const page = renderReport();

        add(page, "columns", "Name");
        add(page, "columns", "Age");
        add(page, "columns", "Home.City");

        const [first, , last] = items(page, "columns");
        const names = (item: HTMLElement) =>
            all(item, "button").map((b) => [b.getAttribute("aria-label"), b.title, (b as HTMLButtonElement).disabled]);

        assert.deepEqual(names(first!), [
            ["Move Name up", "Move Name up", true],
            ["Move Name down", "Move Name down", false],
            ["Remove column Name", "Remove column Name", false],
        ]);
        assert.deepEqual(names(last!), [
            ["Move Home address › City up", "Move Home address › City up", false],
            ["Move Home address › City down", "Move Home address › City down", true],
            ["Remove column Home address › City", "Remove column Home address › City", false],
        ]);
    });

    it("moves a column up and down, keeping focus on the button that moved it, and announces where it is", () => {
        const page = renderReport();

        add(page, "columns", "Name");
        add(page, "columns", "Age");
        add(page, "columns", "Email");

        click(one(items(page, "columns")[0]!, "[data-eb-move-down]"));

        assert.deepEqual(labels(page, "columns"), ["Age", "Name", "Email"]);
        assert.deepEqual(
            posted(page).columns.map((c) => c.field),
            ["Age", "Name", "Email"],
        );
        assert.equal(focused(page), one(items(page, "columns")[1]!, "[data-eb-move-down]"));
        assert.equal(one(page.report, "[data-eb-report-status]").textContent, "Name is now column 2 of 3.");

        click(one(items(page, "columns")[2]!, "[data-eb-move-up]"));

        assert.deepEqual(labels(page, "columns"), ["Age", "Email", "Name"]);
        assert.equal(focused(page), one(items(page, "columns")[1]!, "[data-eb-move-up]"));
    });

    it("moves focus to the other move button when a column reaches an end, as the one pressed can't be used", () => {
        const page = renderReport();

        add(page, "columns", "Name");
        add(page, "columns", "Age");

        click(one(items(page, "columns")[1]!, "[data-eb-move-up]"));

        assert.deepEqual(labels(page, "columns"), ["Age", "Name"]);
        assert.equal(focused(page), one(items(page, "columns")[0]!, "[data-eb-move-down]"));

        click(one(items(page, "columns")[0]!, "[data-eb-move-down]"));

        assert.deepEqual(labels(page, "columns"), ["Name", "Age"]);
        assert.equal(focused(page), one(items(page, "columns")[1]!, "[data-eb-move-up]"));
    });

    it("removes a column, moving focus to the one in its place, else the one before, else the list to choose from", () => {
        const page = renderReport();

        add(page, "columns", "Name");
        add(page, "columns", "Age");
        add(page, "columns", "Email");

        click(one(items(page, "columns")[1]!, "[data-eb-remove]"));

        assert.deepEqual(labels(page, "columns"), ["Name", "Email"]);
        assert.equal(focused(page), one(items(page, "columns")[1]!, "[data-eb-remove]"));
        assert.equal(one(page.report, "[data-eb-report-status]").textContent, "Column Age removed.");
        assert.ok(optionTexts(picker(page, "columns")).includes("Age"), "offered again");

        click(one(items(page, "columns")[1]!, "[data-eb-remove]"));

        assert.deepEqual(labels(page, "columns"), ["Name"]);
        assert.equal(focused(page), one(items(page, "columns")[0]!, "[data-eb-remove]"));

        click(one(items(page, "columns")[0]!, "[data-eb-remove]"));

        assert.deepEqual(labels(page, "columns"), []);
        assert.deepEqual(posted(page).columns, []);
        assert.equal(focused(page), picker(page, "columns"));
        assert.equal(one(part(page, "columns"), "[data-eb-list]").hidden, true);
    });

    it("stops adding at the limit, and says why", () => {
        const page = renderReport(undefined, { maxColumns: 2 });
        const limit = one(part(page, "columns"), "[data-eb-limit]");

        assert.equal(limit.hidden, true);
        assert.equal(limit.textContent, "A report can show up to 2 columns.");

        add(page, "columns", "Name");
        add(page, "columns", "Age");
        choose(picker(page, "columns"), "Email");

        assert.equal(addButton(page, "columns").disabled, true);
        assert.equal(limit.hidden, false);

        click(addButton(page, "columns"));

        assert.deepEqual(labels(page, "columns"), ["Name", "Age"]);

        // Room again once one is removed
        click(one(items(page, "columns")[0]!, "[data-eb-remove]"));
        choose(picker(page, "columns"), "Email");

        assert.equal(addButton(page, "columns").disabled, false);
        assert.equal(limit.hidden, true);
    });

    it("shows a label as text, never as markup", () => {
        const schema = personSchema();

        schema.types[schema.root]!.fields.find((f) => f.path === "Name")!.label = '<img src="x" onerror="alert(1)"><script>alert(1)</script>';

        const page = renderReport(undefined, { schema });

        add(page, "columns", "Name");

        const label = one(items(page, "columns")[0]!, "[data-eb-label]");

        assert.equal(label.children.length, 0);
        assert.equal(label.textContent, '<img src="x" onerror="alert(1)"><script>alert(1)</script>');
        assert.equal(page.report.querySelectorAll("img, [data-eb-columns] script").length, 0);
    });
});

describe("report sort", () => {
    it("adds a property to sort by, ascending, with a direction that can be changed", () => {
        const page = renderReport();

        assert.equal(picker(page, "sort").getAttribute("aria-label"), "Sort by");

        add(page, "sort", "Age");

        const direction = one<HTMLSelectElement>(items(page, "sort")[0]!, "[data-eb-direction]");

        assert.deepEqual(labels(page, "sort"), ["Age"]);
        assert.equal(direction.getAttribute("aria-label"), "Direction of Age");
        assert.deepEqual(optionTexts(direction), ["Ascending", "Descending"]);
        assert.deepEqual(posted(page).sort, [{ field: "Age", direction: "Asc" }]);
        assert.equal(one(page.report, "[data-eb-report-status]").textContent, "Sorted by Age.");
        assert.equal(focused(page), picker(page, "sort"));

        choose(direction, "Desc");

        assert.deepEqual(posted(page).sort, [{ field: "Age", direction: "Desc" }]);
    });

    it("sorts by a property whether or not it is a column, and each list hides only its own", () => {
        const page = renderReport();

        add(page, "columns", "Name");

        assert.ok(optionTexts(picker(page, "sort")).includes("Name"));

        add(page, "sort", "Name");

        assert.ok(!optionTexts(picker(page, "sort")).includes("Name"));
        assert.deepEqual(posted(page).sort, [{ field: "Name", direction: "Asc" }]);
    });

    it("removes a key, with focus as for a column, and names its controls after it", () => {
        const page = renderReport();

        add(page, "sort", "Age");
        add(page, "sort", "Home.City");

        const remove = one(items(page, "sort")[1]!, "[data-eb-remove]");

        assert.equal(remove.getAttribute("aria-label"), "Remove sort by Home address › City");

        click(one(items(page, "sort")[0]!, "[data-eb-remove]"));

        assert.deepEqual(labels(page, "sort"), ["Home address › City"]);
        assert.equal(focused(page), one(items(page, "sort")[0]!, "[data-eb-remove]"));
        assert.equal(one(page.report, "[data-eb-report-status]").textContent, "No longer sorted by Age.");

        click(one(items(page, "sort")[0]!, "[data-eb-remove]"));

        assert.deepEqual(posted(page).sort, []);
        assert.equal(focused(page), picker(page, "sort"));
    });

    it("sorts by up to three properties", () => {
        const page = renderReport();
        const limit = one(part(page, "sort"), "[data-eb-limit]");

        add(page, "sort", "Age");
        add(page, "sort", "Name");
        add(page, "sort", "Born");
        choose(picker(page, "sort"), "Email");

        assert.equal(addButton(page, "sort").disabled, true);
        assert.equal(limit.hidden, false);
        assert.equal(limit.textContent, "A report can be sorted by up to 3 properties.");
        assert.equal(posted(page).sort.length, 3);
    });
});

describe("a posted report shown again", () => {
    it("starts with its columns and sort, as far as the schema offers them", () => {
        const page = renderReport(undefined, {
            reportJson: JSON.stringify({
                version: 2,
                root: "people",
                filter: { type: "group", connector: "And", items: [] },
                columns: [{ field: "Home.City" }, { field: "Contacts" }, { field: "Name" }],
                sort: [{ field: "Age", direction: "Desc" }],
            }),
        });

        assert.deepEqual(labels(page, "columns"), ["Home address › City", "Name"]);
        assert.deepEqual(labels(page, "sort"), ["Age"]);
        assert.equal(one<HTMLSelectElement>(items(page, "sort")[0]!, "[data-eb-direction]").value, "Desc");
        assert.deepEqual(posted(page).columns, [{ field: "Home.City" }, { field: "Name" }]);
        assert.deepEqual(posted(page).sort, [{ field: "Age", direction: "Desc" }]);
        assert.ok(!optionTexts(picker(page, "columns")).includes("Name"));

        // Nothing is focused by starting
        assert.equal(focused(page), page.document.body);
    });
});

describe("report columns and sort: changing root", () => {
    it("asks before a change of root discards only columns, and stays if the answer is no", () => {
        const page = renderReport();

        add(page, "columns", "Name");
        page.answer(false);

        assert.equal(page.followLink("places"), false);
        assert.deepEqual(page.asked, ["Discard?"]);
        assert.deepEqual(posted(page).columns, [{ field: "Name" }]);
    });

    it("asks before a change of root discards only a sort, and goes if the answer is yes", () => {
        const page = renderReport();

        add(page, "sort", "Age");
        page.answer(true);

        assert.equal(page.followLink("places"), true);
        assert.deepEqual(page.asked, ["Discard?"]);
    });

    it("asks for columns and a sort that were posted and shown again", () => {
        for (const layout of [{ columns: [{ field: "Name" }] }, { sort: [{ field: "Age", direction: "Asc" }] }]) {
            const page = renderReport(undefined, { reportJson: JSON.stringify({ version: 2, root: "people", ...layout }) });

            page.answer(false);

            assert.equal(page.followLink("places"), false, JSON.stringify(layout));
            assert.equal(page.asked.length, 1);
        }
    });

    it("changes root without asking once the last column and sort are removed", () => {
        const page = renderReport();

        add(page, "columns", "Name");
        add(page, "sort", "Age");

        for (const which of ["columns", "sort"] as const) click(one<HTMLButtonElement>(items(page, which)[0]!, "[data-eb-remove]"));

        assert.equal(page.followLink("places"), true);
        assert.deepEqual(page.asked, []);
    });
});
