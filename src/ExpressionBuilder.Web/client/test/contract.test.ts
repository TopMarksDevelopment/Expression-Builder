/**
 * What the script posts has to be what the server accepts. Each scenario is driven through the interface like a
 * user would, and the document it posts is compared with a fixture. The .NET tests (PostedFixtureTests) read the same
 * files, build them into filters and check they find the right people - so a change that breaks the agreement fails
 * on whichever side moved.
 *
 * To update the fixtures after a deliberate change, run these tests with UPDATE_FIXTURES=1 and commit the result.
 */

import assert from "node:assert/strict";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { describe, it } from "node:test";
import { addCondition, all, choose, click, conditions, fill, one, render, renderReport, type } from "./helpers.js";
import type { Page } from "./helpers.js";

const folder = new URL("../../test/fixtures/posted/", import.meta.url);

function check(name: string, page: Page | { input: HTMLInputElement }): void {
    const file = new URL(`${name}.json`, folder);
    const actual = JSON.stringify(JSON.parse(page.input.value), null, 2) + "\n";

    if (process.env.UPDATE_FIXTURES === "1") {
        mkdirSync(folder, { recursive: true });
        writeFileSync(file, actual);
    }

    assert.ok(existsSync(file), `Missing fixture ${name}.json. Run with UPDATE_FIXTURES=1.`);
    assert.equal(actual, readFileSync(file, "utf8").replace(/\r\n/g, "\n"));
}

function checkbox(row: HTMLElement, name: string, page: Page): void {
    const box = one<HTMLInputElement>(row, `[data-eb-manipulator="${name}"]`);

    box.checked = true;
    box.dispatchEvent(new page.dom.window.Event("change", { bubbles: true }));
}

describe("what the script posts", () => {
    it("text: several terms that must all match, adjusted before comparing", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Name", "Contains", "turing");
        click(one(row, ".eb-btn-add-value"));
        type(all(row, ".eb-value input")[1]!, "alan");
        click(one(row, "[data-eb-toggle-options]"));
        choose(one(row, "[data-eb-match]"), "All");
        checkbox(row, "ToLower", page);
        checkbox(row, "Trim", page);

        check("text-all-terms", page);
    });

    it("values of every kind, joined with and/or", () => {
        const page = render();

        fill(addCondition(page), "Age", "Between", "20", "45");
        fill(addCondition(page), "Born", "LessThan", "1915-01-01");
        fill(addCondition(page), "Favourite", "In", "Red");
        click(one(conditions(page)[2]!, ".eb-btn-add-value"));
        choose(all(conditions(page)[2]!, ".eb-value select")[1]!, "Blue");
        fill(addCondition(page), "Active", "Equal", "true");
        fill(addCondition(page), "Reference", "NotEqual", "22222222-2222-2222-2222-222222222222");

        // Between the second and third conditions, "or"
        choose(all(page.root, "[data-eb-connector]")[1]!, "Or");

        check("kinds-and-connectors", page);
    });

    it("a collection of objects, a related object and a nested group", () => {
        const page = render();

        choose(one(addCondition(page), "[data-eb-field]"), "collection:Contacts");
        fill(conditions(page)[0]!, "Type", "Equal", "Email");

        fill(addCondition(page), "Home.Postcode", "StartsWith", "M1");

        click(one(page.root, "[data-eb-root] > [data-eb-group] > .eb-group-actions [data-eb-add-group]"));
        const inner = conditions(page).at(-1)!;

        fill(inner, "Email", "IsNotNull");

        check("collection-related-and-group", page);
    });

    it("a collection of plain values, and a value that must be set", () => {
        const page = render();

        choose(one(addCondition(page), "[data-eb-field]"), "collection:Tags");
        fill(conditions(page)[0]!, "", "Equal", "maths");

        fill(addCondition(page), "Verified", "IsNotNull");

        check("plain-values-and-null", page);
    });
});

/** The report fixtures (report-*.json) are built by ReportFixtureTests, for a root over the same people. */
describe("what the report script posts", () => {
    /** Chooses a property in the columns or sort part, following the relationships on the way, and adds it. */
    function add(part: HTMLElement, path: string): void {
        const select = one(part, "[data-eb-field]");
        const names = path.split(".");
        const top = part.querySelector<HTMLButtonElement>("[data-eb-path-step]:not(:disabled)");

        // From the root's own properties: the list stays in a relationship after adding from it
        if (top && !top.closest("[hidden]")) click(top);

        for (const relationship of names.slice(0, -1)) choose(select, `relationship:${relationship}`);

        choose(select, names.at(-1)!);
        click(one(part, "[data-eb-add]"));
    }

    it("a report with nothing chosen", () => {
        check("report-nothing-chosen", renderReport());
    });

    it("a report with a filter, columns that were moved and removed, and two sort keys", () => {
        const page = renderReport();
        const columns = one(page.report, "[data-eb-columns]");
        const sort = one(page.report, "[data-eb-sort]");

        fill(addCondition(page.filterPage), "Age", "GreaterThan", "30");

        for (const path of ["Name", "Home.City", "Employer.Name", "Home.Country.Name"]) add(columns, path);

        click(one(all(columns, "[data-eb-item]")[3]!, "[data-eb-move-up]"));
        click(one(all(columns, "[data-eb-item]")[1]!, "[data-eb-remove]"));

        add(sort, "Home.Country.Name");
        add(sort, "Age");
        choose(one(all(sort, "[data-eb-item]")[0]!, "[data-eb-direction]"), "Desc");

        check("report-columns-and-sort", page);
    });
});
