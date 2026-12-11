using Examples;
using StylesTargetsSample.Demos;

namespace StylesTargetsSample;

/// <summary>The examples of NwUi.Contrib.Styles.Targets.</summary>
internal static class Site
{
    public static readonly SiteContent Content = new()
    {
        PackageId = "NwUi.Contrib.Styles.Targets",
        BrandAccent = ".Styles.Targets",
        Tagline = "component styles lowered for your browsers",
        Headline = "Write today's CSS, ",
        HeadlineAccent = "serve it to older browsers.",
        Lead = "The Targets package runs the project's stylesheet through Lightning CSS for the browsers you list: nesting flattened, modern colours given fallbacks, vendor prefixes added, the result minified.",
        Docs = "docs/browser-targets.md",
        SourceFolder = "samples/StylesTargetsSample",
        UseCaption = "The app's project file",
        Use = """
            <PackageReference Include="NwUi.Contrib.Styles.Targets" Version="0.1.0" PrivateAssets="all" />

            <!-- Optional: a browserslist query (the default is the browsers NwUi runs in) -->
            <NetWasmUIContribStylesBrowsers>chrome 100, firefox 100, safari 15</NetWasmUIContribStylesBrowsers>
            """,
        LlmsTxt = "../llms.txt",
        Examples =
        [
            new("lowered", "Older browsers",
                "Card.nwui.css uses native nesting, oklch(), color-mix(), a media query range and user-select. This app targets Chrome 100, Firefox 100 and Safari 15, so the stylesheet it serves has none of them.",
                [SourceFile.Of("Card.nwui"), SourceFile.Of("Card.nwui.css"), SourceFile.Linked("StylesTargetsSample.styles.css", "StylesTargetsSample.styles.css (served)")],
                () => new Card { Title = "Lowered by Lightning CSS" }.Render()),
        ],
        OtherApps =
        [
            new("CSS and SCSS", "../", "The main package: scoped classes from CSS or its built-in SCSS subset, with no native tools."),
            new("Full Sass", "../sass/", "@if, @each, maps, @function and sass: modules, compiled by Dart Sass through NwUi.Contrib.Styles.Sass."),
        ],
    };
}
