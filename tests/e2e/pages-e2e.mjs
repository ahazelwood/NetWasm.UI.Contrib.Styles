// Checks the examples site as GitHub Pages serves it (tools/pages.mjs output, three apps in one site, under a base
// path): every page of every app, found from the sidebars, opened by its own URL (a deep link), shows that page with
// its files; the links between the apps work; llms.txt and llms-full.txt are served; an unknown path gets the 404 page.
//
//   node tests/e2e/pages-e2e.mjs <path to the playwright package> <site folder> </base/path/> [engine]
import { createRequire } from "node:module";
import { readFileSync, existsSync, statSync } from "node:fs";
import { join, extname } from "node:path";

const require = createRequire(import.meta.url);
const pw = require(process.argv[2] ?? "playwright");
const site = process.argv[3];
const base = process.argv[4] ?? "/NetWasm.UI.Contrib.Styles/";
const engines = process.argv[5] ? [process.argv[5]] : ["chromium", "firefox", "webkit"];
const origin = "http://pages.test";
const TYPES = {
  ".html": "text/html", ".mjs": "text/javascript", ".js": "text/javascript", ".wasm": "application/wasm",
  ".json": "application/json", ".css": "text/css", ".svg": "image/svg+xml", ".txt": "text/plain",
};

// GitHub Pages' rules: a file; a folder redirects to its slash and serves index.html; /x serves x.html; else
// 404.html with status 404.
function resolve(path) {
  if (!path.startsWith(base)) return { status: 404 };
  const rel = decodeURIComponent(path.slice(base.length));
  const file = join(site, rel);
  if (existsSync(file) && statSync(file).isFile()) return { status: 200, file };
  if (existsSync(file) && statSync(file).isDirectory()) {
    if (!path.endsWith("/")) return { status: 301, location: path + "/" };
    if (existsSync(join(file, "index.html"))) return { status: 200, file: join(file, "index.html") };
  }
  if (existsSync(file + ".html")) return { status: 200, file: file + ".html" };
  return { status: 404, file: join(site, "404.html") };
}

let failures = 0;
for (const engine of engines) {
  const browser = await pw[engine].launch();
  const page = await browser.newPage({ viewport: { width: 1280, height: 900 } });
  const errors = [], bad = [];
  page.on("pageerror", e => errors.push("pageerror: " + String(e.message).slice(0, 150)));
  page.on("console", m => { if (m.type() === "error" && !m.text().includes("404")) errors.push(m.text().slice(0, 150)); });
  page.on("response", r => { if (r.status() >= 400 && !r.url().includes("/no-such-page")) bad.push(`${r.status()} ${r.url()}`); });
  await page.route(`${origin}/**`, r => {
    const res = resolve(new URL(r.request().url()).pathname);
    if (res.status === 301) return r.fulfill({ status: 301, headers: { location: res.location } });
    if (!res.file) return r.fulfill({ status: 404, body: "" });
    return r.fulfill({ status: res.status, contentType: TYPES[extname(res.file)] ?? "application/octet-stream", body: readFileSync(res.file) });
  });

  const checks = {};
  const check = (name, ok, detail) => { checks[name] = ok ? true : (detail ?? false); };
  const ready = async () => {
    await page.waitForSelector(".examples-main h1", { timeout: 15000 });
    await page.waitForFunction(() => document.querySelectorAll(".code-loading").length === 0 && document.querySelectorAll(".source-view").length === document.querySelectorAll(".source-view .code").length, null, { timeout: 15000 });
  };

  // Each app's overview, then every page in its sidebar, each opened by its own URL.
  const apps = [base, base + "sass/", base + "targets/"];
  let pages = 0;
  for (const app of apps) {
    await page.goto(origin + app);
    await ready();
    const links = await page.$$eval(".examples-nav a", as => as.map(a => ({ href: a.href, other: a.classList.contains("other-app"), text: a.textContent })));
    const others = links.filter(l => l.other).map(l => new URL(l.href).pathname);
    check(`${app}: links to the other two apps`, JSON.stringify(others.sort()) === JSON.stringify(apps.filter(a => a !== app).sort()), others.join(" "));
    check(`${app}: footer llms.txt resolves to the root`, await page.$eval('.site-footer a[href$="llms.txt"]', a => new URL(a.href).pathname) === base + "llms.txt");
    for (const link of links.filter(l => !l.other)) {
      const path = new URL(link.href).pathname;
      await page.goto(origin + path);
      await ready().catch(() => {});
      const info = await page.evaluate(() => ({
        h1: document.querySelector(".examples-main h1")?.textContent ?? "",
        notFound: !!document.querySelector(".not-found"),
        active: document.querySelector(".examples-nav a.active")?.textContent ?? "",
        failed: document.body.textContent.includes("Could not load the source"),
        sheets: [...document.querySelectorAll('link[rel="stylesheet"]')].filter(l => l.href.endsWith(".styles.css")).length,
      }));
      check(`${path}: opens by its own URL`, !info.notFound && info.h1.length > 0 && info.active === link.text.trim(), JSON.stringify(info));
      check(`${path}: files loaded`, !info.failed);
      check(`${path}: one component stylesheet`, info.sheets === 1, info.sheets);
      pages++;
    }
  }
  check("every app has pages", pages >= 3 + 5 + 2 + 1, pages);

  // The docs for coding agents.
  const llms = await page.evaluate(u => fetch(u).then(r => r.ok ? r.text() : ""), origin + base + "llms.txt");
  check("llms.txt served", llms.startsWith("# NwUi.Contrib.Styles\n"));
  const full = await page.evaluate(u => fetch(u).then(r => r.ok ? r.text() : ""), origin + base + "llms-full.txt");
  check("llms-full.txt served, with the skill", full.includes("## Rules agents get wrong") && full.includes("<!-- README.md -->"));

  // An unknown path: Pages answers 404 with 404.html, and the main app shows its own not-found page.
  const response = await page.goto(origin + base + "no-such-page");
  await page.waitForSelector(".not-found", { timeout: 15000 }).catch(() => {});
  check("unknown path: status 404", response.status() === 404, response.status());
  check("unknown path: the app's 404 page", await page.title() === "Not found – NwUi.Contrib.Styles", await page.title());

  check("no failed requests", bad.length === 0, bad.join(" | "));
  const wrong = Object.keys(checks).filter(k => checks[k] !== true);
  console.log(`${engine.padEnd(8)} ${browser.version().padEnd(16)} ${wrong.length ? "FAIL" : "ok"} (${Object.keys(checks).length - wrong.length}/${Object.keys(checks).length}, ${pages} pages)`);
  for (const k of wrong) console.log(`   ${k}: ${JSON.stringify(checks[k])}`);
  if (errors.length) console.log("   errors:", [...new Set(errors)].join(" || "));
  failures += wrong.length + errors.length;
  await browser.close();
}

if (failures) {
  console.log(`${failures} failure(s)`);
  process.exit(1);
}
