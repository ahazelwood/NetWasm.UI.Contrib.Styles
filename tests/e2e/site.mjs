// Shared by the browser tests of the three example apps: serving a published app, opening one of its routes, and the
// checks every page gets (its title, its source files loaded, no sideways scrolling on a phone, the stylesheet linked
// once).
import { readFileSync, existsSync } from "node:fs";
import { join, extname } from "node:path";

const TYPES = {
  ".html": "text/html", ".mjs": "text/javascript", ".js": "text/javascript", ".wasm": "application/wasm",
  ".json": "application/json", ".css": "text/css", ".svg": "image/svg+xml", ".txt": "text/plain",
};

// A strict CSP: the component styles are an external stylesheet, so no inline styles are needed for them.
const CSP = "default-src 'self'; script-src 'self' 'wasm-unsafe-eval' blob:; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'self'";

/** Serves the published app in `dir` at http://app.test/, with index.html for client-side routes (as GitHub Pages' 404 does). */
export async function serve(page, dir) {
  await page.route("http://app.test/**", r => {
    const path = new URL(r.request().url()).pathname;
    let file = join(dir, path);
    if (!extname(path)) file = join(dir, "index.html");
    if (!existsSync(file)) return r.fulfill({ status: 404 });
    return r.fulfill({ status: 200, contentType: TYPES[extname(file)] ?? "application/octet-stream", body: readFileSync(file), headers: { "content-security-policy": CSP } });
  });
}

/** Opens a route and waits for its page: its heading and every source file shown next to the demo. */
export async function open(page, route) {
  await page.goto("http://app.test/" + route);
  await page.waitForSelector(".examples-main h1");
  await page.waitForFunction(() => document.querySelectorAll(".code-loading").length === 0 && document.querySelectorAll(".source-view").length === document.querySelectorAll(".source-view .code").length, null, { timeout: 15000 });
}

/** The checks every page gets, as name -> passed. */
export async function pageChecks(page, route, title, sheet, files) {
  const info = await page.evaluate((sheetName) => ({
    title: document.title,
    captions: [...document.querySelectorAll(".examples-main .code-caption")].map(e => e.textContent),
    empty: [...document.querySelectorAll(".examples-main .code pre")].filter(e => e.textContent.trim().length === 0).length,
    links: document.querySelectorAll(`link[rel="stylesheet"][href$="${sheetName}"]`).length,
  }), sheet);
  const checks = {
    [`/${route}: title`]: info.title === title,
    [`/${route}: sources shown`]: JSON.stringify(info.captions) === JSON.stringify(files) && info.empty === 0,
    [`/${route}: stylesheet linked once`]: info.links === 1,
  };
  // On a phone: nothing wider than the screen (code blocks scroll inside themselves).
  const size = page.viewportSize();
  await page.setViewportSize({ width: 375, height: 812 });
  checks[`/${route}: fits 375px`] = await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth);
  await page.setViewportSize(size);
  return checks;
}

/** Collects page errors and console errors. */
export function watchErrors(page) {
  const errors = [];
  page.on("pageerror", e => errors.push("pageerror: " + String(e.message).slice(0, 150)));
  page.on("console", m => { if (m.type() === "error") errors.push(m.text().slice(0, 150)); });
  return errors;
}

/** Prints one engine's result; returns the number of failures. */
export function report(engine, version, checks, errors) {
  const wrong = Object.keys(checks).filter(k => checks[k] !== true);
  console.log(`${engine.padEnd(8)} ${version.padEnd(16)} ${wrong.length ? "FAIL" : "ok"} (${Object.keys(checks).length - wrong.length}/${Object.keys(checks).length})`);
  for (const k of wrong) console.log(`   ${k}: ${checks[k] === false ? "failed" : JSON.stringify(checks[k])}`);
  if (errors.length) console.log("   errors:", [...new Set(errors)].join(" || "));
  return wrong.length + errors.length;
}
