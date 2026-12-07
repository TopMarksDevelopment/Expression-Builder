import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { JSDOM } from "jsdom";
import { FilterBuilder } from "../src/builder.js";
import { hasConditions, ReportBuilder, reportJson } from "../src/report.js";
import { addCondition, all, click, fill, one, personSchema, reportViewHtml, type Page } from "./helpers.js";

const ROOTS = [
    { key: "people", label: "People" },
    { key: "places", label: "Places" },
];

const EMPTY = { type: "group", connector: "And", items: [] };

const NAMED_BOB = {
    type: "group",
    connector: "And",
    items: [{ type: "condition", connector: "And", field: "Name", operation: "Equal", values: ["Bob"] }],
};

/** The report view in a form, with its filter builder and report builder started, as the two scripts do. */
function renderReport(filter?: unknown) {
    const json = filter === undefined ? "" : JSON.stringify({ version: 1, root: filter });
    const dom = new JSDOM(
        `<!doctype html><body><form>${reportViewHtml(personSchema(), ROOTS, "people", json)}<button id="submit">Go</button></form></body>`,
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

describe("report model", () => {
    it("writes version 2: the root's key and the filter builder's top level group", () => {
        assert.deepEqual(JSON.parse(reportJson("people", JSON.stringify({ version: 1, root: NAMED_BOB }))), {
            version: 2,
            root: "people",
            filter: NAMED_BOB,
        });
    });

    it("writes an empty filter when the filter builder has nothing that can be read", () => {
        for (const json of [undefined, null, "", "not json", "{}", '{"root":{}}', "[]"])
            assert.deepEqual(JSON.parse(reportJson("people", json)).filter, EMPTY, String(json));
    });

    it("has conditions only when the top level group has an item", () => {
        assert.equal(hasConditions(JSON.stringify({ version: 1, root: NAMED_BOB })), true);
        assert.equal(hasConditions(JSON.stringify({ version: 1, root: EMPTY })), false);
        assert.equal(hasConditions(""), false);
    });
});

describe("report builder", () => {
    it("lists the roots as links that choose one with ?root=, the current one marked", () => {
        const page = renderReport();
        const links = all(page.report, "nav [data-eb-report-link]");

        assert.equal(one(page.report, "nav").getAttribute("aria-label"), "Report on");
        assert.deepEqual(
            links.map((l) => [l.textContent, l.getAttribute("href"), l.getAttribute("aria-current")]),
            [
                ["People", "?root=people", "page"],
                ["Places", "?root=places", null],
            ],
        );
    });

    it("posts the report, not the filter builder's own document", () => {
        const page = renderReport();
        const posted = [...new page.window.FormData(page.form).entries()];

        assert.deepEqual(posted.map(([name]) => name), ["Report.Json"]);
        assert.deepEqual(JSON.parse(page.input.value), { version: 2, root: "people", filter: EMPTY });
    });

    it("keeps the report in step with the filter", () => {
        const page = renderReport();

        fill(addCondition(page.filterPage), "Name", "Equal", "Bob");

        assert.deepEqual(JSON.parse(page.input.value), { version: 2, root: "people", filter: NAMED_BOB });
        assert.equal(page.builder.json, page.input.value);
    });

    it("starts from a posted filter", () => {
        const page = renderReport(NAMED_BOB);

        assert.deepEqual(JSON.parse(page.input.value).filter, NAMED_BOB);
    });

    it("writes the report again when the form is posted, after a reset too", async () => {
        const page = renderReport(NAMED_BOB);

        page.filterBuilder.load(JSON.stringify({ version: 1, root: EMPTY }));
        page.input.value = "stale";
        page.form.dispatchEvent(new page.window.Event("submit", { cancelable: true }));

        assert.deepEqual(JSON.parse(page.input.value), { version: 2, root: "people", filter: EMPTY });
    });

    it("changes root without asking when there are no conditions to lose", () => {
        const page = renderReport();

        assert.equal(page.followLink("places"), true);
        assert.deepEqual(page.asked, []);
    });

    it("asks before a change of root discards conditions, and stays if the answer is no", () => {
        const page = renderReport();

        fill(addCondition(page.filterPage), "Name", "Equal", "Bob");
        page.answer(false);

        assert.equal(page.followLink("places"), false);
        assert.deepEqual(page.asked, ["Discard?"]);
        assert.deepEqual(JSON.parse(page.input.value).filter, NAMED_BOB);
    });

    it("changes root when the answer is yes", () => {
        const page = renderReport(NAMED_BOB);

        page.answer(true);

        assert.equal(page.followLink("places"), true);
        assert.deepEqual(page.asked, ["Discard?"]);
    });

    it("asks for the current root too, as following its link starts again", () => {
        const page = renderReport(NAMED_BOB);

        page.answer(false);

        assert.equal(page.followLink("people"), false);
        assert.equal(page.asked.length, 1);
    });

    it("is only started once for an element, and the page's report builders are started", async () => {
        const page = renderReport();
        const { initialise } = await import("../src/report-index.js");

        assert.equal(ReportBuilder.attach(page.report), page.builder);
        assert.deepEqual(initialise(page.document), [page.builder]);
    });
});
