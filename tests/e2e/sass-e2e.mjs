// Checks the published examples of the Sass package (samples/SassSample) in Chromium, Firefox and WebKit: what Dart
// Sass compiled (a map with @each, an @function with @if, @extend, @for, sass:math and sass:color, a load-path
// partial) is scoped and applied, and each page shows its demo's real files.
//
//   node tests/e2e/sass-e2e.mjs <path to the playwright package> samples/SassSample/bin/Release/net10.0-netwasm/publish [engine]
//
// Without an engine it runs all three.
import { createRequire } from "node:module";
import { serve, open, pageChecks, watchErrors, report } from "./site.mjs";

const require = createRequire(import.meta.url);
const pw = require(process.argv[2] ?? "playwright");
const dir = process.argv[3] ?? "samples/SassSample/bin/Release/net10.0-netwasm/publish";
const engines = process.argv[4] ? [process.argv[4]] : ["chromium", "firefox", "webkit"];
const SHEET = "SassSample.styles.css";
const PKG = "NwUi.Contrib.Styles.Sass";

const css = (page, selector, prop) => page.$eval(selector, (e, p) => getComputedStyle(e)[p], prop);

let failures = 0;
for (const engine of engines) {
  const browser = await pw[engine].launch();
  const page = await browser.newPage({ viewport: { width: 1280, height: 900 } });
  const errors = watchErrors(page);
  await serve(page, dir);
  const checks = {};
  const expect = (name, actual, expected) => { checks[name] = actual === expected ? true : { expected, actual }; };

  await open(page, "");
  Object.assign(checks, await pageChecks(page, "", `${PKG} – full Sass for NetWasm.UI component styles`, SHEET, ["Install", "The app's project file"]));
  expect("overview: cards", await page.$$eval(".example-card", e => e.length), 4);
  expect("overview: links the main app's llms.txt", await page.$$eval('.site-footer a[href="../llms.txt"]', e => e.length), 1);

  // Maps and functions: @each over $colors, text-on() with @if, %button with @extend, tokens from the load path.
  await open(page, "palette");
  Object.assign(checks, await pageChecks(page, "palette", `Maps and functions example – ${PKG}`, SHEET, ["Palette.nwui", "Palette.nwui.scss", "styles/_tokens.scss"]));
  const button = n => `.live button:nth-child(${n})`;
  expect("palette: @each primary", await css(page, button(1), "backgroundColor"), "rgb(79, 53, 201)");
  expect("palette: text-on() @else (dark background)", await css(page, button(1), "color"), "rgb(255, 255, 255)");
  expect("palette: @each warning", await css(page, button(2), "backgroundColor"), "rgb(255, 203, 107)");
  expect("palette: text-on() @if (light background)", await css(page, button(2), "color"), "rgb(17, 17, 17)");
  expect("palette: @each danger", await css(page, button(3), "backgroundColor"), "rgb(212, 51, 90)");
  expect("palette: @extend %button, tokens.rem(12px)", await css(page, button(3), "paddingTop"), "12px");
  expect("palette: tokens.$radius * 2", await css(page, button(3), "borderTopLeftRadius"), "8px");
  expect("palette: gap tokens.rem(8px)", await css(page, '.live [class^="palette-"]', "columnGap"), "8px");
  expect("palette: renamed", await page.$eval(button(1), e => /^btn-primary-[0-9a-z]{8}$/.test(e.className)), true);

  // Loops and math: @for makes .level-1 to .level-3, a quarter to three quarters of the meter's content box.
  await open(page, "meter");
  Object.assign(checks, await pageChecks(page, "meter", `Loops and math example – ${PKG}`, SHEET, ["Meter.nwui", "Meter.nwui.scss"]));
  const level = n => `.live [class^="meter-"] > div:nth-child(${n})`;
  expect("meter: math.div($width, 24) padding", await css(page, '.live [class^="meter-"]', "paddingTop"), "10px");
  expect("meter: level-1, 25% of 220px", await css(page, level(1), "width"), "55px");
  expect("meter: level-2", await css(page, level(2), "width"), "110px");
  expect("meter: level-3", await css(page, level(3), "width"), "165px");
  expect("meter: color.mix() differs per level", await css(page, level(1), "backgroundColor") !== await css(page, level(3), "backgroundColor"), true);

  failures += report(engine, browser.version(), checks, errors);
  await browser.close();
}

if (failures) {
  console.log(`${failures} failure(s)`);
  process.exit(1);
}
