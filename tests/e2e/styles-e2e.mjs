// Checks the published examples of the main package (samples/StylesSample) in Chromium, Firefox and WebKit: on each
// page, each component's classes match only that component, the SCSS subset compiled, classes bound to signals and
// elements made later get their styles, :global() reaches outside, and the page shows its demo's real files.
//
//   node tests/e2e/styles-e2e.mjs <path to the playwright package> samples/StylesSample/bin/Release/net10.0-netwasm/publish [engine]
//
// Without an engine it runs all three.
import { createRequire } from "node:module";
import { serve, open, pageChecks, watchErrors, report } from "./site.mjs";

const require = createRequire(import.meta.url);
const pw = require(process.argv[2] ?? "playwright");
const dir = process.argv[3] ?? "samples/StylesSample/bin/Release/net10.0-netwasm/publish";
const engines = process.argv[4] ? [process.argv[4]] : ["chromium", "firefox", "webkit"];
const SHEET = "StylesSample.styles.css";
const PKG = "NwUi.Contrib.Styles";

const css = (page, selector, prop) => page.$eval(selector, (e, p) => getComputedStyle(e)[p], prop);

let failures = 0;
for (const engine of engines) {
  const browser = await pw[engine].launch();
  const page = await browser.newPage({ viewport: { width: 1280, height: 900 } });
  const errors = watchErrors(page);
  await serve(page, dir);
  const checks = {};
  const expect = (name, actual, expected) => { checks[name] = actual === expected ? true : { expected, actual }; };

  // Overview: a card per example, and links to the other two apps.
  await open(page, "");
  Object.assign(checks, await pageChecks(page, "", `${PKG} – scoped component styles for NetWasm.UI`, SHEET, ["Install", "Card.nwui and Card.nwui.css"]));
  expect("overview: cards", await page.$$eval(".example-card", e => e.length), 7);
  // The footer links the docs for AI coding agents, published with the site.
  const llms = await page.$eval('.site-footer a[href="llms.txt"]', a => fetch(a.href).then(r => r.ok ? r.text() : "")).catch(() => "");
  expect("overview: llms.txt linked and served", llms.startsWith("# NwUi.Contrib.Styles\n"), true);

  // Scoped classes: Card's .label, Badge's .label inside it, and a plain .label on the page.
  await open(page, "scoping");
  Object.assign(checks, await pageChecks(page, "scoping", `Scoped classes example – ${PKG}`, SHEET,
    ["ScopingDemo.nwui", "ScopingDemo.nwui.css", "Card.nwui", "Card.nwui.css", "Badge.nwui", "Badge.nwui.css"]));
  expect("scoping: Card's .label (.card .label)", await css(page, ".live article > p", "color"), "rgb(255, 143, 163)");
  expect("scoping: Badge's .label, inside Card", await css(page, ".live article span span", "color"), "rgb(47, 213, 197)");
  expect("scoping: Badge's own rule", await css(page, ".live article > span", "borderTopLeftRadius"), "999px");
  expect("scoping: the page's plain .label", await css(page, ".live p.label", "color"), "rgb(232, 232, 242)");
  expect("scoping: renamed", await page.$eval(".live article", e => /^card-[0-9a-z]{8}$/.test(e.className)), true);

  // SCSS: a partial, variables, a mixin, &-suffix and rgba() of a variable.
  await open(page, "scss");
  Object.assign(checks, await pageChecks(page, "scss", `SCSS example – ${PKG}`, SHEET, ["AlertDemo.nwui", "Alert.nwui", "Alert.nwui.scss", "_tokens.scss"]));
  expect("scss: tone() border", await css(page, ".live [role=note]:nth-child(1)", "borderLeftColor"), "rgb(124, 92, 255)");
  expect("scss: rgba($color, 0.12)", await css(page, ".live [role=note]:nth-child(1)", "backgroundColor"), "rgba(124, 92, 255, 0.12)");
  expect("scss: nested title in the mixin", await css(page, ".live [role=note]:nth-child(2) strong", "color"), "rgb(47, 213, 197)");
  expect("scss: $space from the partial", await css(page, ".live [role=note]:nth-child(3)", "paddingTop"), "12.8px");
  expect("scss: &-text", await css(page, ".live [role=note] p", "color"), "rgb(154, 154, 181)");
  // The SCSS file shown next to the demo is highlighted: at-rules, variables, class selectors and properties.
  const tokens = await page.$$eval(".source-view", views => {
    const scss = views.find(v => v.querySelector(".code-caption").textContent === "Alert.nwui.scss");
    const all = cls => [...scss.querySelectorAll("." + cls)].map(e => e.textContent);
    return { dir: all("tk-dir"), variable: all("tk-var"), tag: all("tk-tag"), prop: all("tk-ty"), com: all("tk-com").length };
  });
  expect("scss: highlighted at-rules", ["@use", "@mixin", "@include"].every(t => tokens.dir.includes(t)), true);
  expect("scss: highlighted variables", ["$color", "$space", "$violet"].every(t => tokens.variable.includes(t)), true);
  expect("scss: highlighted classes", [".alert", ".alert-title"].every(t => tokens.tag.includes(t)), true);
  expect("scss: highlighted properties", ["padding", "border-left-color"].every(t => tokens.prop.includes(t)), true);
  expect("scss: highlighted comment", tokens.com, 1);

  // Classes that change: a class bound to a signal, @foreach items and @if answers.
  await open(page, "conditional");
  Object.assign(checks, await pageChecks(page, "conditional", `Classes that change example – ${PKG}`, SHEET, ["Faq.nwui", "Faq.nwui.css"]));
  expect("conditional: open item (&.is-open)", await css(page, ".live section:nth-child(1)", "borderTopColor"), "rgb(124, 92, 255)");
  expect("conditional: .is-open & on the question", await css(page, ".live section:nth-child(1) button", "color"), "rgb(185, 168, 255)");
  await page.click(".live section:nth-child(2) button");
  await page.waitForSelector(".live section:nth-child(2) p");
  await page.waitForTimeout(400); // the border's transition
  expect("conditional: one answer", await page.$$eval(".live section p", e => e.length), 1);
  expect("conditional: the answer made by @if", await css(page, ".live section:nth-child(2) p", "color"), "rgb(154, 154, 181)");
  expect("conditional: second item open", await css(page, ".live section:nth-child(2)", "borderTopColor"), "rgb(124, 92, 255)");
  expect("conditional: first item closed", await css(page, ".live section:nth-child(1)", "borderTopColor"), "rgb(42, 42, 66)");

  // Page-wide rules: :global([data-theme="light"]) .notice, in a component in a folder.
  await open(page, "global");
  Object.assign(checks, await pageChecks(page, "global", `Page-wide rules example – ${PKG}`, SHEET, ["ThemeDemo.nwui", "Widgets/Notice.nwui", "Widgets/Notice.nwui.css"]));
  expect("global: dark notice", await css(page, ".live [data-theme] > p", "backgroundColor"), "rgb(29, 29, 49)");
  await page.click(".live [data-theme] > button");
  await page.waitForSelector(".live [data-theme=light]");
  await page.waitForTimeout(300);
  expect("global: light notice", await css(page, ".live [data-theme] > p", "backgroundColor"), "rgb(241, 240, 251)");

  // What the build writes: the constants are the names in the served stylesheet.
  await open(page, "output");
  Object.assign(checks, await pageChecks(page, "output", `What the build writes example – ${PKG}`, SHEET,
    ["OutputDemo.nwui", "StylesSample.styles.g.cs (generated)", "StylesSample.styles.css (served)"]));
  const names = await page.$$eval(".live td + td", e => e.map(td => td.textContent));
  const sheet = await page.$$eval(".source-view pre", e => e[2].textContent);
  expect("output: constants are renamed classes", names.length === 5 && names.every(n => /^[a-z-]+-[0-9a-z]{8}$/.test(n)), true);
  expect("output: each is in the served stylesheet", names.every(n => sheet.includes("." + n)), true);

  // An unknown route.
  await page.goto("http://app.test/nowhere");
  await page.waitForSelector(".not-found");
  expect("404: title", await page.title(), `Not found – ${PKG}`);

  failures += report(engine, browser.version(), checks, errors);
  await browser.close();
}

if (failures) {
  console.log(`${failures} failure(s)`);
  process.exit(1);
}
