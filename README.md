# NetWasm.UI.Contrib.Styles

Scoped component styles for [NetWasm.UI](https://github.com/matengo/NetWasm.UI). A community package, not part of
NetWasm.UI: it works with the released `NwUi` packages and needs no change to them.

> **Status: early releases, [on nuget.org](https://www.nuget.org/packages/NwUi.Contrib.Styles).** It comes from the
> design discussed in [matengo/NetWasm.UI#120](https://github.com/matengo/NetWasm.UI/issues/120). Names and behaviour
> may change before 1.0; [CHANGELOG.md](https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/blob/main/CHANGELOG.md)
> lists what changed.

Put a stylesheet next to a component. Its classes are renamed so they only match that component, and the new
names are generated as C# constants for the component to use:

```css
/* Card.nwui.css */
.card { border: 1px solid #ddd; border-radius: 8px; }
.title { margin: 0; }
.card .label { color: #b00020; }
```

```html
<!-- Card.nwui -->
<article class="@CardCss.Card">
    <h2 class="@CardCss.Title">@Title</h2>
    <p class="@CardCss.Label">@Text</p>
</article>
```

`.title` becomes `.title-k3x9a0qe` (8 characters from a hash of the assembly name and the component's path), and
`CardCss.Title` holds `"title-k3x9a0qe"`. Another component's `.title` gets another name, so the two never match each
other's elements, a parent's rules don't reach into its children, and page styles that use plain `.title` aren't
affected.

```xml
<PackageReference Include="NwUi.Contrib.Styles" Version="0.1.1" PrivateAssets="all" />
```

**Examples: [the live examples site](https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/)**, one page per feature with its files
(source in [`samples/`](https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/tree/main/samples)), for this package, [full Sass](https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/sass/) and
[browser targets](https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/targets/).

**Documentation.** This README is the guide to the main package; the two opt-in packages and coding agents have their
own pages:

| Topic | Where |
|---|---|
| How it works: side stylesheets, the constants, what is renamed, nesting, CSP | [How it works](#how-it-works) |
| The dev server and hot reload | [With NwUi's dev server](#with-nwuis-dev-server) |
| `<style scoped>`, `<style module>` and `<style>` inside a `.nwui` file (needs NwUi 0.22.0 or later) | [`<style>` blocks in a `.nwui` file](#style-blocks-in-a-nwui-file) |
| What the built-in SCSS supports | [Built-in SCSS subset](#built-in-scss-subset) |
| Full Sass (Dart Sass): `NwUi.Contrib.Styles.Sass` | [docs/sass.md](https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/blob/main/docs/sass.md) |
| Lowering for older browsers (Lightning CSS): `NwUi.Contrib.Styles.Targets` | [docs/browser-targets.md](https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/blob/main/docs/browser-targets.md) |
| MSBuild properties | [Settings](#settings) |
| Errors and warnings, NWCS001 to NWCS012 | [Diagnostics](#diagnostics) |
| What works with which NwUi version | [NwUi versions](#nwui-versions) |
| AI coding agents: a skill, `llms.txt`, lines for `AGENTS.md` | [docs/ai-assistants.md](https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/blob/main/docs/ai-assistants.md) |
| What changed in each version | [CHANGELOG.md](https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/blob/main/CHANGELOG.md) |
| Contributing: the checks every change needs | [AGENTS.md](https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/blob/main/AGENTS.md) |

The package ID is `NwUi.Contrib.Styles`, like NetWasm.UI's own `NwUi` packages: the `NetWasm.` prefix on nuget.org
belongs to the NetWasm toolchain. The repository, assemblies, namespace (`NetWasm.UI.Contrib`) and MSBuild property
names keep the NetWasm.UI name.

It is a build-time package: it adds no runtime code. A component library references it the same way; the library's
consumers don't need it, they get the library's compiled stylesheet.

Each `class="@CardCss.Title"` is a dynamic attribute in the template, which has a small Wasm cost. On the sample, the
first one added about 200 bytes (Brotli) and each further one about 40 bytes, against literal class names.
[`<style scoped>`](#style-blocks-in-a-nwui-file) (NwUi 0.22.0 or later) keeps literal class names, so it doesn't have
that cost.

Built and tested against `NwUi` 0.22.0 and `NetWasm.Sdk` 0.17.0, and tested on `NwUi` 0.24.0 with `NetWasm.Sdk` 0.18.1.
The oldest supported version is `NwUi` 0.20.0, without `<style>` blocks (see [NwUi versions](#nwui-versions)); CI tests
all three, and the newest `NwUi` and `NetWasm.Sdk` on nuget.org every week.

**Using an AI coding agent?** Give it [llms-full.txt](https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/llms-full.txt) (all the docs in one file) or the
[agent skill](https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/tree/main/skills/nwui-contrib-styles), and see
[AI coding assistants](https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/blob/main/docs/ai-assistants.md) for lines to add to your project's `AGENTS.md`.

## How it works

- **Side stylesheets.** `Card.nwui.css`, or `Card.nwui.scss` for the built-in SCSS subset, next to `Card.nwui`. A
  side stylesheet without a component next to it is a warning (NWCS008).
- **One stylesheet per project**, `<AssemblyName>.styles.css`, added to the project's `NwUiAsset` items. NwUi serves it
  at `_content/<PackageId>/<AssemblyName>.styles.css` and packs it with libraries, and `NwUi.Browser` links it from
  `index.html` when the app is published: libraries first, then the app's, then the page's own stylesheets.
- **Constants.** `CardCss` is an `internal static partial class` in `Card`'s namespace (its `@namespace`, else the
  root namespace and folders), with one `const string` per class: `card-title` becomes `CardTitle`, `is_open`
  `IsOpen`. Two classes that would get the same name are an error (NWCS011).
- **Every rule must name one of the component's classes.** `h2 { }` would style every `h2` on the page, so it is an
  error (NWCS009); write `.card h2 { }`. For a page-wide rule on purpose, wrap it in `:global()`:
  `:global(body.dark) .card { }` renames only `.card`.
- **Not renamed:** element names, ids, attribute selectors (`[class~="x"]`), keyframe names, custom properties, and
  anything inside `:global()`.
- **Nesting** (native CSS nesting, kept as is) and `@media`, `@supports`, `@container`, `@layer` and `@scope` blocks are
  renamed too. `@keyframes`, `@font-face` and the like pass through. `@import`, `@charset` and `@namespace` are errors
  (NWCS002): link such a stylesheet as an `NwUiAsset` instead.
- **Content Security Policy:** an external stylesheet, so `style-src 'self'` covers it; no inline styles.
- **Managed code only:** an MSBuild task (`netstandard2.0`, runs in `dotnet build` and Visual Studio). No Node, Sass or
  other native tools.

### With NwUi's dev server

The package lists its side files and SCSS partials (`_tokens.scss`, also in `NetWasmUIContribStylesScssLoadPaths`;
`.sass` partials with the Sass package) as `NwUiAssetSource` items. With an NwUi whose dev servers read them
(`nwui-dev`, `UseNetWasmUIDevServer`), an edit to one of them rebuilds only the stylesheet and swaps it in the open
page, without a reload. An edit that adds or removes a class changes the generated constants, so the app is rebuilt
and reloaded as usual. An NwUi without that ignores the items.

## `<style>` blocks in a `.nwui` file

With NwUi 0.22.0 or later, whose template compiler has
[hooks for packages](https://github.com/matengo/NetWasm.UI/blob/main/docs/templates.md#hooks-for-packages), a
component's styles can also sit in the `.nwui` file, beside its root element, as in a Vue single-file component:

```html
<article class="card">
    <h3 class="title">@Title</h3>
    <Badge Text="new" />
</article>

<style scoped>
.card { padding: 1rem; border-radius: 12px; }
.title { margin: 0; }
h3 { letter-spacing: .02em; }
.card :deep(.badge) { margin-left: auto; }
</style>
```

| Block | What it does |
|---|---|
| `<style scoped>` | Matches the component's own elements only. Every element of the template gets the component's scope attribute (`nw-` and 8 characters) and every rule gets `[nw-…]` on its last compound, so the markup keeps its plain class names and element selectors such as `h3` are fine. Child components don't get the attribute: `:deep(x)` reaches into them, and `:global(x)` leaves a compound as written. |
| `<style module>` | Like a side stylesheet: classes renamed, with `CardCss` constants for the template (`class="@CardCss.Title"`). A module block and a side stylesheet of the same component share one `CardCss`. |
| `<style>` | Page-wide, written as it is (as in Vue). |

`lang="scss"` uses the built-in SCSS subset (below) in any of them, also with the Sass package, which compiles
side files only. A component can have several blocks; they go into the project's stylesheet in order, after its side
stylesheets. Errors point at the line in the `.nwui` file, and an attribute other than `scoped`, `module` or
`lang` is an error (NWCS012). A `<style>` element inside the markup is an ordinary element, left as it is.

Nothing to set up: the package turns the hooks on when the project's NwUi has them (`NetWasmUIHooksVersion`). With
NwUi 0.20 or 0.21, a `<style>` beside the root element is NwUi's own template error (NWUI002), and side stylesheets
work as before. A style edit in a `.nwui` file rebuilds the component, so the dev server reloads the page.

## Built-in SCSS subset

`.nwui.scss` files are compiled before the classes are renamed. What it supports follows Sass; what it doesn't is an
error that names the feature (NWCS004), so nothing is silently different.

- `//` comments, `$variables` (with `!default`, `!global` and block scope) and `#{…}` interpolation.
- Nesting, flattened as Sass does, including `&-suffix` and `&.class`.
- `@mixin` / `@include` with parameters, defaults, named arguments and `@content`.
- `@use "partial"` (with `as name` or `as *`) and `@import "partial"` for `_partial.scss` files next to the component or
  in `NetWasmUIContribStylesScssLoadPaths`.
- `mix()` and `rgba($color, $alpha)`: computed for literal colours, otherwise written as `color-mix()` /
  `rgb(from …)`.

Not supported: `@if`, `@each`, `@for`, `@while`, `@function`, `@extend` and placeholders, maps, arithmetic outside
`calc()` (NWCS005), `sass:` modules and Sass-only functions such as `darken()`. For these, use the Sass package (below).

## Full Sass: NwUi.Contrib.Styles.Sass

For everything Sass can do, reference the opt-in sister package instead. `.nwui.scss` files are then compiled by
[Dart Sass](https://sass-lang.com/dart-sass), then scoped exactly as above:

```xml
<PackageReference Include="NwUi.Contrib.Styles.Sass" Version="0.1.1" PrivateAssets="all" />
```

It brings this package with it. Dart Sass's standalone build for the machine (about 4.5 MB, no Node) is downloaded at
the first build, checked against a pinned SHA-256, and kept in the NuGet packages folder; an installed Sass can be used
instead. Sass errors and warnings are NWCS201 to NWCS206, at the file, line and column Sass gives. Design, settings and
diagnostics: [docs/sass.md](docs/sass.md). Without it, this package has no native tools and downloads nothing.

## Settings

| Property | Default | |
|---|---|---|
| `NetWasmUIContribStyles` | `true` | `false` turns the package off. |
| `NetWasmUIContribStylesScssLoadPaths` | | Folders for SCSS `@use` and `@import`, separated by `;`. |

## Diagnostics

| Code | |
|---|---|
| NWCS001 | CSS or SCSS syntax error |
| NWCS002 | `@import`, `@charset` or `@namespace` in component styles |
| NWCS003 | `&-suffix` in plain CSS (use `.nwui.scss`) |
| NWCS004 | An SCSS feature the built-in compiler doesn't support |
| NWCS005 | SCSS arithmetic outside `calc()` |
| NWCS006 | Undefined variable, mixin or module |
| NWCS007 | A partial that can't be found |
| NWCS008 | (warning) A side stylesheet with no component next to it |
| NWCS009 | A rule that names none of the component's classes |
| NWCS010 | `:deep()` in a side stylesheet or `<style module>`; it works in `<style scoped>` |
| NWCS011 | Two classes that would get the same constant name |
| NWCS012 | A `<style>` block's attribute other than `scoped`, `module` or `lang="scss"`, or both `scoped` and `module` |

## Browser targets (opt-in)

The stylesheet is written as you write it: native nesting stays nested, `oklch()` stays `oklch()`. To lower modern
syntax for the browsers your app supports, add vendor prefixes and minify in Release, reference the companion package
[NwUi.Contrib.Styles.Targets](src/NetWasm.UI.Contrib.Styles.Targets/README.md) instead. It runs the bundled
stylesheet through [Lightning CSS](https://lightningcss.dev), downloaded on first use (no Node) and checked against a
pinned SHA-256:

```xml
<PackageReference Include="NwUi.Contrib.Styles.Targets" Version="0.1.1" PrivateAssets="all" />
<PropertyGroup>
  <NetWasmUIContribStylesBrowsers>chrome >= 100, firefox >= 100, safari >= 15</NetWasmUIContribStylesBrowsers>
</PropertyGroup>
```

This package stays managed-only; without the companion, nothing changes. The design (binary, pinning, the
post-bundle step it hooks into, errors NWCS101 to NWCS106, incremental builds) is in
[docs/browser-targets.md](docs/browser-targets.md).

## NwUi versions

NwUi 0.22.0 has hooks for packages that extend `.nwui` templates
([#120](https://github.com/matengo/NetWasm.UI/issues/120)). The package uses them when the project's NwUi has them
(`NetWasmUIHooksVersion`); there is nothing to set:

| | NwUi 0.22.0 or later | NwUi 0.20 and 0.21 |
|---|---|---|
| Side stylesheets (`Card.nwui.css`, `Card.nwui.scss`) | yes | yes |
| `<style>` blocks in a `.nwui` file | yes | no: NwUi's template error NWUI002 |
| The stylesheet's path, `_content/<PackageId>/<AssemblyName>.styles.css` | `AssetPath` on the `NwUiAsset` | the package changes an item of a private NwUi target |

Version 0.1.0 of this package doesn't link the stylesheet of a project with `<style>` blocks and no side stylesheet
on NwUi 0.22.0: use 0.1.1 or later there.

## Repository layout

- `src/NetWasm.UI.Contrib.Styles`: the package (the `BundleStyles` task, CSS parser, class renaming, SCSS subset, build
  props and targets).
- `tests/NetWasm.UI.Contrib.Styles.Tests`: unit tests.
- `samples/StylesSample`, `samples/SassSample`, `samples/StylesTargetsSample`: the examples, one app per package (the
  Sass and Targets packages change the whole app's build). Each page shows a live demo from the app's `Demos` folder
  next to its real files, in the shell of `samples/Shared`, laid out like NetWasm.UI's own site.
- `tests/e2e`: Playwright scripts that check every example page in Chromium, Firefox and WebKit: the computed styles,
  the files shown, the page titles, and the layout at 375px. `pages-e2e.mjs` checks the three apps as one site, the
  way GitHub Pages serves it.
- `src/NetWasm.UI.Contrib.Styles.Targets`, `tests/NetWasm.UI.Contrib.Styles.Targets.Tests`,
  `samples/StylesTargetsSample` and `tests/e2e/targets-e2e.mjs`: the browser targets package, its tests, examples and
  browser test (see [docs/browser-targets.md](docs/browser-targets.md)).
- `src/NetWasm.UI.Contrib.Styles.Sass`, `tests/NetWasm.UI.Contrib.Styles.Sass.Tests`, `samples/SassSample` and
  `tests/e2e/sass-e2e.mjs`: the Sass package, its tests (some download and run Dart Sass), and examples whose styles
  need full Sass.
- `tests/StyleBlocksApp` and `tests/e2e/blocks-e2e.mjs`: an app whose styles are all in `<style>` blocks, and its
  browser test.
- `tools/coverage.mjs`: the coverage check. `tools/pages.mjs` puts the three published apps together as one site for
  GitHub Pages (the main app at the root, `sass/`, `targets/`).
- `skills/nwui-contrib-styles` and `llms.txt`: the docs for AI coding agents (the examples site also publishes
  `llms-full.txt`). `AGENTS.md` is for agents working on this repository.

Every change comes with tests, and CI fails if coverage drops below the minimums in `coverage.json`
(`tools/coverage.mjs` checks the C# results). [AGENTS.md](AGENTS.md) says what each kind of change needs tested.

```powershell
dotnet test tests/NetWasm.UI.Contrib.Styles.Tests
dotnet publish samples/StylesSample -c Release
node tests/e2e/styles-e2e.mjs <path to playwright package> samples/StylesSample/bin/Release/net10.0-netwasm/publish
dotnet test tests/NetWasm.UI.Contrib.Styles.Sass.Tests
dotnet publish samples/SassSample -c Release
node tests/e2e/sass-e2e.mjs <path to playwright package> samples/SassSample/bin/Release/net10.0-netwasm/publish
```

## Releasing

`.github/workflows/release.yml` publishes the three packages to NuGet when a `v*` tag is pushed, after every CI check
passes on the tag, and creates a GitHub release with the packages attached. NuGet uses Trusted Publishing, so no API
key is stored: it needs a Trusted Publishing policy on nuget.org (owner `ahazelwood`, repository
`NetWasm.UI.Contrib.Styles`, workflow `release.yml`) whose scopes allow pushing new packages and new versions for
`NwUi.Contrib.Styles`, `NwUi.Contrib.Styles.Sass` and `NwUi.Contrib.Styles.Targets` (a glob such as
`NwUi.Contrib.Styles*`), and the repository variable `NUGET_USER` (your nuget.org profile name). A policy that matches
the workflow but whose scopes leave out a package ID lets the login step pass and fails the push with 403.

The release job then waits for approval, in the workflow's run on GitHub (Review deployments): the `release` environment
names who can give it (Settings > Environments > release). Nothing is published before that.

1. `VersionPrefix` in `Directory.Build.props` is the version being released (`0.2.0` for `v0.2.0` or
   `v0.2.0-preview.1`); the workflow refuses to publish otherwise. In [CHANGELOG.md](CHANGELOG.md), `[Unreleased]`
   becomes that version, with its date.
2. Tag the commit on `main` and push the tag: `git tag v0.1.0 && git push origin v0.1.0`.

The release also deploys the [examples site](https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/) (with
`llms.txt` and `llms-full.txt`) to GitHub Pages, from the site the CI `pages` job assembled and tested. Run the
"Examples site" workflow (`pages.yml`) to update it between releases. Both need Pages enabled with "GitHub Actions"
as the source (Settings > Pages), and the release needs the `github-pages` environment to allow deployments from `v*`
tags as well as `main` (Settings > Environments > github-pages > Deployment branches and tags).

## Security

Please report vulnerabilities privately; see [SECURITY.md](https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/blob/main/SECURITY.md).

## License

MIT
