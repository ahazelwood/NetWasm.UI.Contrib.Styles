# Contributing

## Checks for every change

A change is ready when all of these hold. Say in the pull request how each was checked.

1. **Tests for the behaviour.** New or changed behaviour has tests in the package's test project: the normal
   case, the edge cases, and every error path (each `NWCS…` diagnostic it can raise, with its message and location).
2. **Code coverage** (below): no package falls below its floor, the files you touched are well covered, and the
   pull request gives the coverage of the touched packages before and after.
3. **The suite passes** on Windows and Linux: `dotnet test` for the three test projects. The Dart Sass and
   Lightning CSS tests download and run those tools; CI runs them on every push.
4. **The samples pass in the browsers** (Chromium, Firefox, WebKit) when the change can affect the output:
   `tests/e2e/*.mjs` (see the comments at the top of each).
5. **No new build warnings.**
6. **Docs:** README (settings, diagnostics table), `docs/`, and the comments in the `build/*.targets` files say what
   the change does.

## Code coverage

Each test project collects coverage with the XPlat Code Coverage collector (`coverlet.collector`), and
`tools/coverage.py` merges the reports into line and branch coverage per package, with the least covered files:

```sh
for t in tests/*.Tests; do dotnet test "$t" -c Release --collect:"XPlat Code Coverage" --results-directory TestResults/coverage; done
python tools/coverage.py TestResults/coverage --floor tools/coverage-floor.json
```

CI's `coverage` job does the same with every test and fails when a package is below its floor in
`tools/coverage-floor.json`. Locally, without the tests that download Dart Sass and Lightning CSS
(`--filter "Category!=DartSass"`, `--filter "FullyQualifiedName!~LightningCssTests"`), the Sass and Targets packages
read lower than in CI; compare like with like.

What a change should show:

- **New code is covered, lines and branches.** Aim for 90% or more of the lines you add or change, and a test for
  each branch you add: both sides of a condition, every `case`, every early return and every exception.
- **Coverage doesn't go down.** A package's floor is about one point below its last full run. When a change raises
  coverage, raise the floor in the same change. Never lower a floor to make a change pass; add the tests instead.
- **Tests check behaviour, not just execution.** Assert on the output (the CSS, the class names, the generated C#,
  the diagnostic code, message and position). A test that runs code without checking its result raises the number
  and proves nothing.
- **Hard-to-test code gets a seam, not an exclusion.** Downloads, processes and platform checks sit behind small
  functions whose logic is tested with fakes (as `DartSass` and `LightningCssInstaller` are). Exclude code from
  coverage only with `[ExcludeFromCodeCoverage(Justification = "…")]` and a reason that holds up.
- **Build files aren't measured.** Coverage only sees C#. A change to `build/*.props` or `*.targets` needs a check
  that runs MSBuild: a sample, a browser test, or a CI step (such as the one that checks the dev-server asset
  sources).

In the pull request, give the package table from `tools/coverage.py` before and after, and name any touched file
that is still below 80% lines with the reason.
