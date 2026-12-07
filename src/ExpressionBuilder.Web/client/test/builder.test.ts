import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { FilterBuilder, tidyForInput } from "../src/builder.js";
import { addCondition, all, choose, click, conditions, fill, one, optionTexts, personSchema, posted, press, render, type, viewHtml } from "./helpers.js";

const schema = personSchema();

function doc(...items: unknown[]) {
    return { version: 1, root: { type: "group", connector: "And", items } };
}

function condition(field: string, operation: string, values: string[], extra: object = {}) {
    return { type: "condition", connector: "And", field, operation, values, ...extra };
}

describe("starting", () => {
    it("shows an empty filter, its heading and what it means", () => {
        const page = render();

        assert.equal(one(page.root, "[data-eb-title]").textContent, "Conditions");
        assert.equal(conditions(page).length, 0);
        assert.equal(one(page.root, "[data-eb-empty]").hidden, false);
        assert.equal(one(page.root, "[data-eb-remove-group]").hidden, true, "the top level group can't be removed");
        assert.equal(one(page.root, "[data-eb-summary]").textContent, schema.labels.summaryEmpty);
    });

    it("posts a valid empty document", () => {
        const page = render();

        assert.deepEqual(posted(page), { version: 1, root: { type: "group", connector: "And", items: [] } });
    });

    it("is only started once for an element", () => {
        const page = render();

        assert.equal(FilterBuilder.attach(page.root), page.builder);
    });

    it("starts every builder on the page", async () => {
        const { initialise } = await import("../src/index.js");
        const page = render();

        assert.equal(initialise(page.document).length, 1);
    });

    it("explains what's wrong if the view has lost a part", () => {
        const page = render();
        const broken = page.document.createElement("div");

        broken.innerHTML = viewHtml(schema, "").replace("data-eb-add-group", "data-eb-nope");
        page.document.body.append(broken);

        assert.throws(() => FilterBuilder.attach(broken.querySelector<HTMLElement>("[data-eb-filter-builder]")!), /keep its data-eb-\* attributes/);
    });

    it("loads a filter that was posted earlier", () => {
        const page = render(
            doc(
                condition("Name", "Contains", ["bike"], { connector: "Or" }),
                { type: "group", connector: "And", items: [condition("Age", "Between", ["20", "30"])] },
                { type: "group", connector: "And", collection: "Contacts", items: [condition("Value", "StartsWith", ["0"])] },
            ),
        );

        assert.equal(conditions(page).length, 3);
        assert.equal(all(page.root, "[data-eb-group]").length, 3);
        assert.deepEqual(
            all(page.root, "[data-eb-title]").map((t) => t.textContent),
            ["Conditions", "Group 1", "of Contacts where"],
        );
        assert.equal(one(page.root, "[data-eb-summary]").textContent, 'Name contains "bike" or (Age is between "20" and "30") and any item of contacts where (Value starts with "0")');
        assert.deepEqual(
            posted(page),
            doc(
                condition("Name", "Contains", ["bike"], { connector: "Or" }),
                { type: "group", connector: "And", items: [condition("Age", "Between", ["20", "30"])] },
                { type: "group", connector: "And", collection: "Contacts", items: [condition("Value", "StartsWith", ["0"])] },
            ),
        );
    });

    it("starts empty if what was posted can't be read", () => {
        const page = render("this is not json");

        assert.equal(conditions(page).length, 0);
    });
});

