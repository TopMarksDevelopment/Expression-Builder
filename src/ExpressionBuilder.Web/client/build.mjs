// Bundles src/index.ts into ../wwwroot/js/filter-builder.js, as one file so the browser caches (and the
// package versions) it as a unit, and src/report-index.ts into ../wwwroot/js/report-builder.js, which only a page
// with a report builder loads. The report script does not import the filter builder (a second copy of its module
// would start every filter builder twice); it uses its markup. The output is committed: building the .NET projects
// does not need node.
import { build } from "esbuild";

const common = {
    bundle: true,
    format: "esm",
    target: "es2022",
    sourcemap: false,
    minify: false,
    legalComments: "none",
    logLevel: "info",
};

await build({
    ...common,
    entryPoints: ["src/report-index.ts"],
    outfile: "../wwwroot/js/report-builder.js",
    banner: {
        js: "// Expression Builder report builder. Generated from client/src by `npm run build`; do not edit.",
    },
});

await build({
    ...common,
    entryPoints: ["src/index.ts"],
    outfile: "../wwwroot/js/filter-builder.js",
    banner: {
        js: "// Expression Builder filter builder. Generated from client/src by `npm run build`; do not edit.",
    },
});
