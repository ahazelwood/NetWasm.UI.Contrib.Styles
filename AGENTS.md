# Instructions for coding agents

Read this before changing anything in this repository. It applies to people too; it is written for automated
coding assistants because they read it first.

NwUi.Contrib.Styles scopes component stylesheets for NetWasm.UI at build time: it parses CSS and an SCSS subset,
renames classes, writes C# constants and one stylesheet, and hooks into NwUi's build. Its two sister packages
compile full Sass with Dart Sass (`.Sass`) and lower the stylesheet for older browsers with Lightning CSS
(`.Targets`). A bug here usually shows up as a component that silently loses its styles, so every change comes with
tests, and coverage never goes down.

## Every change: tests and coverage

A pull request is ready only when all of these hold:

1. **New or changed behavior has tests that fail without the change.** Write the test first, or check that it
   fails when you revert the change. A test that passes either way covers nothing.
2. **Coverage stays at or above `coverage.json`.** CI fails below it (the `coverage` job runs every test, Dart Sass
   and Lightning CSS included, and `tools/coverage.mjs`). If coverage goes up, raise the minimum in the same pull
   request. Lower it only with a reason in the pull request description, never to make CI pass. Give the table from
   `tools/coverage.mjs` before and after in the pull request.
3. **Covered means checked, not just run.** Each test asserts the result: the CSS that was written, the class name
   it got, the generated C#, the diagnostic's code, message and position. A line that runs without an assertion
   about its effect doesn't count, even though the report says it is covered.
4. **Code a coverage tool can't see is tested where it runs.** Coverage only sees C#. Build files
   (`build/*.props`, `build/*.targets`) are tested by building something: a sample with a browser test, or a CI step
   (such as the dev-server asset sources check). The served stylesheet and the computed styles are tested in the
   Playwright scripts in `tests/e2e`, in Chromium, Firefox and WebKit. Say in the pull request which checks cover
   the change.
5. **Don't exclude code from coverage** (`[ExcludeFromCodeCoverage]`, ignore comments) to reach a number. Put
   downloads, processes and platform checks behind small seams and test the logic with fakes, as `DartSass` and
   `LightningCssInstaller` do. If something truly can't be tested, say why in the pull request.

### What to test, by kind of change

- **The CSS parser, scoping or class renaming** (`Css.cs`, `CssScoper.cs`, `CssClassNames.cs`). Input CSS and the
  exact output. Include comments, strings and escapes, at-rules (`@media`, `@supports`, `@layer`, `@container`,
  `@keyframes` names), `:is()`/`:where()`/`:not()`, attribute selectors, native nesting, and classes that must not
  be renamed.
- **The SCSS subset** (`Scss.cs`). The CSS each feature produces, and for each unsupported construct the `NWCS…`
  error with its position. If Dart Sass gives a different result for the same input, say so in `docs/` or fix it.
- **Diagnostics.** For each new `NWCS…` code: a test that reports it (code, message, file, line and column) and one
  that doesn't, and its row in the README's diagnostics table.
- **Generated C#** (`StyleBundler.cs`). The constants' names, namespaces and collisions, C# keywords as names, and
  that the output compiles.
- **Build files.** A change that adds, renames or moves an output needs a sample that builds with it and its browser
  test, on Windows and Linux (CI runs both). Check incremental builds (`Inputs`/`Outputs`): a second build does
  nothing, and an edit to each input rebuilds. Keep both served paths working (CI's `nwui-oldest` job checks the
  short path and the fallback on NwUi without hooks). An app without side stylesheets must build exactly as before.
- **The Sass and Targets packages.** Unit tests with a fake executable for the command lines, errors and
  downloads (checksums, archives, platforms). The tests in `Category=DartSass` and `LightningCssTests` run the real
  tools; CI runs them on Windows, Linux and macOS.
- **Anything users see in the API or the docs** (a setting, a diagnostic, a side-file rule, an SCSS feature). Update
  the docs for coding agents in the same pull request: `skills/nwui-contrib-styles/SKILL.md` (the tables and the
  rules), `llms.txt`, and the `AGENTS.md` lines in `docs/ai-assistants.md`. Their code must match what the package
  really accepts: build it in a sample first.
- **The samples and the browser tests** (`samples/`, `tests/e2e`). Each page or demo has checks in its E2E script,
  in three engines. Keep each demo file small and idiomatic: readers copy it. A new page is also a route in the CI
  `pages` job (`tools/pages.mjs`); `tests/e2e/pages-e2e.mjs` fails if one is missing.

## Running the checks

```sh
for t in tests/*.Tests; do dotnet test "$t" -c Release --collect:"XPlat Code Coverage" --results-directory artifacts/coverage; done
node tools/coverage.mjs artifacts/coverage
dotnet publish samples/StylesSample -c Release
node tests/e2e/styles-e2e.mjs <path to the playwright package> samples/StylesSample/bin/Release/net10.0-netwasm/publish
```

Without the tests that download and run Dart Sass and Lightning CSS (`--filter "Category!=DartSass"`,
`--filter "FullyQualifiedName!~LightningCssTests"`), the Sass and Targets packages read lower than the minimums;
compare like with like, or run everything as CI does. The CI workflow (`.github/workflows/ci.yml`) has the steps for
the other samples and the packed packages.

## Other rules

- The main package is build-time only and has no native tools: anything that needs one goes in a sister package.
- Without side stylesheets in a project, nothing changes: no asset, no generated code, the same build output.
- Package IDs are `NwUi.Contrib.Styles*`; assemblies, namespaces (`NetWasm.UI.Contrib`) and MSBuild names
  (`NetWasmUIContribStyles*`) keep the NetWasm.UI name. Build files are named after the package ID.
- No new build warnings.
