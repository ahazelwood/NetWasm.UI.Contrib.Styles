using Examples;
using StylesSample.Demos;

namespace StylesSample;

/// <summary>The examples of NwUi.Contrib.Styles: one page per demo in Demos/.</summary>
internal static class Site
{
    public static readonly SiteContent Content = new()
    {
        PackageId = "NwUi.Contrib.Styles",
        BrandAccent = ".Styles",
        Tagline = "scoped component styles for NetWasm.UI",
        Headline = "Component styles for NetWasm.UI, ",
        HeadlineAccent = "scoped.",
        Lead = "Put Card.nwui.css next to Card.nwui. Its classes are renamed for Card alone, and come back as C# constants. Every demo below runs in your browser, next to its real files.",
        SourceFolder = "samples/StylesSample",
        UseCaption = "Card.nwui and Card.nwui.css",
        Use = """
            <article class="@CardCss.Card">
                <h3 class="@CardCss.Title">@Title</h3>
            </article>

            /* Card.nwui.css */
            .card { border: 1px solid #3a3a5c; border-radius: 12px; }
            .title { margin: 0; }
            """,
        Examples =
        [
            new("scoping", "Scoped classes",
                "Card and Badge both have a .label class. Each rule matches its own component's elements only, so a parent's rule doesn't reach a child, and a plain .label on the page stays untouched.",
                [SourceFile.Of("ScopingDemo.nwui"), SourceFile.Of("ScopingDemo.nwui.css"), SourceFile.Of("Card.nwui"), SourceFile.Of("Card.nwui.css"), SourceFile.Of("Badge.nwui"), SourceFile.Of("Badge.nwui.css")],
                () => new ScopingDemo().Render()),
            new("scss", "SCSS",
                "Alert.nwui.scss uses a partial, variables, a mixin, &-suffix nesting and rgba() of a variable. The package compiles the SCSS subset itself, with no Node or Sass install.",
                [SourceFile.Of("AlertDemo.nwui"), SourceFile.Of("Alert.nwui"), SourceFile.Of("Alert.nwui.scss"), SourceFile.Of("_tokens.scss")],
                () => new AlertDemo().Render()),
            new("conditional", "Classes that change",
                "A class bound to a signal, items made by @foreach and answers made later by @if: all get the same scoped names. Native CSS nesting stays as it is written.",
                [SourceFile.Of("Faq.nwui"), SourceFile.Of("Faq.nwui.css")],
                () => new Faq().Render()),
            new("global", "Page-wide rules",
                ":global() keeps part of a selector as it is, so a component can follow a theme set outside it. The component lives in a folder, and its constants in that folder's namespace.",
                [SourceFile.Of("ThemeDemo.nwui"), SourceFile.Of("Widgets/Notice.nwui"), SourceFile.Of("Widgets/Notice.nwui.css")],
                () => new ThemeDemo().Render()),
            new("output", "What the build writes",
                "One stylesheet for the project, linked from index.html, and an internal class of constants per component. These are the files this site was built with.",
                [SourceFile.Of("OutputDemo.nwui"), SourceFile.Built("source/StylesSample.styles.g.cs.txt", "StylesSample.styles.g.cs (generated)"), SourceFile.Linked("StylesSample.styles.css", "StylesSample.styles.css (served)")],
                () => new OutputDemo().Render()),
        ],
        OtherApps =
        [
            new("Full Sass", "sass/", "@if, @each, maps, @function and sass: modules, compiled by Dart Sass through NwUi.Contrib.Styles.Sass. A separate app: the package changes the whole build."),
            new("Browser targets", "targets/", "Native nesting and oklch(), lowered for older browsers by Lightning CSS through NwUi.Contrib.Styles.Targets. A separate app."),
        ],
    };
}
