// Checks the published Sass sample (samples/SassSample) in Chromium, Firefox and WebKit: what Dart Sass compiled
// (a map with @each, an @function with @if, @extend, @for, sass:math, a load-path partial) is scoped and applied,
// and the stylesheet is linked once.
//
//   node tests/e2e/sass-e2e.mjs <path to the playwright package> samples/SassSample/bin/Release/net10.0-netwasm/publish [engine]
//
// Without an engine it runs all three.
import { createRequire } from "node:module";
import { readFileSync, existsSync } from "node:fs";
import { join, extname } from "node:path";

const require = createRequire(import.meta.url);
const pw = require(process.argv[2] ?? "playwright");
const dir = process.argv[3] ?? "samples/SassSample/bin/Release/net10.0-netwasm/publish";
const engines = process.argv[4] ? [process.argv[4]] : ["chromium", "firefox", "webkit"];
const TYPES = { ".html": "text/html", ".mjs": "text/javascript", ".js": "text/javascript", ".wasm": "application/wasm", ".json": "application/json", ".css": "text/css" };
const CSP = "default-src 'self'; script-src 'self' 'wasm-unsafe-eval' blob:; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'self'";

const expected = {
  primaryBackground: "rgb(0, 96, 160)",   // @each over the $colors map
  primaryColor: "rgb(255, 255, 255)",     // text-on(): the @else branch, for a dark background
  warningBackground: "rgb(240, 192, 0)",
  warningColor: "rgb(17, 17, 17)",        // text-on(): the @if branch, for a light one
  dangerBackground: "rgb(176, 0, 32)",
  dangerColor: "rgb(255, 255, 255)",
  padding: "12px",                        // @extend %button; tokens.rem(12px) from the load path
  radius: "8px",                          // tokens.$radius * 2
  gap: "8px",                             // .palette { gap: tokens.rem(8px) }
  level1: "50px",                         // @for, math.percentage(math.div(1, 4)) of 200px
  level2: "100px",
  level3: "150px",
  meterMargin: "20px",                    // math.div($width, 10)
  scoped: true,                           // .btn-primary renamed: btn-primary-<8 characters>
  links: 1,
};

let failures = 0;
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
  await page.waitForSelector("#level-3");

  const actual = await page.evaluate(() => {
    const el = id => document.getElementById(id);
    const css = (e, prop) => getComputedStyle(e)[prop];
    return {
      primaryBackground: css(el("primary"), "backgroundColor"),
      primaryColor: css(el("primary"), "color"),
      warningBackground: css(el("warning"), "backgroundColor"),
      warningColor: css(el("warning"), "color"),
      dangerBackground: css(el("danger"), "backgroundColor"),
      dangerColor: css(el("danger"), "color"),
      padding: css(el("primary"), "paddingTop"),
      radius: css(el("danger"), "borderTopLeftRadius"),
      gap: css(el("primary").parentElement, "columnGap"),
      level1: css(el("level-1"), "width"),
      level2: css(el("level-2"), "width"),
      level3: css(el("level-3"), "width"),
      meterMargin: css(el("level-1").parentElement, "marginTop"),
      scoped: /^btn-primary-[0-9a-z]{8}$/.test(el("primary").className),
      links: document.querySelectorAll('link[rel="stylesheet"][href$="SassSample.styles.css"]').length,
    };
  });

  const wrong = Object.keys(expected).filter(k => actual[k] !== expected[k]);
  console.log(`${engine.padEnd(8)} ${browser.version().padEnd(16)} ${wrong.length ? "FAIL" : "ok"} (${Object.keys(expected).length - wrong.length}/${Object.keys(expected).length})`);
  for (const k of wrong) console.log(`   ${k}: expected ${expected[k]}, got ${actual[k]}`);
  if (errors.length) console.log("   errors:", [...new Set(errors)].join(" || "));
  failures += wrong.length + errors.length;
  await browser.close();
}

if (failures) {
  console.log(`${failures} failure(s)`);
  process.exit(1);
}
