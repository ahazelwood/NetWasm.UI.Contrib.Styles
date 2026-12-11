# NwUi.Contrib.Styles.Sass

An opt-in sister package. With it, `.nwui.scss` side files are compiled by [Dart Sass](https://sass-lang.com/dart-sass),
the reference Sass implementation, instead of the built-in SCSS subset. Everything Sass supports works: `@if`, `@each`,
`@for`, `@function`, maps, arithmetic, `@extend`, the `sass:` modules. The main package then renames the classes and
generates the constants exactly as it does for any other side stylesheet.

**Using an AI coding agent?** See [AI coding assistants](ai-assistants.md): an agent skill that covers this package
too, `llms.txt`, and lines for your project's `AGENTS.md`.

```xml
<PackageReference Include="NwUi.Contrib.Styles.Sass" Version="0.1.0" PrivateAssets="all" />
```

It brings `NwUi.Contrib.Styles` with it. Without this package nothing changes: the main package has no native
tools and never downloads anything.

## Design

### Getting Dart Sass onto the machine, without Node

Dart Sass publishes a standalone build for each OS and architecture on its
[GitHub releases](https://github.com/sass/dart-sass/releases): a small Dart runtime and the compiled Sass snapshot.
No Node and no npm.

- **Downloaded at build time, once per machine and Sass version.** Each archive is 4.2 to 4.8 MB (1.109.0: 4.5 MB for
  linux-x64, 4.8 MB for windows-x64, 4.3 MB for macos-arm64), about 11 MB unpacked. Shipping the twelve desktop
  archives inside the package would make it about 54 MB, for a 4.5 MB file each machine actually uses; so the package
  holds only a managed MSBuild task (`netstandard2.0`, like the main package's) and a table of archives.
- **Cache:** `<NuGet packages folder>/nwui.contrib.styles.sass/dart-sass/<Sass version>/<platform>/`, next to the
  package itself, so `dotnet nuget locals all --clear` removes it with the rest. The download goes to a temporary
  folder, is checked, unpacked, and moved into place in one step, so parallel builds of several projects can't see a
  half-written copy: the first to finish wins and the others use it.
- **Platforms:** windows-x64, windows-arm64, linux-x64, linux-arm64, linux-arm, linux-riscv64 (each also in its musl
  variant, chosen when `/lib/ld-musl-*` exists, as on Alpine), macos-x64, macos-arm64. Elsewhere the build stops with NWCS205, which
  says to set `NetWasmUIContribStylesSassExecutable`.
- **Offline, mirrors, or your own Sass.** `NetWasmUIContribStylesSassExecutable` uses a Sass that is already installed
  (the standalone `sass`, or npm's `sass`); nothing is downloaded. `NetWasmUIContribStylesSassDownloadUrl` points the
  download at a mirror of the releases; the checksums still apply. `NetWasmUIContribStylesSassCacheDirectory` moves the
  cache, for a read-only packages folder.
- **The main package and its CI stay free of native tools.** The main package doesn't know about Sass; it only gained
  the hand-over below. Its CI job is unchanged; Sass has its own jobs.

### Version pinning and integrity

- One Dart Sass version per package version (this one: **1.109.0**), in `build/NwUi.Contrib.Styles.Sass.targets`
  as one item per archive with its file name and **SHA-256**. The hashes were checked against the digests GitHub
  publishes for the release assets and against downloads of the archives.
- The archive is hashed before it is unpacked. A mismatch is NWCS204 and nothing is unpacked or kept. There is no way
  to turn the check off; to use another Sass version, install it and set `NetWasmUIContribStylesSassExecutable`.
- Unpacking is managed code (zip from the BCL, a small tar reader for `.tar.gz`), and rejects any entry that would land
  outside its folder. On Linux and macOS the executable bit is set with `chmod`, as the archive records it.
- Updating Sass means a new package version: the archive table and the version change together.

### How the main package hands a file over

The extension point is two names in `build/NwUi.Contrib.Styles.targets` and `BundleStyles`, both inert unless
something sets them:

- **`NetWasmUIContribStylesCompileDependsOn`** (property): targets that run before the bundle collects its inputs.
- **`CompiledCss`** (metadata on a `NetWasmUIContribStylesSideFile` item): the CSS compiled from that side file. The
  bundler reads that file as plain CSS in place of the side file. Everything else is unchanged: the side file is still
  what the comment in the bundle and the constants' summary name, and the compiled file is an input of the bundle step.

The main package's props also set `NetWasmUIContribStylesCompiledCss=true`, so the Sass package can tell an old main
package apart (NWCS206). Without `CompiledCss` the task reads the side file and uses the built-in subset as before; the
existing tests run unchanged.

The Sass package's targets add `_NetWasmUIContribStylesSass` to `NetWasmUIContribStylesCompileDependsOn`. It gives every
`.nwui.scss` side file `CompiledCss="obj/nwui-sass/<config>/<tfm>/<path>/Card.nwui.css"`, makes sure Dart Sass is there,
and compiles them all in one Sass process (`sass --style=expanded --no-source-map --no-charset --no-error-css a.scss:a.css …`; one
process because the Dart runtime takes a moment to start). `.nwui.css` files are left alone.

### Errors

Sass reports an error as `Error: <message>`, a snippet, and a stack trace whose first frame is
`path line:column  member`, and warnings the same way (`WARNING:` for `@warn`, `DEPRECATION WARNING [id]:`). The task
runs Sass with `--no-color --no-unicode`, reads that output, and logs:

| Code | |
|---|---|
| NWCS201 | A Sass error, at the file, line and column of the first frame (a partial's error is at the partial) |
| NWCS202 | (warning) A Sass warning: `@warn` or a deprecation, at its file, line and column |
| NWCS203 | Dart Sass couldn't be downloaded (the message has the URL and the settings to use instead) |
| NWCS204 | The download's SHA-256 doesn't match the pinned one |
| NWCS205 | No Dart Sass build for this OS and architecture |
| NWCS206 | The main package is missing or too old for the hand-over |

The codes are a range of their own (NWCS2xx), so the main package and the other contrib packages can add codes freely. A rule in the compiled CSS that
the main package rejects (NWCS009, a rule naming none of the component's classes, say) is reported at the compiled
file's line, with the side file named in the message. `@debug` output goes to the build log as a message.

### Load paths

`NetWasmUIContribStylesScssLoadPaths` (the main package's setting) becomes one `--load-path` each. Sass already finds
partials next to the file that uses them. Sass runs in the project folder, so the paths in its messages are relative to
it, and are made full again for the diagnostics.

### Incremental builds

- The Sass step's inputs are every `.scss` in the project and in the load paths, plus the Sass targets file (which pins
  the version); its outputs are the compiled files. Nothing changed: Sass doesn't start. Anything changed: every side
  file is compiled again (a partial can be used by any of them, and one process for all is cheap).
- Old compiled files are deleted before Sass runs, so a file that fails isn't left behind looking up to date.
- The bundle step already lists every `.scss` as an input, and now also each `CompiledCss`, so it reruns when Sass
  writes new CSS.
- Design-time builds (Visual Studio, the language server) don't run Sass or download anything: the main package's
  bundle target is skipped for them, and with it the targets it depends on.

## Settings

| Property | Default | |
|---|---|---|
| `NetWasmUIContribStylesSass` | `true` | `false`: use the built-in SCSS subset again. |
| `NetWasmUIContribStylesSassExecutable` | | A Sass to run instead of downloading Dart Sass. |
| `NetWasmUIContribStylesSassArguments` | | More command-line arguments, such as `--quiet-deps` or `--silence-deprecation=import`. |
| `NetWasmUIContribStylesSassDownloadUrl` | `https://github.com/sass/dart-sass/releases/download` | A mirror of the release downloads. |
| `NetWasmUIContribStylesSassCacheDirectory` | NuGet packages folder | Where Dart Sass is unpacked. |
| `NetWasmUIContribStylesScssLoadPaths` | | (main package) folders for `@use` and `@import`. |

## The examples

`samples/SassSample` uses what the built-in subset rejects: a map of colours with `@each`, an `@function` with
`@if`/`@else`, `@extend` of a placeholder, `@for`, `sass:math` and `sass:color`, and a partial in a load path. Each of
its pages shows a demo from `Demos/` next to its files. `tests/e2e/sass-e2e.mjs` checks every page in Chromium,
Firefox and WebKit.