describe("choosing a property, a condition and a value", () => {
    it("offers the properties, the collections and the relationships in groups of their own", () => {
        const page = render();
        const select = one(addCondition(page), "[data-eb-field]");
        const texts = optionTexts(select);
        const groups = [...select.querySelectorAll("optgroup")].map((g) => g.label);

        assert.equal(texts[0], schema.labels.fieldPlaceholder);
        assert.deepEqual(groups, [schema.labels.properties, schema.labels.collections, schema.labels.relationships]);
        assert.ok(select.querySelector("optgroup > option[value='Name']"));
        assert.ok(select.querySelector("optgroup > option[value='collection:Contacts']"));
        assert.ok(select.querySelector("optgroup > option[value='relationship:Home']"));
        assert.ok(!select.querySelector(":scope > option[value='Name']"), "properties are in their group");
        assert.ok(!texts.includes("Home address › Postcode"), "what a relationship leads to is not mixed in");
        assert.ok(!texts.includes("Postcode"));
        assert.ok(!texts.includes("Secret"));
    });

    it("has no headings when a class has nothing but properties", () => {
        const page = render();

        choose(one(addCondition(page), "[data-eb-field]"), "collection:Tags");

        const select = one(conditions(page)[0]!, "[data-eb-field]");

        assert.equal(select.querySelectorAll("optgroup").length, 0);
    });

    it("selects the first suitable condition, so only a value is left to type", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Name");

        const operation = one<HTMLSelectElement>(row, "[data-eb-operation]");

        assert.equal(operation.value, "Equal");
        assert.equal(operation.disabled, false);
        assert.ok(optionTexts(operation).includes("Contains"));
        assert.ok(!optionTexts(operation).includes("Is greater than"));
    });

    it("keeps the condition disabled until a property is chosen", () => {
        const page = render();
        const row = addCondition(page);

        assert.equal(one<HTMLSelectElement>(row, "[data-eb-operation]").disabled, true);
        assert.equal(all(row, "[data-eb-values] *").length, 0);
    });

    it("posts what was chosen and typed", () => {
        const page = render();

        fill(addCondition(page), "Name", "Contains", "bike");

        assert.deepEqual(posted(page).root.items, [condition("Name", "Contains", ["bike"])]);
        assert.equal(one(page.root, "[data-eb-summary]").textContent, 'Name contains "bike"');
    });

    it("lets a number be typed as a number", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Age", "Equal");

        const input = one<HTMLInputElement>(row, "[data-eb-values] input");

        assert.equal(input.type, "number");
        assert.equal(input.step, "1");

        fill(row, "Salary");
        assert.equal(one<HTMLInputElement>(row, "[data-eb-values] input").step, "any");
    });

    it("gives a range two boxes", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Age", "Between", "20", "30");

        assert.equal(all(row, "[data-eb-values] input").length, 2);
        assert.equal(one(row, ".eb-value-joiner").textContent, "and");
        assert.deepEqual(posted(page).root.items[0].values, ["20", "30"]);
    });

    it("lets several values be added and removed", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Id", "In", "1");

        assert.equal(all(row, ".eb-value").length, 1);
        assert.equal(all(row, ".eb-btn-remove-value:not([hidden])").length, 0, "there is no point removing the only value");

        click(one(row, ".eb-btn-add-value"));
        click(one(row, ".eb-btn-add-value"));
        all(row, ".eb-value input").forEach((input, i) => type(input, String(i + 1)));

        assert.deepEqual(posted(page).root.items[0].values, ["1", "2", "3"]);

        click(all(row, ".eb-btn-remove-value:not([hidden])")[1]!);

        assert.deepEqual(posted(page).root.items[0].values, ["1", "3"]);
        assert.deepEqual(
            all(row, ".eb-value input").map((i) => (i as HTMLInputElement).value),
            ["1", "3"],
        );
    });

    it("shows nothing to type for a condition with no value", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Email", "IsNull");

        assert.equal(all(row, "[data-eb-values] *").length, 0);
        assert.deepEqual(posted(page).root.items[0].values, []);
    });

    it("offers an enum's members, and posts the member's name", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Favourite", "Equal");

        const select = one<HTMLSelectElement>(row, "[data-eb-values] select");

        assert.deepEqual(optionTexts(select), ["", "Red", "Green", "Deep blue"]);

        choose(select, "Blue");

        assert.deepEqual(posted(page).root.items[0].values, ["Blue"]);
    });

    it("offers yes and no for a boolean", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Active", "Equal");
        choose(one(row, "[data-eb-values] select"), "true");

        assert.deepEqual(optionTexts(one(row, "[data-eb-values] select")), ["", "Yes", "No"]);
        assert.deepEqual(posted(page).root.items[0].values, ["true"]);
    });

    it("uses the right kind of box for dates and times", () => {
        const page = render();
        const row = addCondition(page);
        const kind = (field: string) => (fill(row, field, "Equal"), one<HTMLInputElement>(row, "[data-eb-values] input").type);

        assert.equal(kind("Born"), "date");
        assert.equal(kind("LastSeen"), "datetime-local");
        assert.equal(kind("Joined"), "date");
        assert.equal(kind("StartsAt"), "time");
        assert.equal(kind("Name"), "text");
        assert.equal(kind("Reference"), "text");
    });

    it("tidies a loaded date to what the box can show, and posts that", () => {
        const page = render(doc(condition("Born", "Equal", ["1912-06-23T00:00:00"]), condition("LastSeen", "Equal", ["2024-01-10T09:30:00"])));

        assert.deepEqual(
            all(page.root, "[data-eb-values] input").map((i) => (i as HTMLInputElement).value),
            ["1912-06-23", "2024-01-10T09:30"],
        );
        assert.deepEqual(posted(page).root.items.map((i: { values: string[] }) => i.values[0]), ["1912-06-23", "2024-01-10T09:30"]);
    });

    it("keeps the condition when the property changes to one that suits it", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Name", "Contains", "x");
        choose(one(row, "[data-eb-field]"), "Email");

        assert.deepEqual(posted(page).root.items, [condition("Email", "Contains", ["x"])]);
        assert.equal(one<HTMLInputElement>(row, "[data-eb-values] input").value, "x");
    });

    it("clears the value when the property changes to a different kind", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Name", "Equal", "x");
        choose(one(row, "[data-eb-field]"), "Age");

        assert.deepEqual(posted(page).root.items, [condition("Age", "Equal", [""])]);
    });

    it("can go back to no property", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Name", "Equal", "x");
        choose(one(row, "[data-eb-field]"), "");

        assert.deepEqual(posted(page).root.items, [condition("", "", [])]);
        assert.equal(one<HTMLSelectElement>(row, "[data-eb-operation]").disabled, true);
    });
});

