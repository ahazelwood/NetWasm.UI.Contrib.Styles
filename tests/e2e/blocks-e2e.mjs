// Checks a published app whose styles are all in <style> blocks (tests/StyleBlocksApp): its stylesheet, known only
// after the bundle has run, is linked once at its short path and served, and each kind of block styles what it should.
//
//   node tests/e2e/blocks-e2e.mjs <path to the playwright package> tests/StyleBlocksApp/bin/Release/net10.0-netwasm/publish [engine]
//
// Without an engine it runs all three.
import { createRequire } from "node:module";
import { serve, watchErrors, report } from "./site.mjs";

const require = createRequire(import.meta.url);
const pw = require(process.argv[2] ?? "playwright");
const dir = process.argv[3] ?? "tests/StyleBlocksApp/bin/Release/net10.0-netwasm/publish";
const engines = process.argv[4] ? [process.argv[4]] : ["chromium", "firefox", "webkit"];

const css = (page, selector, prop) => page.$eval(selector, (e, p) => getComputedStyle(e)[p], prop);

let failures = 0;
for (const engine of engines) {
  const browser = await pw[engine].launch();
  const page = await browser.newPage();
  const errors = watchErrors(page);
  await serve(page, dir);
  const checks = {};
  const expect = (name, actual, expected) => { checks[name] = actual === expected ? true : { expected, actual }; };

  await page.goto("http://app.test/");
  await page.waitForSelector("#app article");

  const links = await page.$$eval('link[rel="stylesheet"]', e => e.map(l => l.getAttribute("href")));
  expect("stylesheet linked once, at its short path", links.join(), "_content/StyleBlocksApp/StyleBlocksApp.styles.css");
  expect("scoped: plain class names in the markup", await page.$eval("#app article", e => e.className), "card");
  expect("scoped: the scope attribute", await page.$eval("#app article", e => e.getAttributeNames().some(n => /^nw-[0-9a-z]{8}$/.test(n))), true);
  expect("scoped: a class", await css(page, "#app article", "paddingTop"), "16px");
  expect("scoped: an element selector", await css(page, "#app h3", "color"), "rgb(1, 2, 3)");
  expect("scoped: not outside the component", await css(page, "#outside", "color"), "rgb(0, 0, 0)");
  expect("scoped: not in a child component", await css(page, "#app span", "color"), "rgb(0, 0, 0)");
  expect("scoped: :deep() reaches a child component", await css(page, "#app span em", "color"), "rgb(4, 5, 6)");
  expect("module: a renamed class", await page.$eval("#app span", e => /^pill-[0-9a-z]{8}$/.test(e.className)), true);
  expect("module: SCSS", await css(page, "#app span", "borderTopWidth"), "3px");
  expect("plain: page-wide", await css(page, "body", "marginTop"), "7px");

  failures += report(engine, browser.version(), checks, errors);
  await browser.close();
}

if (failures) {
  console.log(`${failures} failure(s)`);
  process.exit(1);
}
