# Changelog

All notable changes to `NwUi.Contrib.Styles`, `NwUi.Contrib.Styles.Sass` and `NwUi.Contrib.Styles.Targets`, which are
released together with the same version. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and versions follow [SemVer](https://semver.org/); before 1.0, a minor version may break the API.

## [Unreleased]

No changes to the packages' code or build files.

- Tested on NwUi and NwUi.Browser 0.24.0 (with NetWasm.Sdk 0.18.1), as well as 0.22.0, which the packages are still built
  against, and 0.20.0, the oldest supported version. A new CI job publishes the examples and an app with only `<style>`
  blocks from the packed packages on 0.24.0, and runs their browser tests.
- The examples build without the warning NWSDK118 (obsolete `NetWasmTypeNames` value) on NetWasm.Sdk 0.18.

## [0.1.1] - 2026-12-22

### Fixed

- On NwUi 0.22.0, the stylesheet of a project with `<style>` blocks and no side stylesheet is linked and served. 0.1.0
  bundled it, but added it to the project's assets through a hook name that the released NwUi doesn't have.
- With `NwUi.Contrib.Styles.Targets`, such a project's stylesheet is lowered too. The Lightning CSS step ran only in
  projects with side stylesheets, so the served file was never written.

### Changed

- Built and tested against NwUi and NwUi.Browser 0.22.0 and NetWasm.Sdk 0.17.0. NwUi 0.20 and 0.21 still work, without
  `<style>` blocks, and CI now tests 0.20.0 in a job of its own.
- On NwUi 0.22.0 or later, the stylesheet's served path comes from NwUi's own `AssetPath`. The package changes an item
  of NwUi's private target only on NwUi 0.20 and 0.21, which don't have `AssetPath`. The path is the same as before.
- The packages' copyright says that they are MIT-licensed.
- The README, which nuget.org shows for `NwUi.Contrib.Styles`, no longer says that the package isn't published.

## [0.1.0] - 2026-12-11

First release, as three NuGet packages. Built and tested against NwUi and NwUi.Browser 0.20.0.

`NwUi.Contrib.Styles`, a build-time package with no native tools and no runtime code:

- Side stylesheets: `Card.nwui.css` or `Card.nwui.scss` next to `Card.nwui`. Classes are renamed for that component, and
  the new names are generated as C# constants (`CardCss.Title`). `:global()` keeps part of a selector as written.
- One stylesheet per project, `<AssemblyName>.styles.css`, served at `_content/<PackageId>/` and linked from
  `index.html` when the app is published; a component library packs its own.
- A built-in SCSS subset: variables, nesting with `&-suffix`, mixins with `@content`, `@use` and `@import` of partials,
  `mix()` and `rgba()`.
- `<style scoped>`, `<style module>` and `<style>` blocks in `.nwui` files, for an NwUi with template hooks (none was
  released at the time).
- Side files and SCSS partials are listed for NwUi's dev servers (`NwUiAssetSource`), so an NwUi that reads the list
  swaps the stylesheet without a reload.
- Errors and warnings NWCS001 to NWCS012, at the line and column in the side file or the template.

`NwUi.Contrib.Styles.Sass`, opt-in full Sass:

- `.nwui.scss` files compiled by Dart Sass, downloaded once at build time and checked against a pinned SHA-256, or by an
  installed Sass. Errors and warnings NWCS201 to NWCS206. See [docs/sass.md](docs/sass.md).

`NwUi.Contrib.Styles.Targets`, opt-in browser targets:

- The stylesheet lowered by Lightning CSS for the browsers in `NetWasmUIContribStylesBrowsers`, with vendor prefixes, and
  minified in Release. The binary is downloaded on first use and checked against a pinned SHA-256. Errors NWCS101 to
  NWCS106. See [docs/browser-targets.md](docs/browser-targets.md).

Also: an [examples site](https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/), and docs for AI coding agents (a
skill, `llms.txt` and [docs/ai-assistants.md](docs/ai-assistants.md)).

[Unreleased]: https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/compare/v0.1.1...HEAD
[0.1.1]: https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/releases/tag/v0.1.0