describe("joining, grouping and removing", () => {
    it("puts a connector between conditions and joins to the next", () => {
        const page = render();

        fill(addCondition(page), "Name", "Equal", "a");
        fill(addCondition(page), "Name", "Equal", "b");

        const connectors = all(page.root, "[data-eb-connector]") as HTMLSelectElement[];

        assert.equal(connectors.length, 1);
        assert.deepEqual(optionTexts(connectors[0]!), ["And", "Or"]);

        choose(connectors[0]!, "Or");

        assert.equal(posted(page).root.items[0].connector, "Or");
        assert.equal(one(page.root, "[data-eb-summary]").textContent, 'Name equals "a" or Name equals "b"');
    });

    it("adds a group with a condition ready to fill in, and can remove it", () => {
        const page = render();

        click(one(page.root, "[data-eb-add-group]"));

        assert.equal(all(page.root, "[data-eb-group]").length, 2);
        assert.equal(conditions(page).length, 1);
        assert.equal(page.document.activeElement?.hasAttribute("data-eb-field"), true, "focus moves to the new condition");

        fill(conditions(page)[0]!, "Name", "Equal", "a");
        assert.equal(posted(page).root.items[0].type, "group");

        const group = all(page.root, "[data-eb-group]")[1]!;

        click(one(group, "[data-eb-remove-group]"));

        assert.equal(all(page.root, "[data-eb-group]").length, 1);
        assert.deepEqual(posted(page).root.items, []);
    });

    it("adds a condition inside a group", () => {
        const page = render();

        click(one(page.root, "[data-eb-add-group]"));
        click(one(all(page.root, "[data-eb-group]")[1]!, "[data-eb-add-condition]"));

        assert.equal(posted(page).root.items[0].items.length, 2);
    });

    it("gives every group its own buttons, however deeply it is nested", () => {
        const page = render(doc({ type: "group", connector: "And", items: [condition("Name", "Equal", ["a"])] }));
        const [outer, inner] = all(page.root, "[data-eb-group]") as [HTMLElement, HTMLElement];

        // The outer group has a nested one, so its own parts must not be confused with the inner group's
        assert.equal(one(outer, "[data-eb-empty]").hidden, true);
        assert.equal(one(outer, ":scope > .eb-group-actions [data-eb-add-condition]") !== one(inner, "[data-eb-add-condition]"), true);

        click(one(outer, ":scope > .eb-group-actions [data-eb-add-condition]"));

        const posted1 = posted(page).root;

        assert.equal(posted1.items.length, 2, "the condition went in the outer group");
        assert.equal(posted1.items[0].items.length, 1, "and not in the inner one");
    });

    it("shows the empty message only for groups that are empty", () => {
        const page = render(doc({ type: "group", connector: "And", items: [condition("Name", "Equal", ["a"])] }));

        click(one(page.root, "[data-eb-root] > [data-eb-group] > .eb-group-actions [data-eb-add-group]"));
        click(all(page.root, "[data-eb-remove]")[1]!);

        const messages = all(page.root, "[data-eb-empty]").map((m) => m.hidden);

        // In document order a group's message comes after the groups inside it: the first nested group (has
        // items), the second nested group (now empty), then the top level group (has items)
        assert.deepEqual(messages, [true, false, true]);
    });

    it("removes a condition", () => {
        const page = render();

        fill(addCondition(page), "Name", "Equal", "a");
        fill(addCondition(page), "Name", "Equal", "b");

        click(one(conditions(page)[0]!, "[data-eb-remove]"));

        assert.equal(conditions(page).length, 1);
        assert.deepEqual(posted(page).root.items.map((i: { values: string[] }) => i.values[0]), ["b"]);
        assert.equal(all(page.root, "[data-eb-connector]").length, 0);
    });

    it("turns a condition into a group when a collection is chosen", () => {
        const page = render();
        const row = addCondition(page);

        choose(one(row, "[data-eb-field]"), "collection:Contacts");

        assert.equal(conditions(page).length, 1);
        assert.deepEqual(
            all(page.root, "[data-eb-title]").map((t) => t.textContent),
            ["Conditions", "of Contacts where"],
        );
        assert.equal(posted(page).root.items[0].collection, "Contacts");

        // Its conditions are about contacts
        const field = one<HTMLSelectElement>(conditions(page)[0]!, "[data-eb-field]");

        assert.ok(optionTexts(field).includes("Value"));
        assert.ok(!optionTexts(field).includes("Salary"));

        fill(conditions(page)[0]!, "Type", "Equal", "Email");

        assert.deepEqual(posted(page).root.items[0].items, [condition("Type", "Equal", ["Email"])]);
        assert.equal(one(page.root, "[data-eb-summary]").textContent, 'any item of contacts where (Type equals "Email")');
    });

    it("keeps the connector when a condition becomes a collection group", () => {
        const page = render(doc(condition("Name", "Equal", ["a"], { connector: "Or" }), condition("", "", [])));

        choose(one(conditions(page)[0]!, "[data-eb-field]"), "collection:Contacts");

        assert.equal(posted(page).root.items[0].connector, "Or");
    });

    it("filters a collection of plain values by the items themselves", () => {
        const page = render();

        choose(one(addCondition(page), "[data-eb-field]"), "collection:Tags");
        fill(conditions(page)[0]!, "", "Equal", "maths");

        assert.deepEqual(posted(page).root.items[0], { type: "group", connector: "And", collection: "Tags", items: [condition("", "Equal", ["maths"])] });
    });

    it("doesn't ask which property for the items of a collection of plain values", () => {
        const page = render();

        choose(one(addCondition(page), "[data-eb-field]"), "collection:Tags");

        const row = conditions(page)[0]!;

        assert.equal(one(row, "[data-eb-field]").hidden, true);
        assert.equal(one<HTMLSelectElement>(row, "[data-eb-operation]").value, "Equal", "a condition is already chosen");
        assert.equal(page.builder.validate(), false, "but there is still a value to type");

        type(one(row, "[data-eb-values] input"), "maths");

        assert.equal(page.builder.validate(), true);
    });

    it("can nest a collection inside a collection", () => {
        const page = render();

        choose(one(addCondition(page), "[data-eb-field]"), "collection:Contacts");
        // The collection of another object: the object is followed first, and the group is on the way to it
        choose(one(conditions(page)[0]!, "[data-eb-field]"), "relationship:Owner");
        choose(one(conditions(page)[0]!, "[data-eb-field]"), "collection:Contacts");

        const [outer, inner] = posted(page).root.items[0].items;

        assert.equal(posted(page).root.items[0].collection, "Contacts");
        assert.equal(outer.collection, "Owner.Contacts");
        assert.equal(inner, undefined);
        assert.deepEqual(
            all(page.root, "[data-eb-title]").map((t) => t.textContent),
            ["Conditions", "of Contacts where", "of Contacts › Owner › Contacts where"],
        );
    });

    it("keeps the way to a collection in a plain group inside another collection", () => {
        const page = render(
            doc({
                type: "group",
                connector: "And",
                collection: "Contacts",
                items: [
                    {
                        type: "group",
                        connector: "And",
                        items: [
                            {
                                type: "group",
                                connector: "And",
                                collection: "Owner.Contacts",
                                items: [condition("Value", "StartsWith", ["0"])],
                            },
                        ],
                    },
                ],
            }),
        );

        assert.deepEqual(
            all(page.root, "[data-eb-title]").map((t) => t.textContent),
            ["Conditions", "of Contacts where", "Group 1", "of Contacts › Owner › Contacts where"],
        );
    });
});

