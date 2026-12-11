using Examples;
using SassSample.Demos;

namespace SassSample;

/// <summary>The examples of NwUi.Contrib.Styles.Sass: one page per demo in Demos/.</summary>
internal static class Site
{
    public static readonly SiteContent Content = new()
    {
        PackageId = "NwUi.Contrib.Styles.Sass",
        BrandAccent = ".Styles.Sass",
        Tagline = "full Sass for NetWasm.UI component styles",
        Headline = "All of Sass, ",
        HeadlineAccent = "still scoped.",
        Lead = "With the Sass package, .nwui.scss side stylesheets are compiled by Dart Sass, then scoped as usual: maps, @each, @function, @extend and the sass: modules. Every demo below runs in your browser, next to its real files.",
        Docs = "docs/sass.md",
        SourceFolder = "samples/SassSample",
        UseCaption = "The app's project file",
        Use = """
            <PackageReference Include="NwUi.Contrib.Styles.Sass" Version="0.1.0" PrivateAssets="all" />

            <!-- Optional: folders for @use "tokens" -->
            <NetWasmUIContribStylesScssLoadPaths>styles</NetWasmUIContribStylesScssLoadPaths>
            """,
        LlmsTxt = "../llms.txt",
        Examples =
        [
            new("palette", "Maps and functions",
                "A button class per entry of a Sass map, made by @each. A @function with @if picks dark or white text for each colour, and %button is shared with @extend. Sizes come from a partial in a load path.",
                [SourceFile.Of("Palette.nwui"), SourceFile.Of("Palette.nwui.scss"), SourceFile.Of("styles/_tokens.scss")],
                () => new Palette().Render()),
            new("meter", "Loops and math",
                "@for makes .level-1 to .level-3, and sass:math works out their widths and spacing. The template uses the constants like any other.",
                [SourceFile.Of("Meter.nwui"), SourceFile.Of("Meter.nwui.scss")],
                () => new Meter().Render()),
        ],
        OtherApps =
        [
            new("CSS and SCSS", "../", "The main package: scoped classes from CSS or its built-in SCSS subset, with no native tools."),
            new("Browser targets", "../targets/", "Native nesting and oklch(), lowered for older browsers by Lightning CSS through NwUi.Contrib.Styles.Targets."),
        ],
    };
}
