// Expression Builder report builder. Generated from client/src by `npm run build`; do not edit.

// src/model.ts
function typeOf(schema, typeId) {
  const type = schema.types[typeId];
  if (!type) throw new Error(`The schema has no type "${typeId}"`);
  return type;
}
var LABEL_SEPARATOR = " \u203A ";
function splitPath(path) {
  return path === "" ? [] : path.split(".");
}
function joinPath(prefix, name2) {
  return prefix === "" ? name2 : `${prefix}.${name2}`;
}
function followRelationships(schema, typeId, path) {
  const steps = [];
  let current = typeId;
  for (const name2 of splitPath(path)) {
    const step = schema.types[current]?.fields.find((f) => f.path === name2);
    if (step?.kind !== "object" || !step.itemType) return void 0;
    steps.push(step);
    current = step.itemType;
  }
  return { typeId: current, steps };
}
function findField(schema, typeId, path) {
  if (path === "") return schema.types[typeId]?.fields.find((f) => f.path === "");
  const names = splitPath(path);
  if (names.length > schema.maxNavigationDepth || names.includes("")) return void 0;
  const lead = followRelationships(schema, typeId, names.slice(0, -1).join("."));
  const field = lead && schema.types[lead.typeId]?.fields.find((f) => f.path === names.at(-1));
  if (!lead || !field) return void 0;
  return names.length === 1 ? field : { ...field, path, label: [...lead.steps.map((s) => s.label), field.label].join(LABEL_SEPARATOR) };
}
function choicesAt(schema, typeId, prefix) {
  const lead = followRelationships(schema, typeId, prefix);
  if (!lead) return void 0;
  const itself = prefix === "" ? void 0 : findField(schema, typeId, prefix);
  const room = splitPath(prefix).length < schema.maxNavigationDepth;
  const fields = room ? schema.types[lead.typeId]?.fields ?? [] : [];
  return {
    itself: itself && itself.operations.length > 0 ? itself : void 0,
    properties: fields.filter((f) => f.kind !== "collection" && f.kind !== "object" && f.operations.length > 0),
    collections: fields.filter((f) => f.kind === "collection" && f.itemType),
    relationships: fields.filter((f) => f.kind === "object" && f.itemType)
  };
}
function pathOf(schema, typeId, field) {
  const found = field === "" ? void 0 : findField(schema, typeId, field);
  return found?.kind === "object" ? field : splitPath(field).slice(0, -1).join(".");
}

