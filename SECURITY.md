# Security policy

These packages run during your build: they read your project's stylesheets and write CSS into its output. Two of them
also download and run a tool: Dart Sass (`NwUi.Contrib.Styles.Sass`) and Lightning CSS (`NwUi.Contrib.Styles.Targets`).

## Reporting a vulnerability

Please **don't open a public issue**. Report it privately through GitHub:
[Security → Report a vulnerability](https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles/security/advisories/new).

Useful to include: the package and its version, the NwUi version, the operating system, the stylesheet or project
setting that shows it, and what was run or written.

You'll get an answer within a week. Fixes are released as a patch version with a GitHub security advisory.

## Scope

- A downloaded Dart Sass or Lightning CSS being used although its SHA-256 isn't the one pinned in the package, or a file
  from the download being unpacked outside its own folder.
- A stylesheet making any of the packages run a command, or write a file outside the project's build output.

Out of scope: what your own stylesheets do on the page, an executable you point the build at yourself
(`NetWasmUIContribStylesSassExecutable`, `NetWasmUIContribStylesLightningCss`), and vulnerabilities in Dart Sass or Lightning CSS themselves (report those to
their projects; a release here that uses a fixed version is welcome as an ordinary issue).

## Supported versions

The latest released version.
