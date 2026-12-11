# NetWasm.UI.Contrib.Styles.Targets

An opt-in companion to [NetWasm.UI.Contrib.Styles](https://www.nuget.org/packages/NetWasm.UI.Contrib.Styles). The
bundled component stylesheet (`<AssemblyName>.styles.css`) is run through [Lightning CSS](https://lightningcss.dev):

- modern syntax the browsers you list lack is lowered (native CSS nesting, `oklch()`, `color-mix()`, `lab()`, ...);
- vendor prefixes they need are added (`-webkit-user-select`, ...);
- it is minified in Release.

```xml
<PackageReference Include="NetWasm.UI.Contrib.Styles.Targets" Version="0.1.0" PrivateAssets="all" />
<PropertyGroup>
  <NetWasmUIContribStylesBrowsers>chrome >= 100, firefox >= 100, safari >= 15</NetWasmUIContribStylesBrowsers>
</PropertyGroup>
```

It brings `NetWasm.UI.Contrib.Styles` with it. Without a browsers query it targets the browsers NwUi itself runs in
(Chrome and Edge 137+, Firefox 131+, Safari 18.4+).

Lightning CSS is a native program. It is not in this package: on the first build, the official build for your OS and
CPU (Lightning CSS 1.33.0, from the npm registry, about 2.4 MB) is downloaded, checked against a SHA-256 pinned in this
package, and cached in this package's folder in the NuGet packages folder. No Node is needed. Offline, or behind a
proxy, set `NetWasmUIContribStylesLightningCssRegistry` to an npm registry mirror, or
`NetWasmUIContribStylesLightningCss` to a `lightningcss` binary.

| Property | Default | |
|---|---|---|
| `NetWasmUIContribStylesBrowsers` | NwUi's browsers | A [browserslist](https://browsersl.ist) query. |
| `NetWasmUIContribStylesMinify` | `true` in Release | |
| `NetWasmUIContribStylesBrowserTargets` | `true` | `false` serves the stylesheet as bundled. |
| `NetWasmUIContribStylesLightningCss` | | A `lightningcss` binary of your own (not checked). |
| `NetWasmUIContribStylesLightningCssRegistry` | `https://registry.npmjs.org/` | Where the pinned build is downloaded from. |
| `NetWasmUIContribStylesLightningCssCache` | the package folder | Where it is cached. |

| Code | |
|---|---|
| NWCS101 | Lightning CSS rejected a component's styles (reported on its side stylesheet) |
| NWCS102 | `NetWasmUIContribStylesBrowsers` is not a query Lightning CSS can read |
| NWCS103 | No Lightning CSS build for this OS and CPU, or `NetWasmUIContribStylesLightningCss` doesn't exist |
| NWCS104 | The download failed, or a file is not the pinned build (SHA-256) |
| NWCS105 | Lightning CSS failed otherwise (crashed, timed out) |
| NWCS106 | `NetWasm.UI.Contrib.Styles` is older than this package |

Lightning CSS is MPL-2.0 licensed; its source is at https://github.com/parcel-bundler/lightningcss. A community
package, not part of NetWasm.UI. MIT.