describe("advanced options, a click away", () => {
    function open(row: HTMLElement) {
        click(one(row, "[data-eb-toggle-options]"));
    }

    it("hides the options until asked, and offers them only where they apply", () => {
        const page = render();
        const row = addCondition(page);

        assert.equal(one(row, "[data-eb-toggle-options]").hidden, true, "nothing to adjust yet");

        fill(row, "Age", "Equal", "1");
        assert.equal(one(row, "[data-eb-toggle-options]").hidden, true, "numbers have no options");

        fill(row, "Name", "Contains", "a");

        const toggle = one(row, "[data-eb-toggle-options]");

        assert.equal(toggle.hidden, false);
        assert.equal(toggle.getAttribute("aria-expanded"), "false");
        assert.equal(one(row, "[data-eb-options]").hidden, true);

        open(row);

        assert.equal(toggle.getAttribute("aria-expanded"), "true");
        assert.equal(one(row, "[data-eb-options]").hidden, false);

        open(row);
        assert.equal(one(row, "[data-eb-options]").hidden, true);
    });

    it("lets any or all of several values be chosen where it applies", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Name", "Contains", "a");
        open(row);

        const match = one<HTMLSelectElement>(row, "[data-eb-match]");

        assert.equal(one(row, "[data-eb-match-wrap]").hidden, false);
        assert.equal(match.value, "Any", "Contains matches any by default");

        choose(match, "All");
        assert.equal(posted(page).root.items[0].match, "All");

        choose(one(row, "[data-eb-operation]"), "DoesNotContain");
        assert.equal(match.value, "All", "the choice made is kept");

        choose(one(row, "[data-eb-operation]"), "StartsWith");
        assert.equal(one(row, "[data-eb-match-wrap]").hidden, true, "StartsWith can only match any");
        assert.equal(posted(page).root.items[0].match, undefined);
    });

    it("shows the default match of the operation", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Name", "DoesNotContain", "a");
        open(row);

        assert.equal(one<HTMLSelectElement>(row, "[data-eb-match]").value, "All");
    });

    it("adjusts text before comparing", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Name", "Equal", "a");
        open(row);

        const box = (name: string) => one<HTMLInputElement>(row, `[data-eb-manipulator="${name}"]`);

        box("Trim").checked = true;
        box("Trim").dispatchEvent(new page.dom.window.Event("change", { bubbles: true }));
        box("ToLower").checked = true;
        box("ToLower").dispatchEvent(new page.dom.window.Event("change", { bubbles: true }));

        assert.deepEqual(posted(page).root.items[0].manipulators, [{ name: "Trim" }, { name: "ToLower" }]);
        assert.equal(one(row, "[data-eb-toggle-options]").hasAttribute("data-eb-active"), true, "options that are set are signposted");

        box("Trim").checked = false;
        box("Trim").dispatchEvent(new page.dom.window.Event("change", { bubbles: true }));

        assert.deepEqual(posted(page).root.items[0].manipulators, [{ name: "ToLower" }]);
    });

    it("replaces text", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Name", "Equal", "a");
        open(row);

        const item = one(row, '[data-eb-manipulator-item="Replace"]');
        const args = one(item, "[data-eb-manipulator-args]");

        assert.equal(args.hidden, true);

        const box = one<HTMLInputElement>(row, '[data-eb-manipulator="Replace"]');

        box.checked = true;
        box.dispatchEvent(new page.dom.window.Event("change", { bubbles: true }));

        assert.equal(args.hidden, false);

        const [find, replacement] = all(item, "[data-eb-manipulator-arg]");

        assert.deepEqual([find!.getAttribute("placeholder"), replacement!.getAttribute("placeholder")], ["Find", "Replace with"]);

        type(find!, " ");
        type(replacement!, "_");

        assert.deepEqual(posted(page).root.items[0].manipulators, [{ name: "Replace", args: [" ", "_"] }]);

        box.checked = false;
        box.dispatchEvent(new page.dom.window.Event("change", { bubbles: true }));

        assert.equal(posted(page).root.items[0].manipulators, undefined);
    });

    it("shows loaded options, and keeps them open across other changes", () => {
        const page = render(doc(condition("Name", "Contains", ["a", "b"], { match: "All", manipulators: [{ name: "ToUpper" }, { name: "Replace", args: ["x", "y"] }] })));
        const row = conditions(page)[0]!;

        open(row);

        assert.equal(one<HTMLSelectElement>(row, "[data-eb-match]").value, "All");
        assert.equal(one<HTMLInputElement>(row, '[data-eb-manipulator="ToUpper"]').checked, true);
        assert.equal(one<HTMLInputElement>(row, '[data-eb-manipulator="Trim"]').checked, false);
        assert.deepEqual(
            all(row, "[data-eb-manipulator-arg]").map((i) => (i as HTMLInputElement).value),
            ["x", "y"],
        );

        click(one(page.root, "[data-eb-add-condition]"));

        assert.equal(one(conditions(page)[0]!, "[data-eb-options]").hidden, false, "adding a condition does not close it");
    });

    it("drops the adjustments when the property is no longer text", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Name", "Equal", "a");
        open(row);
        click(one(row, '[data-eb-manipulator="Trim"]'));
        choose(one(row, "[data-eb-field]"), "Id");

        assert.equal(posted(page).root.items[0].manipulators, undefined);
        assert.equal(one(row, "[data-eb-toggle-options]").hidden, true);
    });
});