// src/picker.ts
var COLLECTION_PREFIX = "collection:";
var RELATIONSHIP_PREFIX = "relationship:";
var ITSELF = "@itself";
var PathPicker = class {
  select;
  #path;
  #options;
  #prefix;
  constructor(scope, options) {
    this.select = query(scope, "[data-eb-field]");
    this.#path = query(scope, "[data-eb-path]");
    this.#options = options;
    this.#prefix = options.prefix ?? pathOf(options.schema, options.typeId, options.chosen());
    options.remember?.(this.#prefix);
    this.#bindKeyboard();
  }
  /** The relationships the list is looking through ("" for the class itself). */
  get prefix() {
    return this.#prefix;
  }
  /**
   * Fills in the choice of property, and the path of relationships above it that leads to the class the choice is
   * about. The relationships already followed are in the path, so the list only ever shows one class.
   */
  render() {
    const { schema, typeId } = this.#options;
    const labels = schema.labels;
    const select = this.select;
    const path = this.#path;
    const prefix = this.#prefix;
    const steps = followRelationships(schema, typeId, prefix)?.steps ?? [];
    path.replaceChildren();
    path.hidden = steps.length === 0;
    const crumbs = steps.length === 0 ? [] : [
      { label: typeOf(schema, typeId).label, to: "" },
      ...steps.map((step, index) => ({
        label: step.label,
        to: steps.slice(0, index + 1).map((s) => s.path).join(".")
      }))
    ];
    crumbs.forEach((crumb, index) => {
      const item = clone(this.#options.pathStep);
      const button = query(item, "[data-eb-path-step]");
      const current = index === crumbs.length - 1;
      button.textContent = crumb.label;
      button.disabled = current;
      if (current) button.setAttribute("aria-current", "step");
      else button.setAttribute("aria-label", labels.pathBack.replace("{0}", crumb.label));
      button.addEventListener("click", () => this.followTo(crumb.to));
      path.append(item);
    });
    const choices = choicesAt(schema, typeId, prefix);
    const properties = [];
    const { collections = true, itself = true, hides } = this.#options;
    if (choices?.itself && itself)
      properties.push(option(ITSELF, labels.relationshipItself.replace("{0}", steps.at(-1)?.label ?? "")));
    for (const field2 of choices?.properties ?? [])
      if (!hides?.(joinPath(prefix, field2.path))) properties.push(option(field2.path, field2.label));
    const groups = [
      [labels.properties, properties],
      [
        labels.collections,
        (collections ? choices?.collections ?? [] : []).map((f) => option(COLLECTION_PREFIX + f.path, f.label))
      ],
      [
        labels.relationships,
        (choices?.relationships ?? []).map((f) => option(RELATIONSHIP_PREFIX + f.path, f.label))
      ]
    ];
    const offered = groups.filter(([, options]) => options.length > 0);
    select.replaceChildren(option("", labels.fieldPlaceholder));
    for (const [heading, options] of offered) {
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
    const chosen = findField(schema, typeId, field);
    const value = chosen && pathOf(schema, typeId, field) === prefix ? chosen.kind === "object" ? ITSELF : splitPath(field).at(-1) ?? "" : "";
    select.value = [...select.options].some((o) => o.value === value) ? value : "";
  }
  /**
   * Moves the path to a relationship (or back up it), which leaves no property chosen.
   * @param focus whether to put focus on the list; not when the user has just left it
   */
  followTo(path, focus = true) {
    this.#prefix = path;
    this.#options.remember?.(path);
    this.#options.choose({ field: void 0 });
    this.render();
    if (focus) this.select.focus();
  }
  #bindKeyboard() {
    const select = this.select;
    let stepping = false;
    let waiting = false;
    const restructures = (value) => value.startsWith(COLLECTION_PREFIX) || value.startsWith(RELATIONSHIP_PREFIX);
    const commit = (focus) => {
      stepping = waiting = false;
      if ((this.#options.live?.() ?? true) && restructures(select.value)) this.#choose(focus);
    };
    select.addEventListener("keydown", (event) => {
      if (event.key === "Enter" && waiting) {
        event.preventDefault();
        commit(true);
        return;
      }
      stepping = stepsThroughList(event);
      if (!stepping) waiting = false;
    });
    select.addEventListener("pointerdown", () => stepping = waiting = false);
    select.addEventListener("blur", () => commit(false));
    select.addEventListener("change", () => {
      waiting = stepping && restructures(select.value);
      if (waiting) this.#options.choose({ field: void 0 });
      else this.#choose(true);
    });
  }
  #choose(focus) {
    const value = this.select.value;
    const prefix = this.#prefix;
    if (value.startsWith(COLLECTION_PREFIX))
      this.#options.choose({ collection: joinPath(prefix, value.slice(COLLECTION_PREFIX.length)) });
    else if (value.startsWith(RELATIONSHIP_PREFIX))
      this.followTo(joinPath(prefix, value.slice(RELATIONSHIP_PREFIX.length)), focus);
    else this.#options.choose({ field: value === "" ? void 0 : value === ITSELF ? prefix : joinPath(prefix, value) });
  }
};
var STEP_KEYS = /* @__PURE__ */ new Set(["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Home", "End", "PageUp", "PageDown"]);
function stepsThroughList(event) {
  if (event.altKey || event.ctrlKey || event.metaKey) return false;
  return STEP_KEYS.has(event.key) || event.key.length === 1 && event.key !== " ";
}
function query(scope, selector) {
  const found = scope.querySelector(selector);
  if (!found)
    throw new Error(
      `The filter builder could not find "${selector}". If the view was customised, keep its data-eb-* attributes.`
    );
  return found;
}
function clone(source) {
  const element = source.content.firstElementChild?.cloneNode(true);
  if (!(element instanceof HTMLElement)) throw new Error("A filter builder template is empty.");
  return element;
}
function option(value, text) {
  const element = document.createElement("option");
  element.value = value;
  element.textContent = text;
  return element;
}

// src/report.ts
var REPORT_VERSION = 2;
var instances = /* @__PURE__ */ new WeakMap();
function filterOf(filterJson) {
  try {
    const parsed = JSON.parse(filterJson ?? "");
    if (typeof parsed === "object" && parsed !== null && "root" in parsed) {
      const root = parsed.root;
      if (typeof root === "object" && root !== null && Array.isArray(root.items))
        return root;
    }
  } catch {
  }
  return { type: "group", connector: "And", items: [] };
}
function reportJson(root, filterJson, layout = { columns: [], sort: [] }) {
  return JSON.stringify({
    version: REPORT_VERSION,
    root,
    filter: filterOf(filterJson),
    columns: layout.columns.map((field) => ({ field })),
    sort: layout.sort.map(({ field, direction }) => ({ field, direction }))
  });
}
function hasConditions(filterJson) {
  return filterOf(filterJson).items.length > 0;
}
function discards(filterJson, layout) {
  return hasConditions(filterJson) || layout.columns.length > 0 || layout.sort.length > 0;
}
function isValue(schema, path) {
  const field = path === "" ? void 0 : findField(schema, schema.root, path);
  return field !== void 0 && field.kind !== "object" && field.kind !== "collection";
}
function readLayout(json, schema, limits) {
  let parsed;
  try {
    parsed = JSON.parse(json ?? "");
  } catch {
    return { columns: [], sort: [] };
  }
  const report = typeof parsed === "object" && parsed !== null ? parsed : {};
  const listed = (value) => Array.isArray(value) ? value.filter((item) => typeof item === "object" && item !== null) : [];
  const usable = (field, taken) => typeof field === "string" && isValue(schema, field) && !taken.includes(field);
  const columns = [];
  for (const { field } of listed(report.columns))
    if (columns.length < limits.columns && usable(field, columns)) columns.push(field);
  const sort = [];
  for (const { field, direction } of listed(report.sort))
    if (sort.length < limits.sort && usable(
      field,
      sort.map((s) => s.field)
    ) && (direction === "Asc" || direction === "Desc"))
      sort.push({ field, direction });
  return { columns, sort };
}
function move(list, index, by) {
  const to = index + by;
  if (index < 0 || index >= list.length || to < 0 || to >= list.length) return false;
  [list[index], list[to]] = [list[to], list[index]];
  return true;
}
function labelOf(schema, path) {
  return findField(schema, schema.root, path)?.label ?? path;
}
function format(text, ...values) {
  return values.reduce((result, value, index) => result.replaceAll(`{${index}}`, String(value)), text);
}
var ListPart = class {
  constructor(element, template, pathStep, schema, items, fieldOf, create, drawItem, changed) {
    this.items = items;
    this.fieldOf = fieldOf;
    this.create = create;
    this.drawItem = drawItem;
    this.changed = changed;
    this.element = element;
    this.#add = query(element, "[data-eb-add]");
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
        this.#chosen = "field" in choice ? choice.field : void 0;
        this.#update();
      },
      collections: false,
      itself: false,
      // A property that is already in the list is not offered again
      hides: (path) => this.items.some((item) => this.fieldOf(item) === path)
    });
    this.#add.addEventListener("click", () => this.#addChosen());
    this.draw(void 0);
  }
  items;
  fieldOf;
  create;
  drawItem;
  changed;
  element;
  picker;
  #add;
  #limit;
  #list;
  #template;
  #max;
  #chosen;
  get full() {
    return this.items.length >= this.#max;
  }
  /** Draws the list and the picker again, and puts focus where it was asked to go. */
  draw(focus) {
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
    else if (focus) query(rows[focus.index], focus.control).focus();
  }
  /** Removes an item. Focus goes to the item now in its place, else the one before, else the picker. */
  remove(index) {
    const [removed] = this.items.splice(index, 1);
    const next = Math.min(index, this.items.length - 1);
    this.draw(next >= 0 ? { index: next, control: "[data-eb-remove]" } : "picker");
    this.changed();
    return removed;
  }
  #addChosen() {
    const field = this.#chosen;
    if (field === void 0 || this.full) return;
    this.items.push(this.create(field));
    this.#chosen = void 0;
    this.draw("picker");
    this.changed();
  }
  /** The Add button is only for a property that is chosen, while there is room; the note says why there is none. */
  #update() {
    this.#add.disabled = this.#chosen === void 0 || this.full;
    this.#limit.hidden = !this.full;
  }
};
var ReportBuilder = class _ReportBuilder {
  root;
  schema;
  #input;
  #filterInput;
  #key;
  #status;
  #columns;
  #sort;
  constructor(root) {
    this.root = root;
    this.#input = required(root, "[data-eb-report-input]");
    this.#filterInput = required(root, "[data-eb-filter-builder] [data-eb-input]");
    this.#key = this.#input.dataset.ebReportRoot ?? "";
    this.#status = root.querySelector("[data-eb-report-status]");
    const schemaScript = required(root, "[data-eb-filter-builder] script[data-eb-schema]");
    this.schema = JSON.parse(schemaScript.textContent ?? "");
    const columnsPart = required(root, "[data-eb-columns]");
    const sortPart = required(root, "[data-eb-sort]");
    const layout = readLayout(this.#input.value, this.schema, {
      columns: Number(columnsPart.dataset.ebMax ?? "0"),
      sort: Number(sortPart.dataset.ebMax ?? "0")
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
      () => this.#write()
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
      () => this.#write()
    );
    this.#write();
    root.addEventListener("eb:change", () => this.#write());
    root.closest("form")?.addEventListener("submit", () => this.#write());
    for (const link of root.querySelectorAll("[data-eb-report-link]"))
      link.addEventListener("click", (event) => {
        if (discards(this.#filterInput.value, this.layout) && !root.ownerDocument.defaultView.confirm(root.dataset.ebConfirm ?? "")) event.preventDefault();
      });
  }
  /** Starts the report builder on an element rendered by the view. Safe to call more than once. */
  static attach(root) {
    let instance = instances.get(root);
    if (!instance) {
      instance = new _ReportBuilder(root);
      instances.set(root, instance);
    }
    return instance;
  }
  /** The report as it will be posted. */
  get json() {
    return reportJson(this.#key, this.#filterInput.value, this.layout);
  }
  /** The columns and the sort, as they will be posted. */
  get layout() {
    return { columns: [...this.#columns.items], sort: this.#sort.items.map((s) => ({ ...s })) };
  }
  /** Whether the filter has conditions, which choosing another root would discard. */
  get hasConditions() {
    return hasConditions(this.#filterInput.value);
  }
  #drawColumn(part, row, field, index) {
    const data = part.element.dataset;
    const label = labelOf(this.schema, field);
    const count = part.items.length;
    query(row, "[data-eb-label]").textContent = label;
    const moveButton = (selector, by, text) => {
      const button = query(row, selector);
      const other = by < 0 ? "[data-eb-move-down]" : "[data-eb-move-up]";
      name(button, format(text ?? "", label));
      button.disabled = by < 0 ? index === 0 : index === count - 1;
      button.addEventListener("click", () => {
        if (!move(part.items, index, by)) return;
        const to = index + by;
        const atEdge = by < 0 ? to === 0 : to === count - 1;
        part.draw({ index: to, control: atEdge ? other : selector });
        this.#announce(data.ebMoved, label, to + 1, count);
        this.#write();
      });
    };
    moveButton("[data-eb-move-up]", -1, data.ebMoveUp);
    moveButton("[data-eb-move-down]", 1, data.ebMoveDown);
    const remove = query(row, "[data-eb-remove]");
    name(remove, format(data.ebRemoveLabel ?? "", label));
    remove.addEventListener("click", () => {
      part.remove(index);
      this.#announce(data.ebRemoved, label);
    });
  }
  #drawSort(part, row, key, index) {
    const data = part.element.dataset;
    const label = labelOf(this.schema, key.field);
    query(row, "[data-eb-label]").textContent = label;
    const direction = query(row, "[data-eb-direction]");
    direction.setAttribute("aria-label", format(data.ebDirectionLabel ?? "", label));
    direction.value = key.direction;
    direction.addEventListener("change", () => {
      key.direction = direction.value === "Desc" ? "Desc" : "Asc";
      this.#write();
    });
    const remove = query(row, "[data-eb-remove]");
    name(remove, format(data.ebRemoveLabel ?? "", label));
    remove.addEventListener("click", () => {
      part.remove(index);
      this.#announce(data.ebRemoved, label);
    });
  }
  #announce(text, ...values) {
    if (this.#status && text) this.#status.textContent = format(text, ...values);
  }
  #write() {
    this.#input.value = this.json;
  }
};
function required(scope, selector) {
  const found = scope.querySelector(selector);
  if (!found) throw new Error(`The report builder's markup has no ${selector}. Keep the data-eb-* attributes of the view.`);
  return found;
}
function name(button, text) {
  button.setAttribute("aria-label", text);
  button.title = text;
}
function ownTemplate(root, name2) {
  const found = [...root.querySelectorAll(`template[data-eb-template="${name2}"]`)].find(
    (t) => !t.closest("[data-eb-filter-builder]")
  );
  if (!found) throw new Error(`The report builder's markup has no ${name2} template. Keep the <template>s of the view.`);
  return found;
}

// src/report-index.ts
function initialise(scope = document) {
  return [...scope.querySelectorAll("[data-eb-report-builder]")].filter((element) => element.querySelector("[data-eb-report-input]")).map((element) => ReportBuilder.attach(element));
}
if (typeof document !== "undefined") {
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", () => initialise());
  else initialise();
}
export {
  ReportBuilder,
  hasConditions,
  initialise,
  reportJson
};
