/**
 * The filter builder: binds the model to the markup that the Razor view renders.
 *
 * The view supplies the structure (as <template>s) and the text; this file supplies the behaviour. It
 * finds each part by its `data-eb-*` attribute, so the markup can be restyled or rearranged freely as
 * long as those attributes stay.
 */

import * as M from "./model.js";
import type {
    ConditionNode,
    FieldSchema,
    FilterDocument,
    FilterNode,
    GroupNode,
    Issue,
    ManipulatorNode,
    ManipulatorSchema,
    OperationSchema,
    Schema,
} from "./types.js";

/** Prefix of the value of a field choice that adds a collection group instead of choosing a property. */
const COLLECTION_PREFIX = "collection:";

/** Prefix of the value of a field choice that follows a relationship instead of choosing a property. */
const RELATIONSHIP_PREFIX = "relationship:";

/** The value of the choice of the relationship the path has followed to, to ask whether it is set. */
const ITSELF = "@itself";

const CHANGE_EVENT = "eb:change";

/** What an incomplete condition gets, unless the view says otherwise with data-eb-invalid-class. */
const DEFAULT_INVALID_CLASS = "eb-invalid";

/** What each template must contain, besides what the script needs to find in the view itself. */
const REQUIRED_PARTS: Record<string, string[]> = {
    value: ['[data-eb-control="input"]', '[data-eb-control="select"]', "[data-eb-remove-value]"],
    "path-step": ["[data-eb-path-step]"],
    "manipulator-group": ["[data-eb-manipulator-group-title]", "[data-eb-manipulator-group-items]"],
    manipulator: ["[data-eb-manipulator]", "[data-eb-manipulator-label]", "[data-eb-manipulator-args]"],
};

interface Templates {
    group: HTMLTemplateElement;
    item: HTMLTemplateElement;
    condition: HTMLTemplateElement;
    value: HTMLTemplateElement;
    connector: HTMLTemplateElement;
    pathStep: HTMLTemplateElement;
    manipulatorGroup: HTMLTemplateElement;
    manipulator: HTMLTemplateElement;
    manipulatorArg: HTMLTemplateElement;
}

interface Parent {
    group: GroupNode;
    typeId: string;
    /** The collections the group is inside, outermost first, as a label (`Contacts › Owner › Contacts`); empty if it is in none */
    trail: string;
}

const instances = new WeakMap<HTMLElement, FilterBuilder>();

export class FilterBuilder {
    /** What can be filtered, as sent by the server. */
    readonly schema: Schema;

    readonly root: HTMLElement;

    #document: FilterDocument;
    readonly #input: HTMLInputElement;
    /** What the server rendered. A hidden input reflects its value into its attribute, so it can't be asked later. */
    readonly #renderedJson: string;
    readonly #templates: Templates;
    /** Whether the options panel of a condition is open. This is only about the display, so it is not posted. */
    readonly #optionsOpen = new WeakSet<ConditionNode>();
    /** The relationships a condition's property is being looked for through. It is not posted until a property is chosen. */
    readonly #paths = new WeakMap<ConditionNode, string>();
    readonly #elements = new Map<FilterNode, HTMLElement>();
    #showErrors = false;
    /** Where focus goes when the next render is done: this item, or failing that the add button of this group. */
    #focusAfterRender: FilterNode | undefined;
    #focusFallback: GroupNode | undefined;
    readonly #addButtons = new Map<GroupNode, HTMLElement>();
    /**
     * Each condition's number in the whole filter, in the order it reads. Controls are named by it ("Property 3"), as
     * screen readers and voice control list them by name alone, away from the group they are in.
     */
    readonly #numbers = new Map<ConditionNode, number>();
    /** How many bracketed groups, and how many groups on each collection, the render has named so far. */
    readonly #groupCounts = new Map<string, number>();
    #lastId = 0;
    #issues: Issue[] = [];

    private constructor(root: HTMLElement) {
        this.root = root;
        this.#input = query<HTMLInputElement>(root, "[data-eb-input]");
        this.#renderedJson = this.#input.value;
        this.schema = readSchema(root);
        this.#templates = {
            group: template(root, "group"),
            item: template(root, "item"),
            condition: template(root, "condition"),
            value: template(root, "value"),
            connector: template(root, "connector"),
            pathStep: template(root, "path-step"),
            manipulatorGroup: template(root, "manipulator-group"),
            manipulator: template(root, "manipulator"),
            manipulatorArg: template(root, "manipulator-arg"),
        };

