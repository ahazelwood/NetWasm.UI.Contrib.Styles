---
name: nwui-contrib-styles
description: Style NetWasm.UI components with scoped CSS or SCSS side stylesheets (Card.nwui.css next to Card.nwui), using the NwUi.Contrib.Styles package and its opt-in sister packages NwUi.Contrib.Styles.Sass (full Sass) and NwUi.Contrib.Styles.Targets (lowering for older browsers). Use when a NetWasm.UI component needs its own styles, when a project references NwUi.Contrib.Styles*, when you see *.nwui.css or *.nwui.scss files or <style scoped> blocks in .nwui files, or when code uses generated constants such as CardCss.Title.
---

# NwUi.Contrib.Styles

NetWasm.UI has no component styles of its own: a class in a template is a page-wide class. This package adds
scoped styles at build time. Put a stylesheet next to a component; its classes are renamed for that component alone,
and the new names come back as C# constants for the template to use. No runtime code, no Node.

Full documentation: https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/llms-full.txt (one file), or
https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/blob/main/README.md. Live examples, each with its files:
https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/. For NetWasm.UI itself, see its skill
(`skills/netwasm-ui/SKILL.md` in matengo/NetWasm.UI) or https://matengo.github.io/NetWasm.UI/llms-full.txt.

## Setup

```xml
<!-- The app's or component library's project file. Needs NwUi and NwUi.Browser 0.20.0 or later. -->
<PackageReference Include="NwUi.Contrib.Styles" Version="0.1.0" PrivateAssets="all" />
```

The package ID is `NwUi.Contrib.Styles`; its MSBuild task lives in the namespace `NetWasm.UI.Contrib`, shared by all
Contrib packages. **There is nothing to import**: the constants are generated in each component's own namespace.
Nothing goes in `index.html` or `Program.cs`: NwUi.Browser links the stylesheet when the app is published, and the
dev server serves it.

```css
/* Card.nwui.css, next to Card.nwui */
.card { padding: 1rem; border: 1px solid #ddd; border-radius: 12px; }
.title { margin: 0; }
.card .label { color: #b00020; }
```

```razor
@* Card.nwui *@
<article class="@CardCss.Card">
    <h3 class="@CardCss.Title">@Title</h3>
    <p class="@CardCss.Label">@Text</p>
</article>
```

## What the package reads and writes

| Thing | What it is |
|---|---|
| `Card.nwui.css` | A side stylesheet for `Card.nwui`: plain CSS, native nesting kept as written. |
| `Card.nwui.scss` | The same in the built-in SCSS subset (variables, nesting with `&-suffix`, mixins, `@use` partials). |
| `_tokens.scss` | A partial for `@use "tokens"`, next to the component or in `NetWasmUIContribStylesScssLoadPaths`. |
| `CardCss.Title` | A `public const string` in `CardCss`, an `internal static partial class` in `Card`'s namespace: the renamed class (`title-k3x9a0qe`). `card-title` becomes `CardTitle`, `is_open` `IsOpen`. |
| `:global(sel)` | Kept as written: `:global(body.dark) .card` renames only `.card`. |
| `<AssemblyName>.styles.css` | One stylesheet per project, an `NwUiAsset`, served at `_content/<PackageId>/<AssemblyName>.styles.css` (an app's `PackageId` is its assembly name). |
| `NetWasmUIContribStyles` | `false` turns the package off. |
| `NetWasmUIContribStylesScssLoadPaths` | Folders for SCSS `@use`/`@import`, separated by `;`. |
| `<style scoped>` / `<style module>` / `<style>` | Blocks beside the template's root element, **only with an NwUi whose templates have hooks for packages** (`$(NetWasmUIHooksVersion)` is set; not in NwUi 0.20 or 0.21). `scoped`: plain class names in the markup, rules get the component's `[nw-…]` attribute, `:deep()` reaches children. `module`: like a side file, with `CardCss` constants. Plain: page-wide. `lang="scss"`: the built-in subset. |
| NWCS001 to NWCS012 | Build errors at the side file's (or the `.nwui` file's) line and column (README, Diagnostics). |

Sister packages, each a `PackageReference` instead of (it brings) the main one:

