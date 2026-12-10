/**
 * The report builder's script: it wraps the filter builder the view renders, through the filter builder's markup
 * contract (its `[data-eb-input]`, its `[data-eb-schema]` and the `eb:change` event), so a page loads the filter
 * builder's module once.
 *
 * It writes the report (version 2: the root's key, the filter, the columns and the sort) into the input that is
 * posted, lets the columns and the sort be chosen with the filter builder's path picker, and asks before a link to
 * another root discards what has been chosen: the filter's conditions, the columns or the sort.
 */

import * as M from "./model.js";
import { clone, PathPicker, query } from "./picker.js";
import type { GroupNode, Schema } from "./types.js";

export const REPORT_VERSION = 2;

export type Direction = "Asc" | "Desc";

export interface SortKey {
    field: string;
    direction: Direction;
}

/** What a report shows and how it is ordered: the parts of it the report builder adds to the filter. */
export interface ReportLayout {
    columns: string[];
    sort: SortKey[];
}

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

/** The report that is posted: the root's key, the filter builder's top level group, the columns and the sort. */
export function reportJson(
    root: string,
    filterJson: string | null | undefined,
    layout: ReportLayout = { columns: [], sort: [] },
): string {
    return JSON.stringify({
        version: REPORT_VERSION,
        root,
        filter: filterOf(filterJson),
        columns: layout.columns.map((field) => ({ field })),
        sort: layout.sort.map(({ field, direction }) => ({ field, direction })),
    });
}

/** Whether a filter builder's document has anything that leaving the page would lose. */
export function hasConditions(filterJson: string | null | undefined): boolean {
    return filterOf(filterJson).items.length > 0;
}

/**
 * Whether choosing another root would discard anything: a condition, a column or a sort key. Each takes as long to
 * choose as the others, so losing any of them is worth a question.
 */
export function discards(filterJson: string | null | undefined, layout: ReportLayout): boolean {
    return hasConditions(filterJson) || layout.columns.length > 0 || layout.sort.length > 0;
}

/**
 * Whether a path leads to a value the schema offers: a property of the root or of a class reached through
 * relationships, never a relationship or a collection itself. The server asks the same of what is posted.
 */
export function isValue(schema: Schema, path: string): boolean {
    const field = path === "" ? undefined : M.findField(schema, schema.root, path);

    return field !== undefined && field.kind !== "object" && field.kind !== "collection";
}

/**
 * The columns and sort of a report that was posted (and shown again), as far as the schema allows: what is not a
 * value it offers, is there twice or is over the limit is left out, as the filter builder leaves out a condition on
 * a property it does not offer. The server checks what is posted again.
 */
export function readLayout(
    json: string | null | undefined,
    schema: Schema,
    limits: { columns: number; sort: number },
): ReportLayout {
    let parsed: unknown;

    try {
        parsed = JSON.parse(json ?? "");
    } catch {
        return { columns: [], sort: [] };
    }

    const report = typeof parsed === "object" && parsed !== null ? (parsed as Record<string, unknown>) : {};
    const listed = (value: unknown): Record<string, unknown>[] =>
        Array.isArray(value)
            ? value.filter((item): item is Record<string, unknown> => typeof item === "object" && item !== null)
            : [];
    const usable = (field: unknown, taken: string[]): field is string =>
        typeof field === "string" && isValue(schema, field) && !taken.includes(field);

    const columns: string[] = [];

    for (const { field } of listed(report.columns))
        if (columns.length < limits.columns && usable(field, columns)) columns.push(field);

    const sort: SortKey[] = [];

    for (const { field, direction } of listed(report.sort))
        if (
            sort.length < limits.sort &&
            usable(
                field,
                sort.map((s) => s.field),
            ) &&
            (direction === "Asc" || direction === "Desc")
        )
            sort.push({ field, direction });

    return { columns, sort };
}

/** Moves an item of a list by one place, up (-1) or down (1). Nothing moves past either end. */
export function move<T>(list: T[], index: number, by: -1 | 1): boolean {
    const to = index + by;

    if (index < 0 || index >= list.length || to < 0 || to >= list.length) return false;

    [list[index], list[to]] = [list[to]!, list[index]!];

    return true;
}

/** The label of a path, through relationships (`Customer › Name`), as the schema has it. */
function labelOf(schema: Schema, path: string): string {
    return M.findField(schema, schema.root, path)?.label ?? path;
}

function format(text: string, ...values: (string | number)[]): string {
    return values.reduce<string>((result, value, index) => result.replaceAll(`{${index}}`, String(value)), text);
}

/** Where focus goes when a list is drawn again: a control of one item, or the list a property is chosen from. */
type Focus = { index: number; control: string } | "picker" | undefined;

