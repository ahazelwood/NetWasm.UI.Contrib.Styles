// Checks the published examples of the browser-targets package (samples/StylesTargetsSample) in Chromium, Firefox and
// WebKit: the served stylesheet was lowered by Lightning CSS for the app's old browsers (no nesting, no oklch()-only
// or color-mix() values, no media query ranges, -webkit-user-select added, minified), today's engines still render it
// as written, and the page shows the written file next to the served one.
//
//   node tests/e2e/targets-e2e.mjs <path to the playwright package> samples/StylesTargetsSample/bin/Release/net10.0-netwasm/publish [engine]
//
// Without an engine it runs all three.
import { createRequire } from "node:module";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { serve, open, pageChecks, watchErrors, report } from "./site.mjs";

const require = createRequire(import.meta.url);
const pw = require(process.argv[2] ?? "playwright");
const dir = process.argv[3] ?? "samples/StylesTargetsSample/bin/Release/net10.0-netwasm/publish";
const engines = process.argv[4] ? [process.argv[4]] : ["chromium", "firefox", "webkit"];
const SHEET = "StylesTargetsSample.styles.css";
const PKG = "NwUi.Contrib.Styles.Targets";

// The served stylesheet itself, as Lightning CSS wrote it, found from its link in index.html (at the short path, or
// at the longer fallback path under obj/ when NwUi's private target isn't changed).
const href = readFileSync(join(dir, "index.html"), "utf8").match(new RegExp(`<link rel="stylesheet" href="([^"]*${SHEET.replace(/\./g, "\\.")})"`))?.[1];
if (!href) { console.log(`index.html has no link to ${SHEET}`); process.exit(1); }
const sheetPath = join(dir, href);
const sheet = readFileSync(sheetPath, "utf8");
const textChecks = {
  "no nesting (&)": !sheet.includes("&"),
  "no color-mix()": !sheet.includes("color-mix"),
  "an rgb fallback before oklch()": /color:\s*(#[0-9a-f]{3,8}|rgb)/i.test(sheet),
  "no media query range": !/width\s*>=/.test(sheet) && /min-width/.test(sheet),
  "-webkit-user-select": sheet.includes("-webkit-user-select"),
  "minified": sheet.trim().split("\n").length === 1,
};
const sheetWrong = Object.keys(textChecks).filter(k => !textChecks[k]);
console.log(`stylesheet ${String(sheet.length).padEnd(4)} bytes      ${sheetWrong.length ? "FAIL" : "ok"} (${Object.keys(textChecks).length - sheetWrong.length}/${Object.keys(textChecks).length})`);
if (sheetWrong.length) console.log("   ", sheetWrong.join(", "));
let failures = sheetWrong.length;

for (const engine of engines) {
  const browser = await pw[engine].launch();
  const page = await browser.newPage({ viewport: { width: 1280, height: 900 } });
  const errors = watchErrors(page);
  await serve(page, dir);

  await open(page, "");
  const checks = await pageChecks(page, "", `${PKG} – component styles lowered for your browsers`, SHEET, ["Install", "The app's project file"]);
  checks["overview: cards"] = await page.$$eval(".example-card", e => e.length) === 3;
  checks["overview: links the main app's llms.txt"] = await page.$$eval('.site-footer a[href="../llms.txt"]', e => e.length) === 1;

  await open(page, "lowered");
  Object.assign(checks, await pageChecks(page, "lowered", `Older browsers example – ${PKG}`, SHEET, ["Card.nwui", "Card.nwui.css", `${SHEET} (served)`]));

  const result = await page.evaluate((sheetName) => {
    // Any CSS colour as [r, g, b, a] through a canvas, so oklch(), lab() and rgb() compare as the same colour.
    const ctx = document.createElement("canvas").getContext("2d", { willReadFrequently: true });
    const rgba = c => { ctx.clearRect(0, 0, 1, 1); ctx.fillStyle = "#000"; ctx.fillStyle = c; ctx.fillRect(0, 0, 1, 1); return [...ctx.getImageData(0, 0, 1, 1).data]; };
    // What the source colours compute to in this engine, unlowered.
    const probe = document.createElement("div");
    document.body.append(probe);
    probe.style.color = "oklch(72% 0.16 300)";
    const accent = getComputedStyle(probe).color;
    probe.style.color = "color-mix(in srgb, oklch(72% 0.16 300) 14%, #161626)";
    const tint = getComputedStyle(probe).color;
    probe.remove();

    const css = (el, prop) => getComputedStyle(el)[prop];
    const card = document.querySelector(".live article");
    const link = [...document.styleSheets].find(s => s.href && s.href.endsWith(sheetName));
    const nested = link ? [...link.cssRules].some(r => r.cssRules && r.cssRules.length && r.constructor.name === "CSSStyleRule") : null;
    const shown = document.querySelectorAll(".source-view pre")[2]?.textContent ?? "";
    return {
      label: [rgba(css(card.querySelector("p"), "color")), rgba(accent)],
      border: [rgba(css(card, "borderTopColor")), rgba(accent)],
      background: [rgba(css(card, "backgroundColor")), rgba(tint)],
      title: css(card.querySelector("h2"), "fontStyle"),
      note: css(card.querySelectorAll("p")[1], "textDecorationLine"),
      userSelect: css(card, "userSelect") || css(card, "webkitUserSelect"),
      nested,
      shownLowered: shown.includes("-webkit-user-select") && !shown.includes("&"),
    };
  }, SHEET);

  const close = ([a, b]) => a.every((v, i) => Math.abs(v - b[i]) <= 2);
  Object.assign(checks, {
    "label colour (oklch)": close(result.label),
    "border colour (oklch)": close(result.border),
    "background (color-mix)": close(result.background),
    "title italic (& .title)": result.title === "italic",
    "note underlined (@media range)": result.note === "underline",
    "user-select none": result.userSelect === "none",
    "no nested rules in the stylesheet": result.nested === false,
    "the page shows the served, lowered stylesheet": result.shownLowered,
  });

  failures += report(engine, browser.version(), checks, errors);
  await browser.close();
}

if (failures) {
  console.log(`${failures} failure(s)`);
  process.exit(1);
}