describe("checking before posting", () => {
    it("stops an incomplete filter being posted, and says what is missing", () => {
        const page = render();
        let prevented = false;

        addCondition(page);
        page.form.addEventListener("submit", (e) => {
            prevented = e.defaultPrevented;
            e.preventDefault();
        });

        page.form.dispatchEvent(new page.dom.window.Event("submit", { cancelable: true, bubbles: true }));

        assert.equal(prevented, true);
        assert.equal(one(conditions(page)[0]!, "[data-eb-error]").hidden, false);
        assert.equal(one(conditions(page)[0]!, "[data-eb-error]").textContent, schema.labels.fieldPlaceholder);
        assert.match(one(page.root, "[data-eb-summary]").textContent ?? "", new RegExp(schema.labels.incomplete));
        assert.equal(conditions(page)[0]!.classList.contains("eb-invalid"), true);
        assert.equal(page.document.activeElement, one(conditions(page)[0]!, "[data-eb-field]"));
    });

    it("lets a complete filter through", () => {
        const page = render();
        let prevented = true;

        fill(addCondition(page), "Name", "Equal", "a");
        page.form.addEventListener("submit", (e) => {
            prevented = e.defaultPrevented;
            e.preventDefault();
        });

        page.form.dispatchEvent(new page.dom.window.Event("submit", { cancelable: true, bubbles: true }));

        assert.equal(prevented, false);
        assert.equal(page.builder.issues.length, 0);
    });

    it("lets the server decide when asked to", () => {
        const page = render(undefined, { rootAttributes: { "data-eb-novalidate": "" } });
        let prevented = true;

        addCondition(page);
        page.form.addEventListener("submit", (e) => {
            prevented = e.defaultPrevented;
            e.preventDefault();
        });
        page.form.dispatchEvent(new page.dom.window.Event("submit", { cancelable: true, bubbles: true }));

        assert.equal(prevented, false);
    });

    it("hides the errors again once they are fixed", () => {
        const page = render();
        const row = addCondition(page);

        assert.equal(page.builder.validate(), false);
        assert.equal(one(row, "[data-eb-error]").hidden, false);

        fill(row, "Name", "Equal", "a");

        assert.equal(one(row, "[data-eb-error]").hidden, true);
        assert.equal(row.classList.contains("eb-invalid"), false);
        assert.equal(page.builder.validate(), true);
    });

    it("reports an empty group", () => {
        const page = render(doc({ type: "group", connector: "And", items: [] }));

        assert.equal(page.builder.validate(), false);
        assert.equal(all(page.root, "[data-eb-group]")[1]!.classList.contains("eb-invalid"), true);
    });

    it("doesn't nag before the first attempt", () => {
        const page = render();

        addCondition(page);

        assert.equal(one(conditions(page)[0]!, "[data-eb-error]").hidden, true);
        assert.equal(page.builder.issues.length, 1);
    });
});