/**
 * One part of a report that is a list of properties chosen with a path picker: the columns or the sort. The picker
 * and its Add button are above the list; every item in the list is complete, so there is nothing to check.
 */
class ListPart<T> {
    readonly element: HTMLElement;
    readonly picker: PathPicker;
    readonly #add: HTMLButtonElement;
    readonly #limit: HTMLElement;
    readonly #list: HTMLElement;
    readonly #template: HTMLTemplateElement;
    readonly #max: number;
    #chosen: string | undefined;

    constructor(
        element: HTMLElement,
        template: HTMLTemplateElement,
        pathStep: HTMLTemplateElement,
        schema: Schema,
        readonly items: T[],
        readonly fieldOf: (item: T) => string,
        readonly create: (field: string) => T,
        readonly drawItem: (row: HTMLElement, item: T, index: number, part: ListPart<T>) => void,
        readonly changed: () => void,
    ) {
        this.element = element;
        this.#add = query<HTMLButtonElement>(element, "[data-eb-add]");
        this.#limit = query(element, "[data-eb-limit]");
        this.#list = query(element, "[data-eb-list]");
        this.#template = template;
        this.#max = Number(element.dataset.ebMax ?? "0");
        this.picker = new PathPicker(query(element, "[data-eb-picker]"), {
            schema,
            typeId: schema.root,
            pathStep,
            chosen: () => this.#chosen ?? "",
            choose: (choice) => {
                this.#chosen = "field" in choice ? choice.field : undefined;
                this.#update();
            },
            collections: false,
            itself: false,
            // A property that is already in the list is not offered again
            hides: (path) => this.items.some((item) => this.fieldOf(item) === path),
        });

        this.#add.addEventListener("click", () => this.#addChosen());
        this.draw(undefined);
    }

    get full(): boolean {
        return this.items.length >= this.#max;
    }

    /** Draws the list and the picker again, and puts focus where it was asked to go. */
    draw(focus: Focus): void {
        const rows = this.items.map((item, index) => {
            const row = clone(this.#template);

            this.drawItem(row, item, index, this);

            return row;
        });

        this.#list.replaceChildren(...rows);
        this.#list.hidden = rows.length === 0;
        this.picker.render();
        this.#update();

        if (focus === "picker") this.picker.select.focus();
        else if (focus) query(rows[focus.index]!, focus.control).focus();
    }

    /** Removes an item. Focus goes to the item now in its place, else the one before, else the picker. */
    remove(index: number): T {
        const [removed] = this.items.splice(index, 1);
        const next = Math.min(index, this.items.length - 1);

        this.draw(next >= 0 ? { index: next, control: "[data-eb-remove]" } : "picker");
        this.changed();

        return removed!;
    }

    #addChosen(): void {
        const field = this.#chosen;

        if (field === undefined || this.full) return;

        this.items.push(this.create(field));
        this.#chosen = undefined;

        // Back to the list it was chosen from, which stays where it was for the next property of the same class
        this.draw("picker");
        this.changed();
    }

    /** The Add button is only for a property that is chosen, while there is room; the note says why there is none. */
    #update(): void {
        this.#add.disabled = this.#chosen === undefined || this.full;
        this.#limit.hidden = !this.full;
    }
}

export class ReportBuilder {
    readonly root: HTMLElement;
    readonly schema: Schema;
    readonly #input: HTMLInputElement;
    readonly #filterInput: HTMLInputElement;
    readonly #key: string;
    readonly #status: HTMLElement | null;
    readonly #columns: ListPart<string>;
    readonly #sort: ListPart<SortKey>;

    private constructor(root: HTMLElement) {
        this.root = root;
        this.#input = required<HTMLInputElement>(root, "[data-eb-report-input]");
        this.#filterInput = required<HTMLInputElement>(root, "[data-eb-filter-builder] [data-eb-input]");
        this.#key = this.#input.dataset.ebReportRoot ?? "";
        this.#status = root.querySelector<HTMLElement>("[data-eb-report-status]");

        // The filter builder's schema: the one the server checks the columns and sort against too
        const schemaScript = required(root, "[data-eb-filter-builder] script[data-eb-schema]");

        this.schema = JSON.parse(schemaScript.textContent ?? "") as Schema;

        const columnsPart = required(root, "[data-eb-columns]");
        const sortPart = required(root, "[data-eb-sort]");
        const layout = readLayout(this.#input.value, this.schema, {
            columns: Number(columnsPart.dataset.ebMax ?? "0"),
            sort: Number(sortPart.dataset.ebMax ?? "0"),
        });
        const pathStep = ownTemplate(root, "path-step");

