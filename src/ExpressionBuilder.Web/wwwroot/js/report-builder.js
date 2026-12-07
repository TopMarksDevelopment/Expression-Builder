// Expression Builder report builder. Generated from client/src by `npm run build`; do not edit.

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
function reportJson(root, filterJson) {
  return JSON.stringify({ version: REPORT_VERSION, root, filter: filterOf(filterJson) });
}
function hasConditions(filterJson) {
  return filterOf(filterJson).items.length > 0;
}
var ReportBuilder = class _ReportBuilder {
  root;
  #input;
  #filterInput;
  #key;
  constructor(root) {
    this.root = root;
    this.#input = required(root, "[data-eb-report-input]");
    this.#filterInput = required(root, "[data-eb-filter-builder] [data-eb-input]");
    this.#key = this.#input.dataset.ebReportRoot ?? "";
    this.#write();
    root.addEventListener("eb:change", () => this.#write());
    root.closest("form")?.addEventListener("submit", () => this.#write());
    for (const link of root.querySelectorAll("[data-eb-report-link]"))
      link.addEventListener("click", (event) => {
        if (this.hasConditions && !root.ownerDocument.defaultView.confirm(root.dataset.ebConfirm ?? "")) event.preventDefault();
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
    return reportJson(this.#key, this.#filterInput.value);
  }
  /** Whether the filter has conditions, which choosing another root would discard. */
  get hasConditions() {
    return hasConditions(this.#filterInput.value);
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