        // Parts of the templates are only needed once a condition asks for them. Look now, so a view that
        // lost one fails when the page loads rather than on a click.
        for (const [name, selectors] of Object.entries(REQUIRED_PARTS))
            for (const selector of selectors) query(template(root, name).content, selector);

        this.#document = M.parseDocument(this.#input.value, this.schema);

        this.#bindForm();
        this.#render();
    }

    /**
     * Starts the filter builder on an element rendered by the view. Safe to call more than once for the
     * same element.
     */
    static attach(root: HTMLElement): FilterBuilder {
        let instance = instances.get(root);

        if (!instance) {
            instance = new FilterBuilder(root);
            instances.set(root, instance);
        }

        return instance;
    }

    /** The filter as it will be posted. */
    get json(): string {
        return M.serialise(this.#document);
    }

    get document(): FilterDocument {
        return this.#document;
    }

    /** What is incomplete, if anything. */
    get issues(): readonly Issue[] {
        return this.#issues;
    }

    /** Replaces the filter, such as with one loaded from somewhere else. */
    load(json: string | null | undefined): void {
        this.#document = M.parseDocument(json, this.schema);
        this.#showErrors = false;
        this.#render();
        this.#sync(false);
    }

    /**
     * Checks that the filter is complete, showing what is missing if it is not.
     * @returns true if it is complete
     */
    validate(): boolean {
        this.#showErrors = true;
        this.#sync(false);

        return this.#issues.length === 0;
    }

    // -- Rendering ----------------------------------------------------------------------------

    #render(): void {
        this.#elements.clear();
        this.#addButtons.clear();
        this.#numbers.clear();
        this.#groupCounts.clear();

        const host = query(this.root, "[data-eb-root]");

        host.replaceChildren(this.#renderGroup(this.#document.root, this.schema.root, undefined).element);
        this.#sync(false);

        const focus = this.#focusAfterRender && this.#elements.get(this.#focusAfterRender);
        const fallback = this.#focusFallback && this.#addButtons.get(this.#focusFallback);

        this.#focusAfterRender = undefined;
        this.#focusFallback = undefined;
        ((focus && firstControl(focus)) ?? fallback)?.focus();
    }

    /**
     * Something was removed from a group, which takes focus with it. Put it on whatever now sits in that place
     * or, failing that, before it, or on the group's "add condition" button when the group is empty.
     */
    #focusNear(group: GroupNode, index: number): void {
        this.#focusAfterRender = group.items[index] ?? group.items[index - 1];
        this.#focusFallback = group;
    }

    /** An id that is unique on the page, for pointing one part of a builder at another. */
    #id(kind: string): string {
        return `${this.root.id || "eb"}-${kind}-${++this.#lastId}`;
    }

    /**
     * @param typeId the type of the items in the group (the type its conditions are about)
     * @param parent the group this one is in, if any
     */
    #renderGroup(
        group: GroupNode,
        typeId: string,
        parent: Parent | undefined,
    ): { element: HTMLElement; name: string } {
        const labels = this.schema.labels;
        const element = clone(this.#templates.group);

        // Find this group's own parts before its items are added: an item can be a group too, with
        // parts of its own that would otherwise be found first.
        const title = query(element, "[data-eb-title]");
        const groupMatch = query<HTMLSelectElement>(element, "[data-eb-group-match]");
        const remove = query<HTMLButtonElement>(element, "[data-eb-remove-group]");
        const items = query(element, "[data-eb-items]");
        const empty = query(element, "[data-eb-empty]");
        const addCondition = query<HTMLButtonElement>(element, "[data-eb-add-condition]");
        const addGroup = query<HTMLButtonElement>(element, "[data-eb-add-group]");

        this.#elements.set(group, element);
        this.#addButtons.set(group, addCondition);

        // A group on a collection says which one, with the collections and relationships that lead to it, so a
        // collection inside a collection reads as part of the one around it. A plain group is still about the same items.
        const collection =
            parent && group.collection ? M.findField(this.schema, parent.typeId, group.collection) : undefined;
        const trail = group.collection
            ? [parent?.trail, collection?.label ?? group.collection].filter(Boolean).join(M.LABEL_SEPARATOR)
            : (parent?.trail ?? "");
        const name = this.#groupName(parent, group.collection ? trail : undefined);

        title.id = this.#id("title");
        title.textContent = group.collection ? labels.collectionGroup.replace("{0}", trail) : name;

        // Whether any item or every item of a collection has to satisfy the group
        groupMatch.hidden = !group.collection;
        groupMatch.options[0]!.text = labels.groupMatchAny;
        groupMatch.options[1]!.text = labels.groupMatchAll;
        groupMatch.value = group.match ?? "Any";
        groupMatch.setAttribute("aria-label", `${labels.groupMatch}: ${name}`);

        // A group is named after its heading. The heading of a collection's group is written to follow the choice of
        // any or every item, so its name has both ("Every item of Reviews where"), as the group is announced on its own
        const nameGroup = (): void => {
            if (group.collection) {
                element.removeAttribute("aria-labelledby");
                element.setAttribute("aria-label", `${groupMatch.selectedOptions[0]?.text ?? ""} ${title.textContent}`);
            } else element.setAttribute("aria-labelledby", title.id);
        };

        nameGroup();
        groupMatch.addEventListener("change", () => {
            if (groupMatch.value === "All") group.match = "All";
            else delete group.match;

            nameGroup();
            this.#changed();
        });

        // Every group has these buttons, so each says which group it is for
        remove.textContent = labels.removeGroup.replace("{0}", name);
        addCondition.textContent = labels.addCondition.replace("{0}", name);
        addGroup.textContent = labels.addGroup.replace("{0}", name);

        remove.hidden = !parent;
        remove.addEventListener("click", () => {
            if (!parent) return;

            const index = parent.group.items.indexOf(group);

            parent.group.items.splice(index, 1);
            this.#focusNear(parent.group, index);
            this.#render();
            this.#changed();
        });

        group.items.forEach((item, index) => {
            const li = clone(this.#templates.item);
            const rendered =
                item.type === "group"
                    ? this.#renderGroup(item, M.typeIdOf(this.schema, typeId, item), { group, typeId, trail })
                    : this.#renderCondition(item, typeId, group);

            li.append(rendered.element);

            // How an item joins the next belongs to the item, so the list only has items in it
            if (index < group.items.length - 1) li.append(this.#renderConnector(item, rendered.name));

            items.append(li);
        });

        empty.hidden = group.items.length > 0;

        addCondition.addEventListener("click", () => {
            const condition = M.newCondition();

            group.items.push(condition);
            this.#focusAfterRender = condition;
            this.#render();
            this.#changed();
        });

        addGroup.addEventListener("click", () => {
            const added = M.newGroup();
            const first = M.newCondition();

            added.items.push(first);
            group.items.push(added);
            this.#focusAfterRender = first;
            this.#render();
            this.#changed();
        });

        return { element, name };
    }

    /**
     * What a group is called in the names of its controls: the top level by its heading, a bracketed group by its
     * number, and a collection's group by the collection, with a number from the second group on the same collection.
     */
    #groupName(parent: Parent | undefined, collection: string | undefined): string {
        const labels = this.schema.labels;

        if (!parent) return labels.conditions;

        const key = collection === undefined ? "" : `:${collection}`;
        const count = (this.#groupCounts.get(key) ?? 0) + 1;

        this.#groupCounts.set(key, count);

        if (collection === undefined) return `${labels.group} ${count}`;

        return count === 1 ? collection : `${collection} ${count}`;
    }

    /** @param name what the item it follows is called */
    #renderConnector(item: FilterNode, name: string): HTMLElement {
        const element = clone(this.#templates.connector);
        const select = query<HTMLSelectElement>(element, "[data-eb-connector]");
        const labels = this.schema.labels;

        select.options[0]!.text = labels.and;
        select.options[1]!.text = labels.or;
        select.setAttribute("aria-label", labels.connector.replace("{0}", name));
        select.value = item.connector ?? "And";
        select.addEventListener("change", () => {
            item.connector = select.value === "Or" ? "Or" : "And";
            this.#changed();
        });

        return element;
    }

    #renderCondition(node: ConditionNode, typeId: string, parent: GroupNode): { element: HTMLElement; name: string } {
        const element = clone(this.#templates.condition);
        const fieldSelect = query<HTMLSelectElement>(element, "[data-eb-field]");
        const labels = this.schema.labels;
        const number = this.#numbers.size + 1;

        this.#elements.set(node, element);
        this.#numbers.set(node, number);

        this.#fillFields(element, typeId, node);

        // The items of a collection of plain values have nothing to choose between: the "property" is
        // the item itself, so there is nothing to ask
        const fields = M.typeOf(this.schema, typeId).fields;
        const implicitField = fields.length === 1 && fields[0]!.path === "" ? fields[0] : undefined;

        if (implicitField) {
            fieldSelect.hidden = true;

            if (!node.operation) M.chooseField(this.schema, typeId, node, implicitField);
        }

        fieldSelect.setAttribute("aria-label", `${labels.field} ${number}`);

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
            if (parent.items.includes(node) && restructures(fieldSelect.value)) choose(focus);
        };

        fieldSelect.addEventListener("keydown", (event) => {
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
        fieldSelect.addEventListener("pointerdown", () => (stepping = waiting = false));
        fieldSelect.addEventListener("blur", () => commit(false));
        fieldSelect.addEventListener("change", () => {
            waiting = stepping && restructures(fieldSelect.value);

            if (waiting) {
                // Not chosen yet: the condition list waits, as it does with nothing chosen
                M.chooseField(this.schema, typeId, node, undefined);
                this.#fillCondition(element, node, typeId);
                this.#changed();
            } else choose(true);
        });

        const choose = (focus: boolean): void => {
            const value = fieldSelect.value;
            const prefix = this.#paths.get(node) ?? "";

            if (value.startsWith(COLLECTION_PREFIX)) {
                // A collection is filtered in a group of its own, so this condition becomes one
                const group = M.newGroup(M.joinPath(prefix, value.slice(COLLECTION_PREFIX.length)));
                const first = M.newCondition();

                group.connector = node.connector ?? "And";
                group.items.push(first);
                parent.items[parent.items.indexOf(node)] = group;
                this.#focusAfterRender = first;
                this.#render();
            } else if (value.startsWith(RELATIONSHIP_PREFIX)) {
                // Follow the relationship: it moves into the path above, and the list now offers what it leads to
                this.#followTo(element, node, typeId, M.joinPath(prefix, value.slice(RELATIONSHIP_PREFIX.length)), focus);
            } else {
                const path = value === ITSELF ? prefix : M.joinPath(prefix, value);

                M.chooseField(this.schema, typeId, node, value === "" ? undefined : M.findField(this.schema, typeId, path));
                this.#fillCondition(element, node, typeId);
            }

            this.#changed();
        };

        const operationSelect = query<HTMLSelectElement>(element, "[data-eb-operation]");

        operationSelect.setAttribute("aria-label", `${labels.operation} ${number}`);
        operationSelect.addEventListener("change", () => {
            M.chooseOperation(this.schema, node, M.findOperation(this.schema, operationSelect.value));
            this.#fillCondition(element, node, typeId);
            this.#changed();
        });

        const removeCondition = query<HTMLButtonElement>(element, "[data-eb-remove]");

        removeCondition.setAttribute("aria-label", `${labels.removeCondition} ${number}`);
        removeCondition.title = `${labels.removeCondition} ${number}`;
        removeCondition.addEventListener("click", () => {
            const index = parent.items.indexOf(node);

            parent.items.splice(index, 1);
            this.#focusNear(parent, index);
            this.#render();
            this.#changed();
        });

        query<HTMLButtonElement>(element, "[data-eb-add-value]").addEventListener("click", () => {
            node.values.push("");
            this.#fillValues(
                element,
                node,
                typeId,
                M.findField(this.schema, typeId, node.field),
                M.findOperation(this.schema, node.operation),
            );
            [...element.querySelectorAll<HTMLElement>("[data-eb-value] [data-eb-control]")].at(-1)?.focus();
            this.#changed();
        });

        this.#bindOptions(element, node, number);
        this.#fillCondition(element, node, typeId);

        return { element, name: `${labels.operation} ${number}` };
    }

    /**
     * Fills in the choice of property, and the path of relationships above it that leads to the class the choice is
     * about. The relationships already followed are in the path, so the list only ever shows one class.
     */
    #fillFields(element: HTMLElement, typeId: string, node: ConditionNode): void {
        const labels = this.schema.labels;
        const select = query<HTMLSelectElement>(element, "[data-eb-field]");
        const path = query(element, "[data-eb-path]");
        const prefix = this.#paths.get(node) ?? M.pathOf(this.schema, typeId, node.field);
        const steps = M.followRelationships(this.schema, typeId, prefix)?.steps ?? [];

        this.#paths.set(node, prefix);

        // The path: where the list is looking, each step a way back
        path.replaceChildren();
        path.hidden = steps.length === 0;

        // The class being filtered comes first, so there is a way back to its own properties
        const crumbs =
            steps.length === 0
                ? []
                : [
                      { label: M.typeOf(this.schema, typeId).label, to: "" },
                      ...steps.map((step, index) => ({
                          label: step.label,
                          to: steps
                              .slice(0, index + 1)
                              .map((s) => s.path)
                              .join("."),
                      })),
                  ];

        crumbs.forEach((crumb, index) => {
            const item = clone(this.#templates.pathStep);
            const button = query<HTMLButtonElement>(item, "[data-eb-path-step]");
            const current = index === crumbs.length - 1;

            button.textContent = crumb.label;
            button.disabled = current;

            if (current) button.setAttribute("aria-current", "step");
            else button.setAttribute("aria-label", labels.pathBack.replace("{0}", crumb.label));

            button.addEventListener("click", () => {
                this.#followTo(element, node, typeId, crumb.to);
                this.#changed();
            });

            path.append(item);
        });

        // What can be chosen here
        const choices = M.choicesAt(this.schema, typeId, prefix);
        const properties: HTMLOptionElement[] = [];

        if (choices?.itself)
            properties.push(option(ITSELF, labels.relationshipItself.replace("{0}", steps.at(-1)?.label ?? "")));

        for (const field of choices?.properties ?? []) properties.push(option(field.path, field.label));

        const groups: [string, HTMLOptionElement[]][] = [
            [labels.properties, properties],
            [
                labels.collections,
                (choices?.collections ?? []).map((f) => option(COLLECTION_PREFIX + f.path, f.label)),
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

        const chosen = M.findField(this.schema, typeId, node.field);
        const value =
            chosen && M.pathOf(this.schema, typeId, node.field) === prefix
                ? chosen.kind === "object"
                    ? ITSELF
                    : (M.splitPath(node.field).at(-1) ?? "")
                : "";

        select.value = [...select.options].some((o) => o.value === value) ? value : "";
    }

    /**
     * Moves the path to a relationship (or back up it), which leaves no property chosen.
     * @param focus whether to put focus on the list; not when the user has just left it
     */
    #followTo(element: HTMLElement, node: ConditionNode, typeId: string, path: string, focus = true): void {
        this.#paths.set(node, path);
        M.chooseField(this.schema, typeId, node, undefined);
        this.#fillFields(element, typeId, node);
        this.#fillCondition(element, node, typeId);

        if (focus) query<HTMLSelectElement>(element, "[data-eb-field]").focus();
    }

    /** Brings the operation, values and options of a condition in line with its property and operation. */
    #fillCondition(element: HTMLElement, node: ConditionNode, typeId: string): void {
        const labels = this.schema.labels;
        const field = M.findField(this.schema, typeId, node.field);
        const operations = M.operationsFor(this.schema, field);
        const operationSelect = query<HTMLSelectElement>(element, "[data-eb-operation]");

        operationSelect.replaceChildren(option("", labels.operationPlaceholder));
        this.#appendOperations(operationSelect, operations);

        operationSelect.disabled = !field;
        operationSelect.value = operations.some((o) => o.name === node.operation) ? node.operation : "";

        const operation = M.findOperation(this.schema, operationSelect.value);

        this.#fillValues(element, node, typeId, field, operation);
        this.#fillOptions(element, node, field, operation);
    }

    /**
     * Adds the operations to the list. When some are custom they are listed under headings, the built-in
     * ones first.
     */
    #appendOperations(select: HTMLSelectElement, operations: OperationSchema[]): void {
        if (operations.every((o) => !o.group)) {
            for (const operation of operations) select.append(option(operation.name, operation.label));

            return;
        }

        const groups = new Map<string | undefined, OperationSchema[]>([[undefined, []]]);

        for (const operation of operations) {
            const members = groups.get(operation.group) ?? [];

            members.push(operation);
            groups.set(operation.group, members);
        }

        for (const [name, members] of groups) {
            if (members.length === 0) continue;

            const group = document.createElement("optgroup");

            group.label = name ?? this.schema.labels.standardGroup;

            for (const operation of members) group.append(option(operation.name, operation.label));

            select.append(group);
        }
    }

    #fillValues(
        element: HTMLElement,
        node: ConditionNode,
        typeId: string,
        field: FieldSchema | undefined,
        operation: OperationSchema | undefined,
    ): void {
        const labels = this.schema.labels;
        const container = query(element, "[data-eb-values]");
        const add = query<HTMLButtonElement>(element, "[data-eb-add-value]");

        container.replaceChildren();
        add.hidden = true;

        if (!field || !operation || operation.arity === "none") return;

        // A value is numbered by its condition and, when the condition has several, by its place among them
        const number = this.#numbers.get(node) ?? 0;
        const several = operation.arity === "many" && node.values.length > 1;

        node.values.forEach((value, index) => {
            const label =
                operation.arity === "two" ? (index === 0 ? labels.valueFrom : labels.valueTo) : labels.value;
            const place = several ? `${number}.${index + 1}` : `${number}`;
            const { row, control } = this.#createValue(field, value, `${label} ${place}`);

            // What the input shows may be tidier than what was loaded (for example, a date without its time)
            if (control.value !== value) node.values[index] = control.value;

            const update = (): void => {
                node.values[index] = control.value;
                this.#changed();
            };

            control.addEventListener("input", update);
            control.addEventListener("change", update);

            const joiner = row.querySelector<HTMLElement>("[data-eb-value-joiner]");

            if (joiner && operation.arity === "two" && index === 0) {
                joiner.textContent = labels.and.toLowerCase();
                joiner.hidden = false;
            }

            const remove = query<HTMLButtonElement>(row, "[data-eb-remove-value]");

            if (operation.arity === "many" && node.values.length > 1) {
                remove.hidden = false;
                remove.setAttribute("aria-label", `${labels.removeValue} ${place}`);
                remove.title = `${labels.removeValue} ${place}`;
                remove.addEventListener("click", () => {
                    node.values.splice(index, 1);
                    this.#fillValues(element, node, typeId, field, operation);

                    const controls = [...container.querySelectorAll<HTMLElement>("[data-eb-control]")];

                    controls[Math.min(index, controls.length - 1)]?.focus();
                    this.#changed();
                });
            }

            container.append(row);
        });

        add.hidden = operation.arity !== "many";
    }

    /** One value of a condition, made from the view's template: a box, or a list of choices. */
    #createValue(
        field: FieldSchema,
        value: string,
        label: string,
    ): { row: HTMLElement; control: HTMLInputElement | HTMLSelectElement } {
        const labels = this.schema.labels;
        const row = clone(this.#templates.value);
        const input = query<HTMLInputElement>(row, '[data-eb-control="input"]');
        const select = query<HTMLSelectElement>(row, '[data-eb-control="select"]');
        let control: HTMLInputElement | HTMLSelectElement;

        if (field.input === "select" || field.input === "boolean") {
            const choices =
                field.input === "boolean"
                    ? [
                          { value: "true", label: labels.yes },
                          { value: "false", label: labels.no },
                      ]
                    : (field.options ?? []);

            input.remove();
            select.append(option("", ""));

            for (const choice of choices) select.append(option(choice.value, choice.label));

            select.value = choices.some((c) => c.value === value) ? value : "";
            control = select;
        } else {
            select.remove();
            input.type = ["number", "date", "time", "datetime-local"].includes(field.input) ? field.input : "text";

            if (field.input === "number") {
                input.step = field.step ?? "any";
                input.inputMode = field.step === "1" ? "numeric" : "decimal";
            }

            input.value = tidyForInput(field.input, value);
            control = input;
        }

        control.setAttribute("aria-label", label);

        const caption = row.querySelector<HTMLElement>("[data-eb-value-label]");

        if (caption) caption.textContent = label;

        return { row, control };
    }

    #bindOptions(element: HTMLElement, node: ConditionNode, number: number): void {
        const toggle = query<HTMLButtonElement>(element, "[data-eb-toggle-options]");
        const panel = query(element, "[data-eb-options]");

        toggle.setAttribute("aria-label", `${this.schema.labels.options} ${number}`);
        toggle.title = `${this.schema.labels.options} ${number}`;

        panel.id = this.#id("options");
        toggle.setAttribute("aria-controls", panel.id);

        toggle.addEventListener("click", () => {
            const open = !this.#optionsOpen.has(node);

            if (open) this.#optionsOpen.add(node);
            else this.#optionsOpen.delete(node);

            toggle.setAttribute("aria-expanded", String(open));
            panel.hidden = !open;
        });

        const match = query<HTMLSelectElement>(element, "[data-eb-match]");

        match.addEventListener("change", () => {
            node.match = match.value === "All" ? "All" : "Any";
            this.#changed();
        });

        this.#buildManipulators(element, node);
    }

    /**
     * Lists the adjustments the schema offers, from the view's templates: a checkbox for each, with a box for
     * each thing it asks for, under a heading for the group (built-in or custom) it belongs to.
     */
    #buildManipulators(element: HTMLElement, node: ConditionNode): void {
        const labels = this.schema.labels;
        const host = query(element, "[data-eb-manipulators]");
        const groups = new Map<string | undefined, HTMLElement>();
        const headings = new Set(this.schema.manipulators.map((m) => m.group)).size > 1;

        host.replaceChildren();

        for (const manipulator of this.schema.manipulators) {
            let items = groups.get(manipulator.group);

            if (!items) {
                const group = clone(this.#templates.manipulatorGroup);
                const title = query(group, "[data-eb-manipulator-group-title]");

                title.textContent = manipulator.group ?? labels.standardGroup;
                title.hidden = !headings;
                items = query(group, "[data-eb-manipulator-group-items]");
                groups.set(manipulator.group, items);
                host.append(group);
            }

            items.append(this.#createManipulator(manipulator, node));
        }
    }

    #createManipulator(manipulator: ManipulatorSchema, node: ConditionNode): HTMLElement {
        const item = clone(this.#templates.manipulator);
        const box = query<HTMLInputElement>(item, "[data-eb-manipulator]");
        const args = query(item, "[data-eb-manipulator-args]");

        item.setAttribute("data-eb-manipulator-item", manipulator.name);
        box.setAttribute("data-eb-manipulator", manipulator.name);
        query(item, "[data-eb-manipulator-label]").textContent = manipulator.label;

        const inputs = manipulator.parameters.map((parameter) => {
            const input = clone<HTMLInputElement>(this.#templates.manipulatorArg);

            input.placeholder = parameter.label;
            input.setAttribute("aria-label", `${manipulator.label}: ${parameter.label}`);
            args.append(input);

            return input;
        });

        const current = (): ManipulatorNode =>
            inputs.length > 0
                ? { name: manipulator.name, args: inputs.map((input) => input.value) }
                : { name: manipulator.name };

        box.addEventListener("change", () => {
            args.hidden = !box.checked || inputs.length === 0;
            M.toggleManipulator(node, current(), box.checked);
            this.#changed();
        });

        for (const input of inputs)
            input.addEventListener("input", () => {
                M.toggleManipulator(node, current(), true);
                this.#changed();
            });

        return item;
    }

    #fillOptions(
        element: HTMLElement,
        node: ConditionNode,
        field: FieldSchema | undefined,
        operation: OperationSchema | undefined,
    ): void {
        const toggle = query<HTMLButtonElement>(element, "[data-eb-toggle-options]");
        const panel = query(element, "[data-eb-options]");
        const matchWrap = query(element, "[data-eb-match-wrap]");
        const manipulatorsWrap = query(element, "[data-eb-manipulators-wrap]");

        matchWrap.hidden = !(operation?.supportsMatch && operation.arity === "many");

        const suited = new Set(M.manipulatorsFor(this.schema, field).map((m) => m.name));
        const takesValues = operation !== undefined && operation.arity !== "none";

        for (const item of element.querySelectorAll<HTMLElement>("[data-eb-manipulator-item]")) {
            const name = item.getAttribute("data-eb-manipulator-item") ?? "";
            const applied = M.hasManipulator(node, name);
            const inputs = [...item.querySelectorAll<HTMLInputElement>("[data-eb-manipulator-arg]")];

            item.hidden = !(takesValues && suited.has(name));
            query<HTMLInputElement>(item, "[data-eb-manipulator]").checked = applied !== undefined;
            inputs.forEach((input, index) => (input.value = applied?.args?.[index] ?? ""));
            query(item, "[data-eb-manipulator-args]").hidden = applied === undefined || inputs.length === 0;
        }

        for (const group of element.querySelectorAll<HTMLElement>("[data-eb-manipulator-group]"))
            group.hidden = ![...group.querySelectorAll<HTMLElement>("[data-eb-manipulator-item]")].some((i) => !i.hidden);

        manipulatorsWrap.hidden = [...element.querySelectorAll<HTMLElement>("[data-eb-manipulator-item]")].every((i) => i.hidden);

        const available = !matchWrap.hidden || !manipulatorsWrap.hidden;

        toggle.hidden = !available;

        if (!available) this.#optionsOpen.delete(node);

        const open = available && this.#optionsOpen.has(node);

        toggle.setAttribute("aria-expanded", String(open));
        toggle.toggleAttribute("data-eb-active", M.hasAdvancedOptions(node, this.schema));
        panel.hidden = !open;

        const match = query<HTMLSelectElement>(element, "[data-eb-match]");

        match.value = node.match ?? operation?.defaultMatch ?? "Any";
    }

    // -- Keeping the page and the posted value in step --------------------------------------

    /** Something was changed by the user. */
    #changed(): void {
        this.#sync(true);
    }

    #sync(announce: boolean): void {
        this.#input.value = M.serialise(this.#document);
        this.#issues = M.findIssues(this.schema, this.#document.root, this.schema.root);

        const labels = this.schema.labels;
        const invalid = (this.root.dataset.ebInvalidClass ?? DEFAULT_INVALID_CLASS).split(/\s+/).filter(Boolean);

        for (const [node, element] of this.#elements) {
            const issue = this.#issues.find((i) => i.node === node);
            const show = this.#showErrors && issue !== undefined;

            for (const name of invalid) element.classList.toggle(name, show);

            if (node.type === "condition") {
                query(element, "[data-eb-toggle-options]").toggleAttribute(
                    "data-eb-active",
                    M.hasAdvancedOptions(node, this.schema),
                );

                const error = query(element, "[data-eb-error]");

                error.hidden = !show;
                error.textContent = show ? (issue?.message ?? "") : "";
            }
        }

        const summary = this.root.querySelector<HTMLElement>("[data-eb-summary]");

        if (summary) {
            const text = M.describe(this.schema, this.#document);

            summary.textContent = this.#showErrors && this.#issues.length > 0 ? `${text} ${labels.incomplete}` : text;
        }

        if (announce)
            this.root.dispatchEvent(
                new CustomEvent(CHANGE_EVENT, {
                    bubbles: true,
                    detail: { json: this.json, document: this.#document },
                }),
            );
    }

    #bindForm(): void {
        const form = this.root.closest("form");

        if (!form) return;

        form.addEventListener("submit", (event) => {
            if (this.root.hasAttribute("data-eb-novalidate")) return;

            if (!this.validate()) {
                event.preventDefault();

                const first = this.#issues[0];
                const element = first && this.#elements.get(first.node);

                (element && firstControl(element))?.focus();
            }
        });

        // A reset puts back what the server rendered
        form.addEventListener("reset", () => {
            setTimeout(() => this.load(this.#renderedJson), 0);
        });
    }
}

// -- Small helpers ------------------------------------------------------------------------

function query<T extends HTMLElement = HTMLElement>(scope: ParentNode, selector: string): T {
    const found = scope.querySelector<T>(selector);

    if (!found)
        throw new Error(
            `The filter builder could not find "${selector}". If the view was customised, keep its data-eb-* attributes.`,
        );

    return found;
}

/**
 * The first control in an element that can take focus. One that is hidden or disabled ignores focus() and leaves
 * it on the page, as the property list of a collection of plain values does.
 */
function firstControl(scope: HTMLElement): HTMLElement | undefined {
    return [...scope.querySelectorAll<HTMLElement>("select, input, button")].find(
        (control) => !control.closest("[hidden]") && !control.matches(":disabled"),
    );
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

function template(root: HTMLElement, name: string): HTMLTemplateElement {
    return query<HTMLTemplateElement>(root, `template[data-eb-template="${name}"]`);
}

function clone<T extends HTMLElement = HTMLElement>(source: HTMLTemplateElement): T {
    const element = source.content.firstElementChild?.cloneNode(true);

    if (!(element instanceof HTMLElement)) throw new Error("A filter builder template is empty.");

    return element as T;
}

function readSchema(root: HTMLElement): Schema {
    const script = query(root, "script[data-eb-schema]");

    return JSON.parse(script.textContent ?? "") as Schema;
}

function option(value: string, text: string): HTMLOptionElement {
    const element = document.createElement("option");

    element.value = value;
    element.textContent = text;

    return element;
}

/** Puts a value in the form that a date or time input accepts. */
export function tidyForInput(input: string, value: string): string {
    if (input === "date") return /^\d{4}-\d{2}-\d{2}/.test(value) ? value.slice(0, 10) : value;

    if (input === "datetime-local") {
        const text = value.replace(" ", "T");

        // Seconds that are zero only get in the way of a picker that works in minutes
        return /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:00$/.test(text) ? text.slice(0, 16) : text;
    }

    return value;
}