describe("talking to the rest of the page", () => {
    it("announces changes, with the filter", () => {
        const page = render();
        const heard: string[] = [];

        page.root.addEventListener("eb:change", (e) => heard.push((e as CustomEvent<{ json: string }>).detail.json));

        fill(addCondition(page), "Name", "Equal", "a");

        assert.ok(heard.length >= 3);
        assert.equal(heard.at(-1), page.input.value);
    });

    it("can be given a different filter", () => {
        const page = render();

        page.builder.load(JSON.stringify(doc(condition("Name", "Equal", ["loaded"]))));

        assert.equal(one<HTMLInputElement>(conditions(page)[0]!, "[data-eb-values] input").value, "loaded");
        assert.equal(page.builder.document.root.items.length, 1);
        assert.deepEqual(JSON.parse(page.builder.json), posted(page));
    });

    it("goes back to the filter the server rendered when the form is reset", async () => {
        const original = doc(condition("Name", "Equal", ["server"]));
        const page = render(original);

        type(one(conditions(page)[0]!, "[data-eb-values] input"), "changed");
        page.form.dispatchEvent(new page.dom.window.Event("reset"));
        await new Promise((resolve) => setTimeout(resolve, 5));

        assert.equal(one<HTMLInputElement>(conditions(page)[0]!, "[data-eb-values] input").value, "server");
    });

    it("names the posted input as the view says", () => {
        const page = render();

        assert.equal(page.input.name, "Filter.Json");
        assert.equal(page.input.type, "hidden");
    });
});

describe("tidying values for an input", () => {
    it("keeps the date, drops a zero seconds, and leaves the rest", () => {
        assert.equal(tidyForInput("date", "2024-01-10T00:00:00"), "2024-01-10");
        assert.equal(tidyForInput("date", "soon"), "soon");
        assert.equal(tidyForInput("datetime-local", "2024-01-10 09:30:00"), "2024-01-10T09:30");
        assert.equal(tidyForInput("datetime-local", "2024-01-10T09:30:15"), "2024-01-10T09:30:15");
        assert.equal(tidyForInput("time", "09:30:00"), "09:30:00");
        assert.equal(tidyForInput("text", "x"), "x");
    });
});

