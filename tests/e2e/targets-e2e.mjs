// Checks the published StylesTargetsSample (NetWasm.UI.Contrib.Styles.Targets) in Chromium, Firefox and WebKit: the
// served stylesheet was lowered by Lightning CSS for the sample's old browsers (no nesting, no oklch()-only or
// color-mix() values, no media query ranges, -webkit-user-select added, minified), and today's engines still render
// it as written.
//
//   node tests/e2e/targets-e2e.mjs <path to the playwright package> samples/StylesTargetsSample/bin/Release/net10.0-netwasm/publish [engine]
//
// Without an engine it runs all three.
import { createRequire } from "node:module";
import { readFileSync, existsSync } from "node:fs";
import { join, extname } from "node:path";

const require = createRequire(import.meta.url);
const pw = require(process.argv[2] ?? "playwright");
const dir = process.argv[3] ?? "samples/StylesTargetsSample/bin/Release/net10.0-netwasm/publish";
const engines = process.argv[4] ? [process.argv[4]] : ["chromium", "firefox", "webkit"];
const TYPES = { ".html": "text/html", ".mjs": "text/javascript", ".js": "text/javascript", ".wasm": "application/wasm", ".json": "application/json", ".css": "text/css" };
const CSP = "default-src 'self'; script-src 'self' 'wasm-unsafe-eval' blob:; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'self'";
const SHEET = "StylesTargetsSample.styles.css";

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
  const page = await browser.newPage();
  const errors = [];
  page.on("pageerror", e => errors.push("pageerror: " + String(e.message).slice(0, 150)));
  page.on("console", m => { if (m.type() === "error") errors.push(m.text().slice(0, 150)); });
  await page.route("http://app.test/**", r => {
    let p = new URL(r.request().url()).pathname;
    if (p.endsWith("/")) p += "index.html";
    const f = join(dir, p);
    if (!existsSync(f)) return r.fulfill({ status: 404 });
    return r.fulfill({ status: 200, contentType: TYPES[extname(f)] ?? "application/octet-stream", body: readFileSync(f), headers: { "content-security-policy": CSP } });
  });
  await page.goto("http://app.test/");
  await page.waitForSelector("article h2");

  const result = await page.evaluate((sheetName) => {
    // Any CSS colour as [r, g, b, a] through a canvas, so oklch(), lab() and rgb() compare as the same colour.
    const ctx = document.createElement("canvas").getContext("2d", { willReadFrequently: true });
    const rgba = c => { ctx.clearRect(0, 0, 1, 1); ctx.fillStyle = "#000"; ctx.fillStyle = c; ctx.fillRect(0, 0, 1, 1); return [...ctx.getImageData(0, 0, 1, 1).data]; };
    // What the source colours compute to in this engine, unlowered.
    const probe = document.createElement("div");
    document.body.append(probe);
    probe.style.color = "oklch(45% 0.18 25)";
    const accent = getComputedStyle(probe).color;
    probe.style.color = "color-mix(in srgb, oklch(45% 0.18 25) 10%, white)";
    const tint = getComputedStyle(probe).color;
    probe.remove();

    const css = (el, prop) => getComputedStyle(el)[prop];
    const card = document.querySelector("article");
    const link = [...document.styleSheets].find(s => s.href && s.href.endsWith(sheetName));
    const nested = link ? [...link.cssRules].some(r => r.cssRules && r.cssRules.length && r.constructor.name === "CSSStyleRule") : null;
    return {
      label: [rgba(css(card.querySelector("p"), "color")), rgba(accent)],
      border: [rgba(css(card, "borderTopColor")), rgba(accent)],
      background: [rgba(css(card, "backgroundColor")), rgba(tint)],
      title: css(card.querySelector("h2"), "fontStyle"),
      note: css(card.querySelectorAll("p")[1], "textDecorationLine"),
      userSelect: css(card, "userSelect") || css(card, "webkitUserSelect"),
      pageLabel: css(document.querySelector("#page-label"), "color"),
      links: document.querySelectorAll(`link[rel="stylesheet"][href$="${sheetName}"]`).length,
      nested,
    };
  }, SHEET);

  const close = ([a, b]) => a.every((v, i) => Math.abs(v - b[i]) <= 2);
  const checks = {
    "label colour (oklch)": close(result.label),
    "border colour (oklch)": close(result.border),
    "background (color-mix)": close(result.background),
    "title italic (& .title)": result.title === "italic",
    "note underlined (@media range)": result.note === "underline",
    "user-select none": result.userSelect === "none",
    "page label untouched": result.pageLabel === "rgb(34, 34, 34)",
    "stylesheet linked once": result.links === 1,
    "no nested rules in the stylesheet": result.nested === false,
  };
  const wrong = Object.keys(checks).filter(k => !checks[k]);
  console.log(`${engine.padEnd(8)} ${browser.version().padEnd(16)} ${wrong.length ? "FAIL" : "ok"} (${Object.keys(checks).length - wrong.length}/${Object.keys(checks).length})`);
  if (wrong.length) console.log("   ", wrong.join(", "), JSON.stringify(result));
  if (errors.length) console.log("   errors:", [...new Set(errors)].join(" || "));
  failures += wrong.length + errors.length;
  await browser.close();
}

if (failures) {
  console.log(`${failures} failure(s)`);
  process.exit(1);
}
