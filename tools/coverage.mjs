// Checks the coverage of the C# tests (Cobertura XML from coverlet) against coverage.json, and writes a table to
// the GitHub job summary. Fails when a package is below its minimum, so a change can't lower coverage unnoticed.
//
//   node tools/coverage.mjs <dir with coverage.cobertura.xml files>
//
// The three test projects each write a report, and a package can appear in more than one (the Sass and Targets
// tests also run the main package's task). Reports are merged line by line: a line or branch is covered if any test
// run covered it. Same command line and coverage.json layout as NwUi.Contrib.RawHtml's script.
import { readFileSync, readdirSync, statSync, appendFileSync, existsSync } from "node:fs";
import { join, isAbsolute } from "node:path";

const dir = process.argv[2];
if (!dir) throw new Error("usage: node tools/coverage.mjs <results dir>");
const minimums = JSON.parse(readFileSync(new URL("../coverage.json", import.meta.url), "utf8")).dotnet;

const reports = [];
(function walk(d) {
  for (const name of readdirSync(d)) {
    const path = join(d, name);
    if (statSync(path).isDirectory()) walk(path);
    else if (name === "coverage.cobertura.xml") reports.push(path);
  }
})(dir);
if (reports.length === 0) throw new Error(`no coverage.cobertura.xml under ${dir}`);

const attr = (tag, name) => tag.match(new RegExp(`\\b${name}="([^"]*)"`))?.[1];

// package -> file (from src/) -> line number -> { hits, branchesCovered, branches }
const packages = new Map();
for (const report of reports) {
  const xml = readFileSync(report, "utf8");
  const sources = [...xml.matchAll(/<source>([^<]*)<\/source>/g)].map(m => m[1]);
  for (const pkg of xml.matchAll(/<package\b([^>]*)>([\s\S]*?)<\/package>/g)) {
    const name = attr(pkg[1], "name");
    if (!packages.has(name)) packages.set(name, new Map());
    const files = packages.get(name);
    for (const cls of pkg[2].matchAll(/<class\b([^>]*)>([\s\S]*?)<\/class>/g)) {
      // Filenames are relative to one of the report's sources (or absolute): resolve, then name the file from src/.
      const filename = attr(cls[1], "filename");
      const full = isAbsolute(filename) ? filename
        : sources.map(s => join(s, filename)).find(p => existsSync(p)) ?? join(sources[0] ?? "", filename);
      const file = full.replace(/\\/g, "/").replace(/^.*?\/src\//, "src/");
      if (!files.has(file)) files.set(file, new Map());
      const lines = files.get(file);
      for (const line of cls[2].matchAll(/<line\b([^>]*?)\/?>/g)) {
        const number = Number(attr(line[1], "number"));
        const entry = lines.get(number) ?? { hits: 0, branchesCovered: 0, branches: 0 };
        entry.hits = Math.max(entry.hits, Number(attr(line[1], "hits")));
        const cond = (attr(line[1], "condition-coverage") ?? "").match(/\((\d+)\/(\d+)\)/);
        if (cond) {
          entry.branchesCovered = Math.max(entry.branchesCovered, Number(cond[1]));
          entry.branches = Math.max(entry.branches, Number(cond[2]));
        }
        lines.set(number, entry);
      }
    }
  }
}

function totals(entries) {
  const t = { lines: 0, covered: 0, branches: 0, branchesCovered: 0 };
  for (const e of entries) {
    t.lines++;
    if (e.hits > 0) t.covered++;
    t.branches += e.branches;
    t.branchesCovered += e.branchesCovered;
  }
  t.linePct = t.lines ? (100 * t.covered) / t.lines : 100;
  t.branchPct = t.branches ? (100 * t.branchesCovered) / t.branches : 100;
  return t;
}

const rows = [];
let failed = false;
for (const [name, min] of Object.entries(minimums)) {
  const files = packages.get(name);
  const got = files && totals([...files.values()].flatMap(lines => [...lines.values()]));
  const ok = got && got.linePct >= min.lines && got.branchPct >= min.branches;
  failed ||= !ok;
  rows.push(got
    ? `| ${name} | ${got.linePct.toFixed(2)} % (${got.covered}/${got.lines}, min ${min.lines}) | ${got.branchPct.toFixed(2)} % (${got.branchesCovered}/${got.branches}, min ${min.branches}) | ${ok ? "ok" : "**below minimum**"} |`
    : `| ${name} | missing (min ${min.lines}) | missing (min ${min.branches}) | **below minimum** |`);
}

// The least covered files, to show where tests are missing.
const byFile = [...packages.values()].flatMap(files => [...files].map(([file, lines]) => [file, totals(lines.values())]));
byFile.sort((a, b) => a[1].linePct - b[1].linePct || a[1].branchPct - b[1].branchPct);
const fileRows = byFile.slice(0, 10).map(([file, t]) =>
  `| ${file} | ${t.linePct.toFixed(1)} % (${t.covered}/${t.lines}) | ${t.branchPct.toFixed(1)} % (${t.branchesCovered}/${t.branches}) |`);

const table = ["| Assembly | Lines | Branches | |", "|---|---|---|---|", ...rows].join("\n");
const fileTable = ["| Least covered files | Lines | Branches |", "|---|---|---|", ...fileRows].join("\n");
console.log(`${table}\n\n${fileTable}`);
if (process.env.GITHUB_STEP_SUMMARY) appendFileSync(process.env.GITHUB_STEP_SUMMARY, `### C# coverage\n\n${table}\n\n${fileTable}\n`);
if (failed) {
  console.error("Coverage is below the minimum in coverage.json. Add tests for the new code (see AGENTS.md, Coverage).");
  process.exit(1);
}