describe("working without a mouse", () => {
    function active(page: ReturnType<typeof render>): Element | null {
        return page.document.activeElement;
    }

    it("puts focus on whatever took the place of a condition that was removed", () => {
        const page = render();
        const [first, second, third] = [addCondition(page), addCondition(page), addCondition(page)];

        click(one(second!, "[data-eb-remove]"));

        const rows = conditions(page);

        assert.equal(rows.length, 2);
        assert.ok(rows[1]!.contains(active(page)), "the one after it");

        click(one(rows[1]!, "[data-eb-remove]"));

        assert.ok(conditions(page)[0]!.contains(active(page)), "the one before it, when it was the last");

        click(one(conditions(page)[0]!, "[data-eb-remove]"));

        assert.equal(active(page)?.hasAttribute("data-eb-add-condition"), true, "the add button, when nothing is left");
        assert.ok(first && third);
    });

    it("puts focus in the group when a group is removed", () => {
        const page = render();

        click(one(page.root, "[data-eb-add-group]"));
        click(one(page.root, "[data-eb-group] [data-eb-group] [data-eb-remove-group]"));

        assert.ok(page.root.contains(active(page)));
        assert.notEqual(active(page), page.document.body);
    });

    it("puts focus on the condition list when a collection of plain values is chosen, as there is no property to choose", () => {
        const page = render();

        choose(one(addCondition(page), "[data-eb-field]"), "collection:Tags");

        assert.equal(active(page), one(conditions(page)[0]!, "[data-eb-operation]"));
    });

    it("puts focus on a control that can be seen when a mistake is in a collection of plain values", () => {
        const page = render();

        choose(one(addCondition(page), "[data-eb-field]"), "collection:Tags");
        page.document.body.focus();
        page.form.addEventListener("submit", (e) => e.preventDefault());
        page.form.dispatchEvent(new page.dom.window.Event("submit", { cancelable: true, bubbles: true }));

        assert.equal(active(page), one(conditions(page)[0]!, "[data-eb-operation]"));
    });

    it("puts focus on the value that took the place of one that was removed", () => {
        const page = render();
        const row = addCondition(page);

        fill(row, "Name", "In", "a");
        click(one(row, "[data-eb-add-value]"));
        click(one(row, "[data-eb-add-value]"));

        const [first, second] = all(row, "[data-eb-remove-value]:not([hidden])");

        assert.equal(first?.getAttribute("aria-label"), "Remove value 1.1");
        assert.equal(second?.getAttribute("aria-label"), "Remove value 1.2");

        click(second!);

        assert.equal(all(row, "[data-eb-value]").length, 2);
        assert.equal(active(page), all(row, "[data-eb-control]")[1], "the value that is now in that place");
    });

    it("names a condition's remove button by its number, and a group by its heading", () => {
        const page = render();

        addCondition(page);
        addCondition(page);

        assert.deepEqual(
            all(page.root, "[data-eb-remove]").map((b) => b.getAttribute("aria-label")),
            ["Remove condition 1", "Remove condition 2"],
        );

        const group = one(page.root, "[data-eb-group]");
        const title = one(group, "[data-eb-title]");

        assert.ok(title.id);
        assert.equal(group.getAttribute("aria-labelledby"), title.id);
    });

    it("names every control so that no two are alike, numbering conditions across the whole filter", () => {
        const page = render(
            doc(
                condition("Name", "In", ["a", "b"]),
                { type: "group", connector: "Or", items: [condition("Age", "Between", ["20", "30"])] },
                { type: "group", connector: "And", collection: "Contacts", items: [condition("Value", "StartsWith", ["0"])] },
                { type: "group", connector: "And", collection: "Contacts", match: "All", items: [condition("Value", "EndsWith", ["9"])] },
            ),
        );
        const label = (selector: string) => all(page.root, selector).map((e) => e.getAttribute("aria-label"));
        const text = (selector: string) => all(page.root, selector).map((e) => e.textContent);

        assert.deepEqual(label("[data-eb-field]"), ["Property 1", "Property 2", "Property 3", "Property 4"]);
        assert.deepEqual(label("[data-eb-remove]"), ["Remove condition 1", "Remove condition 2", "Remove condition 3", "Remove condition 4"]);
        assert.deepEqual(label("[data-eb-values] [data-eb-control]"), ["Value 1.1", "Value 1.2", "From 2", "To 2", "Value 3", "Value 4"]);
        assert.deepEqual(label("[data-eb-connector]"), [
            "How Condition 1 connects to the next",
            "How Group 1 connects to the next",
            "How Contacts connects to the next",
        ]);
        // A group's footer comes after the groups inside it
        assert.deepEqual(text("[data-eb-add-condition]"), [
            "Add condition to Group 1",
            "Add condition to Contacts",
            "Add condition to Contacts 2",
            "Add condition to Conditions",
        ]);
        assert.deepEqual(text("[data-eb-add-group]").at(-1), "Add group to Conditions");
        assert.deepEqual(text("[data-eb-remove-group]").slice(1), ["Remove Group 1", "Remove Contacts", "Remove Contacts 2"]);
        assert.deepEqual(label("[data-eb-group-match]").slice(2), ["How many of the items: Contacts", "How many of the items: Contacts 2"]);
    });

    it("names a collection's group with the choice of any or every item, and renames it when that changes", () => {
        const page = render(
            doc({ type: "group", connector: "And", collection: "Contacts", items: [condition("Value", "StartsWith", ["0"])] }),
        );
        const group = all(page.root, "[data-eb-group]")[1]!;

        assert.equal(group.getAttribute("aria-label"), "Any item of Contacts where");

        choose(one(group, "[data-eb-group-match]"), "All");

        assert.equal(group.getAttribute("aria-label"), "Every item of Contacts where");
    });

    it("points the options toggle at the options it opens", () => {
        const page = render();
        const row = addCondition(page);
        const toggle = one(row, "[data-eb-toggle-options]");
        const panel = one(row, "[data-eb-options]");

        assert.ok(panel.id);
        assert.equal(toggle.getAttribute("aria-controls"), panel.id);
        assert.equal(new Set(all(page.root, "[id]").map((e) => e.id)).size, all(page.root, "[id]").length, "ids are unique");
    });

    it("announces a mistake", () => {
        const page = render();

        addCondition(page);

        assert.equal(one(page.root, "[data-eb-error]").getAttribute("role"), "alert");
    });
});

