/**
 * The path picker: a list of what can be chosen in one class, below the path of relationships that led there. Choosing
 * a relationship moves it into the path and the list then offers what it leads to; each earlier step of the path is a
 * way back. It needs the markup of the filter builder's condition: `[data-eb-path]` and `[data-eb-field]`, and the
 * `path-step` template.
 */

import * as M from "./model.js";
import type { Schema } from "./types.js";

/** Prefix of the value of a field choice that adds a collection group instead of choosing a property. */
const COLLECTION_PREFIX = "collection:";

/** Prefix of the value of a field choice that follows a relationship instead of choosing a property. */
const RELATIONSHIP_PREFIX = "relationship:";

/** The value of the choice of the relationship the path has followed to, to ask whether it is set. */
const ITSELF = "@itself";

/** What was chosen: a property by its whole path (none while nothing is), or a collection to filter on its own. */
export type PickerChoice = { field: string | undefined } | { collection: string };

export interface PickerOptions {
    schema: Schema;
    /** The class the paths start from */
    typeId: string;
    /** One step of the path: a way back to it */
    pathStep: HTMLTemplateElement;
    /** The relationships the list was looking through, if it is drawn again; otherwise those of what is chosen */
    prefix?: string;
    /** Told whenever the relationships the list looks through change, so they can be given back as `prefix` */
    remember?(prefix: string): void;
    /** The whole path of the property chosen now, or "" */
    chosen(): string;
    /** Told what the user chose. A relationship is not a choice: the picker follows it itself */
    choose(choice: PickerChoice): void;
    /** Whether the picker is still on the page; committing a choice can replace it */
    live?(): boolean;
    /** Whether to offer collections, which the filter groups on; a column or a sort key can't be one. Offered unless false */
    collections?: boolean;
    /** Whether to offer a relationship that has been followed, to ask whether it is set; it is not a value. Offered unless false */
    itself?: boolean;
    /** Whether to leave a property out of the list, by its whole path, such as one that is already a column */
    hides?(path: string): boolean;
}

export class PathPicker {
    readonly select: HTMLSelectElement;
    readonly #path: HTMLElement;
    readonly #options: PickerOptions;
    #prefix: string;