        this.#columns = new ListPart(
            columnsPart,
            ownTemplate(root, "column"),
            pathStep,
            this.schema,
            layout.columns,
            (field) => field,
            (field) => {
                this.#announce(columnsPart.dataset.ebAdded, labelOf(this.schema, field));

                return field;
            },
            (row, field, index, part) => this.#drawColumn(part, row, field, index),
            () => this.#write(),
        );

        this.#sort = new ListPart(
            sortPart,
            ownTemplate(root, "sort"),
            pathStep,
            this.schema,
            layout.sort,
            (key) => key.field,
            (field) => {
                this.#announce(sortPart.dataset.ebAdded, labelOf(this.schema, field));

                return { field, direction: "Asc" };
            },
            (row, key, index, part) => this.#drawSort(part, row, key, index),
            () => this.#write(),
        );

        this.#write();

        root.addEventListener("eb:change", () => this.#write());
        root.closest("form")?.addEventListener("submit", () => this.#write());

        for (const link of root.querySelectorAll<HTMLAnchorElement>("[data-eb-report-link]"))
            link.addEventListener("click", (event) => {
                if (discards(this.#filterInput.value, this.layout) && !root.ownerDocument.defaultView!.confirm(root.dataset.ebConfirm ?? "")) event.preventDefault();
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
        return reportJson(this.#key, this.#filterInput.value, this.layout);
    }

    /** The columns and the sort, as they will be posted. */
    get layout(): ReportLayout {
        return { columns: [...this.#columns.items], sort: this.#sort.items.map((s) => ({ ...s })) };
    }

    /** Whether the filter has conditions, which choosing another root would discard. */
    get hasConditions(): boolean {
        return hasConditions(this.#filterInput.value);
    }

    #drawColumn(part: ListPart<string>, row: HTMLElement, field: string, index: number): void {
        const data = part.element.dataset;
        const label = labelOf(this.schema, field);
        const count = part.items.length;

        query(row, "[data-eb-label]").textContent = label;

        const moveButton = (selector: string, by: -1 | 1, text: string | undefined): void => {
            const button = query<HTMLButtonElement>(row, selector);
            const other = by < 0 ? "[data-eb-move-down]" : "[data-eb-move-up]";

            name(button, format(text ?? "", label));
            button.disabled = by < 0 ? index === 0 : index === count - 1;
            button.addEventListener("click", () => {
                if (!move(part.items, index, by)) return;

                const to = index + by;
                const atEdge = by < 0 ? to === 0 : to === count - 1;

                // Focus stays on the button that was pressed, unless the column is now at that end and it can't be
                part.draw({ index: to, control: atEdge ? other : selector });
                this.#announce(data.ebMoved, label, to + 1, count);
                this.#write();
            });
        };

        moveButton("[data-eb-move-up]", -1, data.ebMoveUp);
        moveButton("[data-eb-move-down]", 1, data.ebMoveDown);

        const remove = query<HTMLButtonElement>(row, "[data-eb-remove]");

        name(remove, format(data.ebRemoveLabel ?? "", label));
        remove.addEventListener("click", () => {
            part.remove(index);
            this.#announce(data.ebRemoved, label);
        });
    }

    #drawSort(part: ListPart<SortKey>, row: HTMLElement, key: SortKey, index: number): void {
        const data = part.element.dataset;
        const label = labelOf(this.schema, key.field);

        query(row, "[data-eb-label]").textContent = label;

        const direction = query<HTMLSelectElement>(row, "[data-eb-direction]");

        direction.setAttribute("aria-label", format(data.ebDirectionLabel ?? "", label));
        direction.value = key.direction;
        direction.addEventListener("change", () => {
            key.direction = direction.value === "Desc" ? "Desc" : "Asc";
            this.#write();
        });

        const remove = query<HTMLButtonElement>(row, "[data-eb-remove]");

        name(remove, format(data.ebRemoveLabel ?? "", label));
        remove.addEventListener("click", () => {
            part.remove(index);
            this.#announce(data.ebRemoved, label);
        });
    }

    #announce(text: string | undefined, ...values: (string | number)[]): void {
        if (this.#status && text) this.#status.textContent = format(text, ...values);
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

/** A button that shows a symbol is named for screen readers and voice control, and given the same text as a tip. */
function name(button: HTMLElement, text: string): void {
    button.setAttribute("aria-label", text);
    button.title = text;
}

/**
 * A template of the report builder's own view, not one of the filter builder's inside it (which has a `path-step`
 * of its own).
 */
function ownTemplate(root: HTMLElement, name: string): HTMLTemplateElement {
    const found = [...root.querySelectorAll<HTMLTemplateElement>(`template[data-eb-template="${name}"]`)].find(
        (t) => !t.closest("[data-eb-filter-builder]"),
    );

    if (!found) throw new Error(`The report builder's markup has no ${name} template. Keep the <template>s of the view.`);

    return found;
}