describe("choosing a collection or a relationship from the keyboard", () => {
    /** The steps of the path above the list of properties, as the user reads them. */
    function trail(row: HTMLElement): string[] {
        const path = one(row, "[data-eb-path]");

        return path.hidden ? [] : all(path, "[data-eb-path-step]").map((s) => s.textContent ?? "");
    }

    function field(row: HTMLElement): HTMLSelectElement {
        return one<HTMLSelectElement>(row, "[data-eb-field]");
    }

    it("restructures nothing while the arrow keys pass every option, down to the last", () => {
        const page = render();
        const row = addCondition(page);
        const list = field(row);
        const values = [...list.options].map((o) => o.value);

        list.focus();

        for (const value of values.slice(1)) {
            press(list, "ArrowDown", value);

            assert.equal(row.isConnected, true, `the row was replaced at ${value}`);
            assert.equal(all(page.root, "[data-eb-group] [data-eb-group]").length, 0, `a group was made at ${value}`);
            assert.deepEqual(trail(row), [], `a relationship was followed at ${value}`);
            assert.equal(list.value, value, "the list shows where the arrows are");
            assert.equal(page.document.activeElement, list);
        }

        assert.equal(list.value, "relationship:Employer", "the last option was reached");
    });

    it("still fills in the condition list for a plain property it passes", () => {
        const page = render();
        const row = addCondition(page);

        press(field(row), "ArrowDown", "Name");

        assert.equal(one<HTMLSelectElement>(row, "[data-eb-operation]").disabled, false);
        assert.equal(posted(page).root.items[0].field, "Name");

        press(field(row), "ArrowDown", "collection:Contacts");

        assert.equal(one<HTMLSelectElement>(row, "[data-eb-operation]").disabled, true, "until it is committed");
        assert.equal(posted(page).root.items[0].field, "", "nothing is posted for a choice that isn't made yet");
    });

    it("turns the condition into a group when a collection is committed with Enter", () => {
        const page = render();
        const row = addCondition(page);

        press(field(row), "ArrowDown", "collection:Contacts");
        press(field(row), "Enter");

        assert.equal(posted(page).root.items[0].collection, "Contacts");
        assert.equal(page.document.activeElement, one(conditions(page)[0]!, "[data-eb-field]"), "focus is in the group");
    });

    it("ignores the blur that Chromium sends the old list as the group replaces it", () => {
        const page = render();
        const list = field(addCondition(page));

        press(list, "ArrowDown", "collection:Contacts");
        press(list, "Enter");

        const focused = page.document.activeElement;

        list.dispatchEvent(new page.dom.window.FocusEvent("blur"));

        assert.equal(posted(page).root.items.length, 1);
        assert.equal(posted(page).root.items[0].collection, "Contacts");
        assert.equal(page.document.activeElement, focused, "focus stays in the new group");
    });

    it("turns the condition into a group when the list is left on a collection", () => {
        const page = render();
        const row = addCondition(page);

        field(row).focus();
        press(field(row), "End", "collection:Tags");
        field(row).blur();

        assert.equal(posted(page).root.items[0].collection, "Tags");
        assert.ok(page.root.contains(page.document.activeElement), "focus is in the group, not lost with the row");
    });

    it("follows a relationship when it is committed with Enter, or by leaving the list", () => {
        const page = render();
        const row = addCondition(page);

        press(field(row), "ArrowUp", "relationship:Home");
        press(field(row), "Enter");

        assert.deepEqual(trail(row), ["Person", "Home address"]);
        assert.equal(page.document.activeElement, field(row));

        const other = addCondition(page);
        const remove = one(other, "[data-eb-remove]");

        field(other).focus();
        press(field(other), "End", "relationship:Employer");
        remove.focus();

        assert.deepEqual(trail(other), ["Person", "Employer"]);
        assert.equal(page.document.activeElement, remove, "focus stays where the user moved it");
    });

    it("doesn't follow a relationship part way through typing its name", () => {
        const page = render();
        const row = addCondition(page);
        const list = field(row);

        // Type-ahead moves the list as the name is typed: "E" is Email, "Emp" is Employer
        press(list, "E", "Email");
        press(list, "m");
        press(list, "p", "relationship:Employer");
        press(list, "l");

        assert.deepEqual(trail(row), [], "the rest of the name didn't land in the employer's list");
        assert.equal(list.value, "relationship:Employer");

        press(list, "o");
        press(list, "y");
        press(list, "Enter");

        assert.deepEqual(trail(row), ["Person", "Employer"]);
        assert.equal(field(row).value, "", "nothing is chosen in the new list yet");
    });

    it("acts at once on a choice made with the pointer, even after the arrow keys", () => {
        const page = render();
        const row = addCondition(page);

        press(field(row), "ArrowDown", "Id");
        field(row).dispatchEvent(new page.dom.window.Event("pointerdown", { bubbles: true }));
        choose(field(row), "relationship:Home");

        assert.deepEqual(trail(row), ["Person", "Home address"]);
    });

    it("acts at once when the list was opened from the keyboard and closed on a choice", () => {
        const page = render();
        const row = addCondition(page);

        press(field(row), "ArrowDown", "Id");
        // Alt+Down opens the list; the keys inside an open list go to the browser's popup, and its Enter closes it
        // with one "change"
        field(row).dispatchEvent(new page.dom.window.KeyboardEvent("keydown", { key: "ArrowDown", altKey: true }));
        choose(field(row), "collection:Contacts");

        assert.equal(posted(page).root.items[0].collection, "Contacts");
    });
});
