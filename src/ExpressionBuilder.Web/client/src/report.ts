/**
 * The report builder's script: it wraps the filter builder the view renders, through the filter builder's markup
 * contract (its `[data-eb-input]` and the `eb:change` event), so a page loads the filter builder's module once.
 *
 * It writes the report (version 2: the root's key and the filter) into the input that is posted, and asks before
 * a link to another root discards the filter's conditions.
 */

import type { GroupNode } from "./types.js";

export const REPORT_VERSION = 2;

const instances = new WeakMap<HTMLElement, ReportBuilder>();

/** The top level group of a filter builder's document, or an empty one if it can't be read. */
function filterOf(filterJson: string | null | undefined): GroupNode {
    try {
        const parsed: unknown = JSON.parse(filterJson ?? "");

        if (typeof parsed === "object" && parsed !== null && "root" in parsed) {
            const root = (parsed as { root: unknown }).root;

            if (typeof root === "object" && root !== null && Array.isArray((root as GroupNode).items))
                return root as GroupNode;
        }
    } catch {
        // Not JSON: nothing is chosen yet
    }

    return { type: "group", connector: "And", items: [] };
}

/** The report that is posted: the root's key and the filter builder's top level group. */
export function reportJson(root: string, filterJson: string | null | undefined): string {
    return JSON.stringify({ version: REPORT_VERSION, root, filter: filterOf(filterJson) });
}

/** Whether a filter builder's document has anything that leaving the page would lose. */
export function hasConditions(filterJson: string | null | undefined): boolean {
    return filterOf(filterJson).items.length > 0;
}

export class ReportBuilder {
    readonly root: HTMLElement;
    readonly #input: HTMLInputElement;
    readonly #filterInput: HTMLInputElement;
    readonly #key: string;

    private constructor(root: HTMLElement) {
        this.root = root;
        this.#input = required<HTMLInputElement>(root, "[data-eb-report-input]");
        this.#filterInput = required<HTMLInputElement>(root, "[data-eb-filter-builder] [data-eb-input]");
        this.#key = this.#input.dataset.ebReportRoot ?? "";

        this.#write();

        root.addEventListener("eb:change", () => this.#write());
        root.closest("form")?.addEventListener("submit", () => this.#write());

        for (const link of root.querySelectorAll<HTMLAnchorElement>("[data-eb-report-link]"))
            link.addEventListener("click", (event) => {
                if (this.hasConditions && !root.ownerDocument.defaultView!.confirm(root.dataset.ebConfirm ?? "")) event.preventDefault();
            });
    }

    /** Starts the report builder on an element rendered by the view. Safe to call more than once. */
    static attach(root: HTMLElement): ReportBuilder {
        let instance = instances.get(root);

        if (!instance) {
            instance = new ReportBuilder(root);
            instances.set(root, instance);
        }

        return instance;
    }

    /** The report as it will be posted. */
    get json(): string {
        return reportJson(this.#key, this.#filterInput.value);
    }

    /** Whether the filter has conditions, which choosing another root would discard. */
    get hasConditions(): boolean {
        return hasConditions(this.#filterInput.value);
    }

    #write(): void {
        this.#input.value = this.json;
    }
}

function required<T extends HTMLElement>(scope: ParentNode, selector: string): T {
    const found = scope.querySelector<T>(selector);

    if (!found) throw new Error(`The report builder's markup has no ${selector}. Keep the data-eb-* attributes of the view.`);

    return found;
}
