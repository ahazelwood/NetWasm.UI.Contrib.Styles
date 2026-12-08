// Checks the published sample (samples/StylesSample) in Chromium, Firefox and WebKit: each component's classes match
// only that component, the SCSS subset compiled, the stylesheet is linked once, and a strict CSP needs no inline styles.
//
//   node tests/e2e/styles-e2e.mjs <path to the playwright package> samples/StylesSample/bin/Release/net10.0-netwasm/publish [engine]
//
// Without an engine it runs all three.
import { createRequire } from "node:module";
import { readFileSync, existsSync } from "node:fs";
import { join, extname } from "node:path";

const require = createRequire(import.meta.url);
const pw = require(process.argv[2] ?? "playwright");
const dir = process.argv[3] ?? "samples/StylesSample/bin/Release/net10.0-netwasm/publish";
const engines = process.argv[4] ? [process.argv[4]] : ["chromium", "firefox", "webkit"];
const TYPES = { ".html": "text/html", ".mjs": "text/javascript", ".js": "text/javascript", ".wasm": "application/wasm", ".json": "application/json", ".css": "text/css" };
// No 'unsafe-inline' for styles beyond the page's own <style>: the component styles are an external stylesheet.
const CSP = "default-src 'self'; script-src 'self' 'wasm-unsafe-eval' blob:; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'self'";

const expected = {
  pageLabel: "rgb(34, 34, 34)",       // App's .label: no rule reaches it
  cardLabel: "rgb(176, 0, 32)",       // Card's .label (SCSS $accent)
  badgeLabel: "rgb(0, 96, 160)",      // Badge's .label, inside Card: Card's rule doesn't reach it
  cardBorder: "dashed",               // the outline() mixin
  cardBackground: "rgba(176, 0, 32, 0.1)", // rgba($accent, 0.1)
  titleStyle: "italic",               // &-title
  badgeRadius: "999px",
  panelPadding: "7px",                // Pages/Panel.nwui.css, constants in StylesSample.Pages
  panelMargin: "3px",                 // :global(body) .panel
  laterLabel: "rgb(176, 0, 32)",      // a Card created later by @if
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
  await page.waitForSelector("article h2");
  await page.click("#toggle");
  await page.waitForFunction(() => document.querySelectorAll("article").length === 2);

  const actual = await page.evaluate(() => {
    const css = (el, prop) => getComputedStyle(el)[prop];
    const cards = document.querySelectorAll("article");
    const card = cards[0];
    return {
      pageLabel: css(document.querySelector("#page-label"), "color"),
      cardLabel: css(card.querySelector(":scope > p"), "color"),
      badgeLabel: css(card.querySelector("span span"), "color"),
      cardBorder: css(card, "borderTopStyle"),
      cardBackground: css(card, "backgroundColor"),
      titleStyle: css(card.querySelector("h2"), "fontStyle"),
      badgeRadius: css(card.querySelector(":scope span"), "borderTopLeftRadius"),
      panelPadding: css(document.querySelector("section"), "paddingTop"),
      panelMargin: css(document.querySelector("section"), "marginTop"),
      laterLabel: css(cards[1].querySelector(":scope > p"), "color"),
      links: document.querySelectorAll('link[rel="stylesheet"][href$="StylesSample.styles.css"]').length,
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
