// Adapted from the NetWasm.UI site (https://github.com/matengo/NetWasm.UI/tree/main/site, MIT).
// [JSImport] module "site.interop" (see SiteJs.cs). Plain values in, plain values out.

export function copyText(text) {
  navigator.clipboard?.writeText(text).catch(() => {});
}

// Promise<string> -> Task<string>. Paths are relative to <base href>.
export async function fetchText(path) {
  const response = await fetch(new URL(path, document.baseURI));
  if (!response.ok) throw new Error(`${response.status} ${response.statusText}`);
  return await response.text();
}

export function setTitle(title) {
  document.title = title;
}

// The href (relative to <base href>) of the page's <link rel="stylesheet"> for the file `name`: where the build put it.
export function stylesheetHref(name) {
  const link = [...document.querySelectorAll('link[rel="stylesheet"]')]
    .find(l => { const href = l.getAttribute("href"); return href === name || href.endsWith("/" + name); });
  return link ? link.getAttribute("href") : name;
}
