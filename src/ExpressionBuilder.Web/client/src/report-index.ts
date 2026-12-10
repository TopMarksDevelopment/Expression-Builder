/**
 * Entry point of the report builder script. Loading it starts every report builder on the page (every
 * `[data-eb-report-builder]` the Razor view rendered with a root). The filter builder inside each is started by the
 * filter builder's own script.
 */

import { ReportBuilder } from "./report.js";

export { ReportBuilder, reportJson, hasConditions } from "./report.js";

/** Starts every report builder inside `scope` that is not started yet. */
export function initialise(scope: ParentNode = document): ReportBuilder[] {
    return [...scope.querySelectorAll<HTMLElement>("[data-eb-report-builder]")]
        .filter((element) => element.querySelector("[data-eb-report-input]"))
        .map((element) => ReportBuilder.attach(element));
}

if (typeof document !== "undefined") {
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", () => initialise());
    else initialise();
}
