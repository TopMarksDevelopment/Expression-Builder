import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { JSDOM } from "jsdom";
import { FilterBuilder } from "../src/builder.js";
import { ReportBuilder } from "../src/report.js";
import type { Schema } from "../src/types.js";

const viewUrl = new URL("../../../Views/Shared/Components/FilterBuilder/Default.cshtml", import.meta.url);
const fixtureUrl = new URL("../../test/fixtures/person-schema.json", import.meta.url);

/** The schema the server produces for the Person class used by the .NET tests. */
export function personSchema(): Schema {
    return JSON.parse(readFileSync(fixtureUrl, "utf8")) as Schema;
}

function camel(name: string): string {
    return name.charAt(0).toLowerCase() + name.slice(1);
}

function escapeAttribute(text: string): string {
    return text.replace(/&/g, "&amp;").replace(/"/g, "&quot;").replace(/</g, "&lt;");
}

/**
 * Turns the real Razor view into HTML, so these tests run against the markup that is shipped rather than a
 * copy of it. The view only uses a handful of Razor features; anything else makes this throw, so the helper
 * is extended with the view instead of silently going out of date.
 */
export function viewHtml(schema: Schema, json: string, name = "Filter.Json"): string {
    const labels = schema.labels as unknown as Record<string, string>;

    const html = readFileSync(viewUrl, "utf8")
        .replace(/@\*[\s\S]*?\*@/g, "")
        .replace(/^@using .*$/gm, "")
        .replace(/^@model .*$/gm, "")
        .replace(/@\{[\s\S]*?\n\}/g, "")
        // As System.Text.Json writes it on the server: "<" escaped, so no text in the schema can end the script block
        .replace(/@Html\.Raw\(Model\.SchemaJson\)/g, () => JSON.stringify(schema).replace(/</g, "\\u003c"))
        .replace(/@Model\.Id/g, "eb-test")
        .replace(/@Model\.Name/g, name)
        .replace(/@Model\.Json/g, () => escapeAttribute(json))
        .replace(/@l\.(\w+)/g, (_, key: string) => {
            const label = labels[camel(key)];

            if (label === undefined) throw new Error(`The view uses a label the schema doesn't have: ${key}`);

            return escapeAttribute(label);
        });

    const leftover = /@[A-Za-z{(]/.exec(html);

    if (leftover) throw new Error(`The view uses Razor this helper can't turn into HTML: ${html.slice(leftover.index, leftover.index + 40)}`);

    return html;
}

const reportViewUrl = new URL("../../../Views/Shared/ReportBuilder/Default.cshtml", import.meta.url);

export interface ReportRootView {
    key: string;
    label: string;
}

/** The report builder's text, as ReportBuilderLabels has it (but a short question before discarding conditions). */
export const REPORT_LABELS: Record<string, string> = {
    reportOn: "Report on",
    confirmChange: "Discard?",
    noRoots: "Nothing",
    columns: "Columns",
    columnField: "Column to add",
    addColumn: "Add column",
    moveColumnUp: "Move {0} up",
    moveColumnDown: "Move {0} down",
    removeColumn: "Remove column {0}",
    columnLimit: "A report can show up to {0} columns.",
    columnAdded: "Column {0} added.",
    columnRemoved: "Column {0} removed.",
    columnMoved: "{0} is now column {1} of {2}.",
    sort: "Sort",
    sortField: "Sort by",
    addSort: "Add sort",
    ascending: "Ascending",
    descending: "Descending",
    sortDirection: "Direction of {0}",
    removeSort: "Remove sort by {0}",
    sortLimit: "A report can be sorted by up to {0} properties.",
    sortAdded: "Sorted by {0}.",
    sortRemoved: "No longer sorted by {0}.",
    run: "Run",
    download: "Download CSV",
};

export interface ReportViewOptions {
    /** The report that was posted, which the view gives the script to show again */
    reportJson?: string;
    maxColumns?: number;
    maxSorts?: number;
    labels?: Record<string, string>;
}

/**
 * Turns the report builder's real Razor view into HTML for a user with at least one root, as `viewHtml` does for the
 * filter builder's (whose HTML it puts where the view renders it). Razor it doesn't know makes it throw.
 */
export function reportViewHtml(
    schema: Schema,
    roots: ReportRootView[],
    current: string,
    filterJson = "",
    options: ReportViewOptions = {},
): string {
    const { reportJson = "", maxColumns = 25, maxSorts = 3, labels = REPORT_LABELS } = options;
    const model: Record<string, number> = { MaxColumns: maxColumns, MaxSorts: maxSorts };
    const label = (key: string): string => {
        const text = labels[camel(key)];

        if (text === undefined) throw new Error(`The report view uses a label this helper doesn't have: ${key}`);

        return text;
    };

    let html = readFileSync(reportViewUrl, "utf8")
        .replace(/@\*[\s\S]*?\*@/g, "")
        .replace(/^@using .*$/gm, "")
        .replace(/^@model .*$/gm, "")
        .replace(/@\{[\s\S]*?\n\}/g, "");

    // The branch for a user with roots
    const branch = /@if \(Model\.Current == null[^\n]*\n\s*\{[\s\S]*?\n\s*\}\s*else\s*\{([\s\S]*)\n\s*\}\s*\n<\/div>/.exec(html);

    if (!branch) throw new Error("The report view no longer has the branch for a user with roots this helper expects.");

    html = html.replace(branch[0], () => `${branch[1]}\n</div>`);

    // The download button only when the page has somewhere to post it, and the results only after a run: the server
    // renders both, and the script does not touch them
    const download = /\n\s*@if \(Model\.DownloadAction != null\)\s*\{[\s\S]*?\n {12}\}/.exec(html);
    const results = /\n\s*@if \(Model\.Results is \{ \} results\)\s*\{[\s\S]*?\n {8}\}\n/.exec(html);

    if (!download || !results) throw new Error("The report view no longer has the download button and the results this helper expects.");

    html = html.replace(download[0], "").replace(results[0], "\n");

    const loop = /@foreach \(var root in Model\.Roots\)\s*\{([\s\S]*?)\n\s*\}/.exec(html);

    if (!loop) throw new Error("The report view no longer lists Model.Roots the way this helper expects.");

    html = html.replace(loop[0], () =>
        roots
            .map((root) =>
                loop[1]!
                    .replace(/ aria-current="@\(root == Model\.Current \? "page" : null\)"/, root.key === current ? ' aria-current="page"' : "")
                    .replace(/@root\.Key/g, escapeAttribute(root.key))
                    .replace(/@root\.Label/g, escapeAttribute(root.label)),
            )
            .join(""),
    );

    html = html
        .replace(/@await Html\.PartialAsync\("Components\/FilterBuilder\/Default", Model\.Filter\)/, () => viewHtml(schema, filterJson, ""))
        .replace(/@Model\.Id/g, "eb-report")
        .replace(/@Model\.Name/g, "Report.Json")
        .replace(/@Model\.Current\.Key/g, escapeAttribute(current))
        .replace(/@Model\.Json/g, () => escapeAttribute(reportJson))
        .replace(/@Model\.(MaxColumns|MaxSorts)/g, (_, key: string) => String(model[key]))
        .replace(/@l\.(\w+)\.Replace\("\{0\}", Model\.(\w+)\.ToString\(\)\)/g, (_, key: string, limit: string) =>
            escapeAttribute(label(key).replace("{0}", String(model[limit]))),
        )
        .replace(/@l\.(\w+)/g, (_, key: string) => escapeAttribute(label(key)));

    const leftover = /@[A-Za-z{(]/.exec(html);

    if (leftover) throw new Error(`The report view uses Razor this helper can't turn into HTML: ${html.slice(leftover.index, leftover.index + 40)}`);

    return html;
}

export interface Page {
    dom: JSDOM;
    document: Document;
    form: HTMLFormElement;
    root: HTMLElement;
    input: HTMLInputElement;
    builder: FilterBuilder;
}

/** Puts the view in a page and starts the filter builder on it. */
export function render(
    initial?: unknown,
    options: { schema?: Schema; rootAttributes?: Record<string, string>; html?: (html: string) => string } = {},
): Page {
    const schema = options.schema ?? personSchema();
    const json = initial === undefined ? "" : typeof initial === "string" ? initial : JSON.stringify(initial);
    const view = options.html ? options.html(viewHtml(schema, json)) : viewHtml(schema, json);
    const dom = new JSDOM(`<!doctype html><body><form>${view}<button id="submit">Go</button></form></body>`);

    const { window } = dom;

    Object.assign(globalThis, {
        document: window.document,
        HTMLElement: window.HTMLElement,
        CustomEvent: window.CustomEvent,
        Event: window.Event,
    });

    const root = window.document.querySelector<HTMLElement>("[data-eb-filter-builder]")!;

    for (const [key, value] of Object.entries(options.rootAttributes ?? {})) root.setAttribute(key, value);

    return {
        dom,
        document: window.document,
        form: window.document.querySelector("form")!,
        root,
        input: root.querySelector<HTMLInputElement>("[data-eb-input]")!,
        builder: FilterBuilder.attach(root),
    };
}

// -- Acting like a user ---------------------------------------------------------------------

export function choose(element: Element, value: string): void {
    const select = element as HTMLSelectElement;

    select.value = value;
    assert.equal(select.value, value, `"${value}" is not one of the choices`);
    select.dispatchEvent(new element.ownerDocument.defaultView!.Event("change", { bubbles: true }));
}

/**
 * Presses a key on a closed list, as a browser does: the key goes down, the list moves to the option it leads to
 * (if any), "change" is fired if that is a different option, and the key comes up. jsdom moves nothing itself.
 */
export function press(element: Element, key: string, to?: string): void {
    const select = element as HTMLSelectElement;
    const { KeyboardEvent, Event } = element.ownerDocument.defaultView!;

    select.dispatchEvent(new KeyboardEvent("keydown", { key, bubbles: true }));

    if (to !== undefined && to !== select.value) {
        select.value = to;
        assert.equal(select.value, to, `"${to}" is not one of the choices`);
        select.dispatchEvent(new Event("input", { bubbles: true }));
        select.dispatchEvent(new Event("change", { bubbles: true }));
    }

    select.dispatchEvent(new KeyboardEvent("keyup", { key, bubbles: true }));
}

export function type(element: Element, text: string): void {
    const input = element as HTMLInputElement;

    input.value = text;
    input.dispatchEvent(new element.ownerDocument.defaultView!.Event("input", { bubbles: true }));
}

export function click(element: Element): void {
    (element as HTMLElement).click();
}

export function tick(): Promise<void> {
    return new Promise((resolve) => setTimeout(resolve, 5));
}

// -- Finding things -------------------------------------------------------------------------

export function all(scope: ParentNode, selector: string): HTMLElement[] {
    return [...scope.querySelectorAll<HTMLElement>(selector)];
}

export function one<T extends HTMLElement = HTMLElement>(scope: ParentNode, selector: string): T {
    const found = scope.querySelector<T>(selector);

    assert.ok(found, `Nothing matches ${selector}`);

    return found;
}

export function conditions(page: Page): HTMLElement[] {
    return all(page.root, "[data-eb-condition]");
}

export function optionTexts(select: Element): string[] {
    return [...(select as HTMLSelectElement).options].map((o) => o.text);
}

export function posted(page: Page): ReturnType<typeof JSON.parse> {
    return JSON.parse(page.input.value);
}

// -- Filling in a filter the way a user would ------------------------------------------------

/** Adds a condition to the top level group and returns its row. */
export function addCondition(page: Page): HTMLElement {
    const before = conditions(page).length;

    click(one(page.root, "[data-eb-root] > [data-eb-group] > .eb-group-actions [data-eb-add-condition]"));

    const rows = conditions(page);

    assert.equal(rows.length, before + 1);

    return rows.at(-1)!;
}

/** Chooses a property, then (optionally) an operation, then types or chooses the values. */
export function fill(row: HTMLElement, field: string, operation?: string, ...values: string[]): void {
    // A property behind relationships (Home.Country.Name) is reached one relationship at a time
    const names = field.split(".");

    for (const name of names.slice(0, -1)) choose(one(row, "[data-eb-field]"), `relationship:${name}`);

    choose(one(row, "[data-eb-field]"), names.at(-1)!);

    if (operation) choose(one(row, "[data-eb-operation]"), operation);

    all(row, "[data-eb-values] [data-eb-value] [data-eb-control]").forEach((control, i) => {
        const value = values[i];

        if (value !== undefined) {
            if (control.tagName === "SELECT") choose(control, value);
            else type(control, value);
        }
    });
}

// -- The report builder ---------------------------------------------------------------------

export const REPORT_ROOTS: ReportRootView[] = [
    { key: "people", label: "People" },
    { key: "places", label: "Places" },
];

/** The report view in a form, with its filter builder and report builder started, as the two scripts do. */
export function renderReport(filter?: unknown, options: ReportViewOptions & { schema?: Schema } = {}) {
    const json = filter === undefined ? "" : JSON.stringify({ version: 1, root: filter });
    const dom = new JSDOM(
        `<!doctype html><body><form>${reportViewHtml(options.schema ?? personSchema(), REPORT_ROOTS, "people", json, options)}<button id="submit">Go</button></form></body>`,
    );
    const { window } = dom;

    Object.assign(globalThis, {
        document: window.document,
        HTMLElement: window.HTMLElement,
        CustomEvent: window.CustomEvent,
        Event: window.Event,
    });

    const report = window.document.querySelector<HTMLElement>("[data-eb-report-builder]")!;
    const filterRoot = one(report, "[data-eb-filter-builder]");
    const asked: string[] = [];
    let answer = true;

    window.confirm = (message?: string) => {
        asked.push(message ?? "");

        return answer;
    };

    // jsdom can't navigate: note whether a click on a link would have, and stop it
    let followed: boolean | undefined;

    window.document.addEventListener("click", (event) => {
        followed = !event.defaultPrevented;
        event.preventDefault();
    });

    const filterBuilder = FilterBuilder.attach(filterRoot);
    const builder = ReportBuilder.attach(report);

    // The filter builder inside it, for the helpers that fill a filter in
    const filterPage: Page = {
        dom,
        document: window.document,
        form: window.document.querySelector("form")!,
        root: filterRoot,
        input: one<HTMLInputElement>(filterRoot, "[data-eb-input]"),
        builder: filterBuilder,
    };

    return {
        filterPage,
        window,
        document: window.document,
        form: window.document.querySelector("form")!,
        report,
        filterBuilder,
        builder,
        asked,
        answer: (value: boolean) => (answer = value),
        input: one<HTMLInputElement>(report, "[data-eb-report-input]"),
        followLink(key: string): boolean | undefined {
            followed = undefined;
            click(one(report, `[data-eb-report-link][href="?root=${key}"]`));

            return followed;
        },
    };
}
