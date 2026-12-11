// Prepares the examples for GitHub Pages: the main app at the root and the other apps in sub-folders, one site.
//
//   node tools/pages.mjs <site folder> <base path, e.g. /NetWasm.UI.Contrib.Styles/> <app>=<route,route,...> ...
//
// <app> is a folder of the site ("." for the root) holding a published app; the routes are its client-side pages.
// For each app it sets <base href> to the path the app is served under and writes a copy of index.html for every
// route as <route>.html: Pages serves /sass/palette from sass/palette.html, so a deep link loads the right app. The
// root index.html is also copied to 404.html for any other path, and .nojekyll is added. What browsers don't need
// (*.dll, *.pdb) is removed. tests/e2e/pages-e2e.mjs opens every page of every app the way Pages serves them.
import { readFileSync, writeFileSync, readdirSync, rmSync, statSync, existsSync } from "node:fs";
import { join } from "node:path";

const [site, basePath, ...apps] = process.argv.slice(2);
if (!site || !basePath?.startsWith("/") || !basePath.endsWith("/") || apps.length === 0 || apps.some(a => !a.includes("="))) {
  console.error("usage: node tools/pages.mjs <site folder> </base/path/> <app>=<route,...> ...");
  process.exit(1);
}

const BASE = /<base href="[^"]*"\s*\/?>/;
for (const app of apps) {
  const [folder, list] = app.split("=");
  const dir = folder === "." ? site : join(site, folder);
  const index = join(dir, "index.html");
  if (!existsSync(index)) {
    console.error(`${index} doesn't exist`);
    process.exit(1);
  }

  const html = readFileSync(index, "utf8");
  if (!BASE.test(html)) {
    console.error(`${index} has no <base href>`);
    process.exit(1);
  }

  const appBase = folder === "." ? basePath : `${basePath}${folder}/`;
  const withBase = html.replace(BASE, `<base href="${appBase}" />`);
  writeFileSync(index, withBase);
  const routes = list.split(",").filter(Boolean);
  for (const route of routes) {
    if (!/^[a-z0-9-]+$/.test(route) || existsSync(join(dir, route)) || existsSync(join(dir, `${route}.html`))) {
      console.error(`route "${route}" of ${folder} is not a plain name, or clashes with a published file`);
      process.exit(1);
    }

    writeFileSync(join(dir, `${route}.html`), withBase);
  }

  if (folder === ".") {
    writeFileSync(join(site, "404.html"), withBase);
  }

  console.log(`pages: ${folder} at ${appBase}, ${routes.length} route page(s)`);
}

writeFileSync(join(site, ".nojekyll"), "");
let removed = 0;
const prune = d => {
  for (const name of readdirSync(d)) {
    const p = join(d, name);
    if (statSync(p).isDirectory()) prune(p);
    else if (/\.(dll|pdb)$/i.test(name)) { rmSync(p); removed++; }
  }
};
prune(site);
console.log(`pages: 404.html, .nojekyll, removed ${removed} .dll/.pdb files`);