    constructor(scope: HTMLElement, options: PickerOptions) {
        this.select = query<HTMLSelectElement>(scope, "[data-eb-field]");
        this.#path = query(scope, "[data-eb-path]");
        this.#options = options;
        this.#prefix = options.prefix ?? M.pathOf(options.schema, options.typeId, options.chosen());
        options.remember?.(this.#prefix);
        this.#bindKeyboard();
    }

    /** The relationships the list is looking through ("" for the class itself). */
    get prefix(): string {
        return this.#prefix;
    }

    /**
     * Fills in the choice of property, and the path of relationships above it that leads to the class the choice is
     * about. The relationships already followed are in the path, so the list only ever shows one class.
     */
    render(): void {
        const { schema, typeId } = this.#options;
        const labels = schema.labels;
        const select = this.select;
        const path = this.#path;
        const prefix = this.#prefix;
        const steps = M.followRelationships(schema, typeId, prefix)?.steps ?? [];

        // The path: where the list is looking, each step a way back
        path.replaceChildren();
        path.hidden = steps.length === 0;

        // The class being filtered comes first, so there is a way back to its own properties
        const crumbs =
            steps.length === 0
                ? []
                : [
                      { label: M.typeOf(schema, typeId).label, to: "" },
                      ...steps.map((step, index) => ({
                          label: step.label,
                          to: steps
                              .slice(0, index + 1)
                              .map((s) => s.path)
                              .join("."),
                      })),
                  ];

        crumbs.forEach((crumb, index) => {
            const item = clone(this.#options.pathStep);
            const button = query<HTMLButtonElement>(item, "[data-eb-path-step]");
            const current = index === crumbs.length - 1;

            button.textContent = crumb.label;
            button.disabled = current;

            if (current) button.setAttribute("aria-current", "step");
            else button.setAttribute("aria-label", labels.pathBack.replace("{0}", crumb.label));

            button.addEventListener("click", () => this.followTo(crumb.to));

            path.append(item);
        });

        // What can be chosen here
        const choices = M.choicesAt(schema, typeId, prefix);
        const properties: HTMLOptionElement[] = [];

        const { collections = true, itself = true, hides } = this.#options;

        if (choices?.itself && itself)
            properties.push(option(ITSELF, labels.relationshipItself.replace("{0}", steps.at(-1)?.label ?? "")));

        for (const field of choices?.properties ?? [])
            if (!hides?.(M.joinPath(prefix, field.path))) properties.push(option(field.path, field.label));

        const groups: [string, HTMLOptionElement[]][] = [
            [labels.properties, properties],
            [
                labels.collections,
                (collections ? (choices?.collections ?? []) : []).map((f) => option(COLLECTION_PREFIX + f.path, f.label)),
            ],
            [
                labels.relationships,
                (choices?.relationships ?? []).map((f) => option(RELATIONSHIP_PREFIX + f.path, f.label)),
            ],
        ];
        const offered = groups.filter(([, options]) => options.length > 0);

        select.replaceChildren(option("", labels.fieldPlaceholder));

        for (const [heading, options] of offered) {
            // A class with nothing but properties has no need of a heading
            if (offered.length === 1) {
                select.append(...options);

                continue;
            }

            const group = document.createElement("optgroup");

            group.label = heading;
            group.append(...options);
            select.append(group);
        }

        const field = this.#options.chosen();
        const chosen = M.findField(schema, typeId, field);
        const value =
            chosen && M.pathOf(schema, typeId, field) === prefix
                ? chosen.kind === "object"
                    ? ITSELF
                    : (M.splitPath(field).at(-1) ?? "")
                : "";

        select.value = [...select.options].some((o) => o.value === value) ? value : "";
    }

    /**
     * Moves the path to a relationship (or back up it), which leaves no property chosen.
     * @param focus whether to put focus on the list; not when the user has just left it
     */
    followTo(path: string, focus = true): void {
        this.#prefix = path;
        this.#options.remember?.(path);
        this.#options.choose({ field: undefined });
        this.render();

        if (focus) this.select.focus();
    }

    #bindKeyboard(): void {
        const select = this.select;

        // On a closed list the arrow keys and type-ahead change the value, and fire "change", at every option they
        // pass. A collection or a relationship restructures the row, so one reached that way waits to be committed
        // (Enter, or leaving the list) instead of acting under the cursor (WCAG 3.2.2). A choice made with the
        // pointer, or in an open list, is committed when it is made.
        let stepping = false;
        let waiting = false;

        const restructures = (value: string): boolean =>
            value.startsWith(COLLECTION_PREFIX) || value.startsWith(RELATIONSHIP_PREFIX);

        const commit = (focus: boolean): void => {
            stepping = waiting = false;

            // Committing a collection replaces the condition, and Chromium blurs the old list while it is removed
            if ((this.#options.live?.() ?? true) && restructures(select.value)) this.#choose(focus);
        };

        select.addEventListener("keydown", (event) => {
            // Only a choice that is waiting takes Enter, which otherwise opens the list (Chromium) or closes an open
            // one on its choice (Firefox)
            if (event.key === "Enter" && waiting) {
                event.preventDefault();
                commit(true);

                return;
            }

            stepping = stepsThroughList(event);

            // A key that opens the list starts a choice of its own, made when the list closes
            if (!stepping) waiting = false;
        });
        select.addEventListener("pointerdown", () => (stepping = waiting = false));
        select.addEventListener("blur", () => commit(false));
        select.addEventListener("change", () => {
            waiting = stepping && restructures(select.value);

            // Not chosen yet: what depends on the choice waits, as it does with nothing chosen
            if (waiting) this.#options.choose({ field: undefined });
            else this.#choose(true);
        });
    }

    #choose(focus: boolean): void {
        const value = this.select.value;
        const prefix = this.#prefix;

        if (value.startsWith(COLLECTION_PREFIX))
            this.#options.choose({ collection: M.joinPath(prefix, value.slice(COLLECTION_PREFIX.length)) });
        // Follow the relationship: it moves into the path above, and the list now offers what it leads to
        else if (value.startsWith(RELATIONSHIP_PREFIX))
            this.followTo(M.joinPath(prefix, value.slice(RELATIONSHIP_PREFIX.length)), focus);
        else this.#options.choose({ field: value === "" ? undefined : value === ITSELF ? prefix : M.joinPath(prefix, value) });
    }
}

/** Keys that move the choice of a closed list by one option, or to the one whose name is being typed. */
const STEP_KEYS = new Set(["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Home", "End", "PageUp", "PageDown"]);

/**
 * Whether a key changes the value of a closed list as it passes. Alt+Down, F4 and Space open the list instead, and
 * Enter commits it.
 */
function stepsThroughList(event: KeyboardEvent): boolean {
    if (event.altKey || event.ctrlKey || event.metaKey) return false;

    return STEP_KEYS.has(event.key) || (event.key.length === 1 && event.key !== " ");
}

export function query<T extends HTMLElement = HTMLElement>(scope: ParentNode, selector: string): T {
    const found = scope.querySelector<T>(selector);

    if (!found)
        throw new Error(
            `The filter builder could not find "${selector}". If the view was customised, keep its data-eb-* attributes.`,
        );

    return found;
}

export function clone<T extends HTMLElement = HTMLElement>(source: HTMLTemplateElement): T {
    const element = source.content.firstElementChild?.cloneNode(true);

    if (!(element instanceof HTMLElement)) throw new Error("A filter builder template is empty.");

    return element as T;
}

export function option(value: string, text: string): HTMLOptionElement {
    const element = document.createElement("option");

    element.value = value;
    element.textContent = text;

    return element;
}