| Package | Adds | Settings |
|---|---|---|
| `NwUi.Contrib.Styles.Sass` | `.nwui.scss` compiled by Dart Sass (downloaded once, pinned): `@if`, `@each`, `@function`, maps, arithmetic, `@extend`, `sass:` modules. | `NetWasmUIContribStylesSass`, `...SassExecutable`, `...SassArguments`; errors NWCS201 to NWCS206 |
| `NwUi.Contrib.Styles.Targets` | The stylesheet lowered by Lightning CSS for a browserslist query: nesting flattened, colour fallbacks, prefixes, minified in Release. | `NetWasmUIContribStylesBrowsers`, `...Minify`; errors NWCS101 to NWCS106 |

## Rules agents get wrong

1. **Name the file `Card.nwui.css` (or `.nwui.scss`), next to `Card.nwui`.** `Card.css`, a `styles/` folder, or a
   different base name is not a side stylesheet; a side file without a component next to it is warning NWCS008.
2. **Use the constant, not the class name.** `class="title"` matches nothing, because `.title` was renamed. Write
   `class="@CardCss.Title"`. Mix static and conditional classes in one attribute:
   `class="@FaqCss.Item @(open.Value ? FaqCss.IsOpen : null)"`.
3. **Every rule names one of the component's classes.** `h2 { }` or `button:hover { }` alone would style the whole
   page, so it is error NWCS009. Write `.card h2 { }`. For a page-wide condition on purpose, wrap it in `:global()`:
   `:global([data-theme="light"]) .card { }`.
4. **A parent's rules don't reach into a child component.** `.card .label` in Card's stylesheet doesn't match the
   `.label` inside a `<Badge>` it renders. Style the child in its own side file, or give it a parameter
   (`Kind="warning"`) that picks one of its own classes. `:deep()` only works in a `<style scoped>` block
   (NWCS010 elsewhere).
5. **Don't link the stylesheet yourself. Write `<style>` blocks in a `.nwui` file only when the project's NwUi has
   template hooks.** NwUi.Browser adds the `<link>` when the app is published. Check the NwUi version first: with
   NwUi 0.20 or 0.21 a `<style>` beside the root element is template error NWUI002, so use a side file. With hooks,
   a plain `<style>` is page-wide (as in Vue): write `<style scoped>` for the component's own styles, and keep
   plain class names in its markup (no `CardCss` constants, they come from `<style module>` or side files).
6. **No `@import`, `@charset` or `@namespace` in a side file** (NWCS002). A global stylesheet goes in `index.html`
   or is added as an `NwUiAsset`.
7. **The built-in SCSS is a subset.** No `@if`, `@each`, `@for`, `@function`, maps, placeholders or `@extend`
   (NWCS004), no arithmetic outside `calc()` (NWCS005), no `darken()` or `sass:` modules. Use `rgba($color, .1)`
   or `mix()`, or reference `NwUi.Contrib.Styles.Sass` for full Sass. Don't install Node or `sass` for this.
8. **`&-suffix` needs SCSS.** In a `.nwui.css` file it is error NWCS003; native `&.is-open`, `&:hover` and
   `.parent &` are fine in plain CSS.
9. **Not renamed: element names, ids, attribute selectors, keyframe names, custom properties.** They are page-wide,
   so give keyframes and `--custom-properties` a component prefix (`@keyframes card-pulse`).
10. **Two classes that map to the same constant are an error** (NWCS011): `.is-open` and `.is_open` are both
    `IsOpen`. Rename one.
11. **A component library references the package too**, the same way. Its consumers don't: they get the library's
    compiled stylesheet. Keep `PrivateAssets="all"`, the package is build-time only.
12. **Interpolation in attribute text is code.** Template text such as `Text="@if and @each"` is parsed as C#;
    keep `@` out of literal attribute values.

## When styles don't apply

- Build with `dotnet build` and read NWCS warnings and errors first; they point at the side file's line.
- With `<style scoped>`: the element is the component's own (a child component's elements need `:deep()`), and the
  page's markup has the `nw-…` attribute on it. An attribute other than `scoped`, `module` or `lang` is NWCS012.
- The element uses `class="@CardCss.X"`, not `class="x"` (rule 2), and the rule names a class of that component
  (rule 3).
- The side file is named after the component and sits next to it (rule 1); `obj/nwui-styles/` holds the bundled
  `<AssemblyName>.styles.css` and the generated `<AssemblyName>.styles.g.cs`: check the class is there.
- In the browser, the page has one `<link rel="stylesheet">` ending in `<AssemblyName>.styles.css`. With NwUi
  0.20/0.21 it may be at a longer path under `_content/<PackageId>/obj/...`; both work.
- A page stylesheet with higher specificity can win: the package's stylesheet is linked before the page's own.
