# Browser targets: NwUi.Contrib.Styles.Targets

`NwUi.Contrib.Styles` writes component styles as they are written: native CSS nesting stays nested, `oklch()`
stays `oklch()`. That keeps the main package free of native tools, as NetWasm.UI asked. `NwUi.Contrib.Styles.Targets`
is the separate, opt-in step for an app that wants more: when it is referenced, the bundled
`<AssemblyName>.styles.css` goes through [Lightning CSS](https://lightningcss.dev), which

- lowers syntax that the app's browsers lack (nesting, `oklch()` / `lab()` / `color-mix()`, media query ranges, ...),
- adds the vendor prefixes they need (`-webkit-user-select`, ...),
- minifies in Release.

**Using an AI coding agent?** See [AI coding assistants](ai-assistants.md): an agent skill that covers this package
too, `llms.txt`, and lines for your project's `AGENTS.md`.

## Design

### Getting Lightning CSS onto the machine without Node

Lightning CSS publishes an official command-line build for each OS and CPU as an npm package
(`lightningcss-cli-linux-x64-gnu`, `lightningcss-cli-win32-x64-msvc`, ...). An npm package is a `.tgz` at a fixed URL
on the registry, so it can be fetched and unpacked without Node or npm.

Two ways were weighed:

| | In the package | Downloaded on first use (chosen) |
|---|---|---|
| Package size | ~24 MB (10 builds of ~2.4 MB compressed, ~7.5 MB each unpacked) | ~30 KB |
| Per machine | every build, for every package version | one ~2.4 MB download |
| Network at build time | no | the first build only (then cached) |
| Trust | NuGet's package hash and signature | a SHA-256 pinned in the package, checked twice |

Downloading wins on size by three orders of magnitude, and a pinned SHA-256 gives the same guarantee as shipping the
bytes: the build runs exactly the binary this package was tested with, or nothing. For machines that can't reach
registry.npmjs.org there are two settings: `NetWasmUIContribStylesLightningCssRegistry` (an npm mirror such as an
Artifactory or Verdaccio; the hash is still checked) and `NetWasmUIContribStylesLightningCss` (a binary you provide,
which is not checked).

The download is cached in this package's own folder in the NuGet packages folder,
`~/.nuget/packages/nwui.contrib.styles.targets/<version>/lightningcss/1.33.0/<platform>/`, so it is once per
machine and package version, goes away with `dotnet nuget locals all --clear`, and is in CI's NuGet cache. If that
folder can't be written (a read-only or shared packages folder), the project's `obj/lightningcss/` is used instead.

The platform is picked as Lightning CSS's own npm install does: Windows x64 and Arm64, macOS x64 and Arm64, Linux x64
and Arm64 (glibc or musl, by `/lib/ld-musl-*`), Linux Arm (glibc) and FreeBSD x64. Elsewhere the build stops with
NWCS103 and says to set `NetWasmUIContribStylesLightningCss`.

The tarball is unpacked by the task itself (GZip and a small tar reader), and the binary made executable through
`File.SetUnixFileMode`, so no `tar` or `chmod` is run. The main package and CI need no native tools for this; CI
downloads the binary like any user's build.

Lightning CSS is MPL-2.0. The binary is not redistributed in this package; the README links its source.

### Version pinning and SHA-256 checks

`LightningCssRelease.cs` holds one Lightning CSS version (1.33.0) and, for each of the ten builds, two SHA-256 hashes:

1. of the npm tarball, checked after the download and before anything is unpacked;
2. of the binary inside it, checked before it is written into the cache, and again before **every** run, so a file
   changed in the cache is never executed (NWCS104 says to delete it).

The hashes are not read from the registry (its `integrity` field could change with the file); they are written into
the source and reviewed with it. The version can't be changed by a property, because there would be no hash for it.
A newer Lightning CSS for one app is `NetWasmUIContribStylesLightningCss`. Downloads are written under a temporary
name and moved into place, so parallel builds never see half a binary.

**Updating Lightning CSS** is a commit that changes `Version` and the 20 hashes together:

```sh
v=1.34.0
for p in win32-x64-msvc win32-arm64-msvc linux-x64-gnu linux-x64-musl linux-arm64-gnu linux-arm64-musl \
         linux-arm-gnueabihf darwin-x64 darwin-arm64 freebsd-x64; do
  n=lightningcss-cli-$p; mkdir -p x/$p
  curl -fsSL -o $n.tgz https://registry.npmjs.org/$n/-/$n-$v.tgz && tar -xzf $n.tgz -C x/$p
  echo "$p $(sha256sum $n.tgz | cut -c1-64) $(sha256sum x/$p/package/lightningcss* | cut -c1-64)"
done
```

CI then runs the unit tests on Linux, Windows and macOS, each downloading and checking its own build.

### The extension point in the main package

`build/NwUi.Contrib.Styles.targets` has one generic hook, `NetWasmUIContribStylesPostBundleTargets`, and two
public file properties:

- `NetWasmUIContribStylesBundleFile`: what `BundleStyles` writes;
- `NetWasmUIContribStylesFile`: the served stylesheet, the `NwUiAsset`.

With no post-bundle target, the two are the same file (`obj/nwui-styles/<config>/<tfm>/<AssemblyName>.styles.css`,
as before) and the hook adds nothing: the build and its output are byte for byte the same as without it (checked by
publishing `samples/StylesSample` before and after the change and comparing the folders).

This package adds its target to the property in its `.props`. NuGet imports every package's `.props` before any
package's `.targets`, so the main package's targets see it whatever the import order of the two `.targets` files.
`BundleStyles` then writes `obj/nwui-styles/<config>/<tfm>/bundle/<AssemblyName>.styles.css`, and
`NetWasmUIContribStylesBundle` runs the post-bundle targets after `BundleStyles` and before `CoreCompile` and NwUi's
`GetNwUiAssets`. The served stylesheet keeps its path, so the `NwUiAsset` item (declared before any target runs) and
the short served path are unchanged. In a project with `<style>` blocks and no side stylesheet, the step runs once
the bundle has rules; without any styles it doesn't run, and nothing is downloaded.

The hook is not specific to Lightning CSS: any package can add a step the same way. If this package is used with an
older main package (no `NetWasmUIContribStylesBundleFile`), the build stops with NWCS106 rather than serving
unprocessed CSS silently.

### Browsers

`NetWasmUIContribStylesBrowsers` is a [browserslist](https://browsersl.ist) query, passed to Lightning CSS's
`--targets`. The default is the browsers NwUi itself runs in, from NwUi.Browser's README (Wasm exception handling
with `exnref`):

```
chrome >= 137, edge >= 137, firefox >= 131, safari >= 18.4, ios_saf >= 18.4
```

A browser that can't run the app gains nothing from CSS lowered for it, so browserslist's own `defaults` (which
includes older browsers) would only add bytes. **All of these browsers already support native nesting, `oklch()`
and media query ranges**, so with the default, Lightning CSS keeps them as written (a `color-mix()` of literal
colours is still computed, as it is shorter). It still adds the
prefixes these browsers need (Safari's `-webkit-user-select`, for example), will lower syntax newer than them as
CSS moves on, and minifies. Nesting and colours are lowered when an app lists older browsers, for example for a page
whose server-rendered or no-script content must look right before or without the Wasm app;
`samples/StylesTargetsSample` does this with `chrome 100, firefox 100, safari 15`.

### Minifying

`NetWasmUIContribStylesMinify`, `true` in Release and `false` otherwise. Unminified output is still Lightning CSS's
formatting (one declaration per line), so Debug is readable.

### Source maps in Debug: not in this version

Lightning CSS can write a map from its output to its input, but its input is the generated bundle, not the side
stylesheets: the main package doesn't write a map, and its output is reformatted. A map would therefore lead from the
served stylesheet to `obj/.../bundle/App.styles.css`, which isn't where anyone edits. It would also need a second
served asset and its own short path. Not cheap for what it gives; Debug output is unminified instead. Worth doing
when the main package writes a map from the side stylesheets, and passes it on (`--input-source-map`).

### Errors

Lightning CSS runs on CSS the main package has already parsed, so a stylesheet error from it is rare (a selector or
at-rule it reads more strictly, such as `:nth-child(foo)`). Its command line reports an error by panicking with the
error's Rust debug form, for example
`Error { kind: UnexpectedToken(Ident("foo")), loc: Some(ErrorLocation { filename: "…", line: 3, column: 17 }) }`
(lines counted from 0), or `BrowserNotFound("nonsense")` / `UnknownBrowserVersion("chrome", "9999")` / `Nom(" or")` for
a bad query. The task reads that and reports a diagnostic in the main package's style, with codes from NWCS101 up so
they never clash with the main package's (NWCS001 to NWCS012). Should a later Lightning CSS print errors differently,
they still fail the build, as NWCS105 with the text as printed.

| Code | | Reported on |
|---|---|---|
| NWCS101 | Lightning CSS rejected the stylesheet. Its line in the bundle is mapped back to the side stylesheet through the `/* Card.nwui.css */` line the bundler writes before each one; the message quotes the bundled line and its place in the bundle. | the side stylesheet |
| NWCS102 | The browsers query can't be read. | the project file |
| NWCS103 | No Lightning CSS build for this OS and CPU, or `NetWasmUIContribStylesLightningCss` doesn't exist. | the project file |
| NWCS104 | The download failed, or the tarball or binary is not the pinned one. | the project file |
| NWCS105 | Lightning CSS failed otherwise (crashed, timed out, couldn't start). | the project file |
| NWCS106 | The main package is too old for this one. | the project file |

On an error the served stylesheet is not written, so a failed build never leaves unlowered CSS behind as if it were
lowered.

### Incremental builds

The step is an MSBuild target with inputs and outputs. Its inputs are the bundle, this package's `.targets` and task,
and a settings file (`bundle/lightningcss.settings`: the query, minify, the binary setting), which is written only when
a setting changes. Its output is the served stylesheet. So:

- nothing changed: the target is skipped, Lightning CSS doesn't start;
- a side stylesheet changed: the main package rewrites the bundle only if its content changed, and only then does
  Lightning CSS run;
- a setting changed (for example `-p:NetWasmUIContribStylesBrowsers=...` or Debug to Release): it runs again.

The served stylesheet is written only when its content changes (and touched otherwise, so the target stays up to
date). A design-time build doesn't run it.

## Use

```xml
<PackageReference Include="NwUi.Contrib.Styles.Targets" Version="0.1.1" PrivateAssets="all" />
```

It brings `NwUi.Contrib.Styles` with it (same version). Settings:

| Property | Default | |
|---|---|---|
| `NetWasmUIContribStylesBrowsers` | NwUi's browsers (above) | A browserslist query. |
| `NetWasmUIContribStylesMinify` | `true` in Release | |
| `NetWasmUIContribStylesBrowserTargets` | `true` | `false` serves the stylesheet as bundled. |
| `NetWasmUIContribStylesLightningCss` | | A `lightningcss` binary of your own (not checked). |
| `NetWasmUIContribStylesLightningCssRegistry` | `https://registry.npmjs.org/` | An npm registry mirror. |
| `NetWasmUIContribStylesLightningCssCache` | this package's folder | Where the download is cached. |

## In this repository

- `src/NetWasm.UI.Contrib.Styles.Targets`: the `LightningCss` task (download, checks, run, errors) and its build
  props and targets.
- `tests/NetWasm.UI.Contrib.Styles.Targets.Tests`: unit tests, and tests that run the real, pinned Lightning CSS on
  bundles (nesting, colours, prefixes, minifying, errors).
- `samples/StylesTargetsSample`: the examples, with a component (`Demos/Card.nwui.css`) that uses nesting, `oklch()`,
  `color-mix()`, a media query range and `user-select`, built for `chrome 100, firefox 100, safari 15`. Its page shows
  the written stylesheet next to the served, lowered one.
- `tests/e2e/targets-e2e.mjs`: checks the served stylesheet was lowered and renders as written in Chromium, Firefox
  and WebKit.

```powershell
dotnet test tests/NetWasm.UI.Contrib.Styles.Targets.Tests
dotnet publish samples/StylesTargetsSample -c Release
node tests/e2e/targets-e2e.mjs <path to playwright package> samples/StylesTargetsSample/bin/Release/net10.0-netwasm/publish
```
