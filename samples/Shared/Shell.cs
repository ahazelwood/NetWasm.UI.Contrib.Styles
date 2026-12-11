// The layout of the NetWasm.UI site (https://github.com/matengo/NetWasm.UI/tree/main/site, MIT): header, an
// examples sidebar, an overview of cards, and one page per example with its live demo next to its real source.
using System;
using Examples.Code;
using NetWasm.UI;
using NetWasm.UI.Routing;
using static NetWasm.UI.Html;

namespace Examples;

/// <summary>A file shown next to a demo: fetched from the published site and highlighted.</summary>
public sealed class SourceFile(Func<string> path, string caption, string lang)
{
    /// <summary>Where to fetch it, relative to the site root (read when the page opens).</summary>
    public Func<string> Path { get; } = path;
    public string Caption { get; } = caption;
    public string Lang { get; } = lang;

    /// <summary>A file of the app, published as <c>source/&lt;name&gt;.txt</c> (see Shared.props).</summary>
    public static SourceFile Of(string name) => new(() => "source/" + name + ".txt", name, LangOf(name));

    /// <summary>A file the build wrote and published, such as the generated constants.</summary>
    public static SourceFile Built(string path, string caption) => new(() => path, caption, LangOf(path));

    /// <summary>The stylesheet the page links, found by its file name: wherever the build put it.</summary>
    public static SourceFile Linked(string fileName, string caption) => new(() => SiteJs.StylesheetHref(fileName), caption, "css");

    private static string LangOf(string name) =>
        name.EndsWith(".nwui", StringComparison.Ordinal) ? "nwui"
        : name.EndsWith(".scss", StringComparison.Ordinal) ? "scss"
        : name.EndsWith(".css", StringComparison.Ordinal) ? "css"
        : "cs";
}

/// <summary>One example: a page with its live demo and the files it is made of.</summary>
public sealed class Example(string slug, string title, string blurb, SourceFile[] files, Func<Node> render)
{
    public string Slug { get; } = slug;
    public string Title { get; } = title;
    public string Blurb { get; } = blurb;
    public SourceFile[] Files { get; } = files;
    public Func<Node> Render { get; } = render;
}

/// <summary>Another examples app (the Sass and browser-targets packages change the whole app's build).</summary>
public sealed class OtherApp(string title, string href, string blurb)
{
    public string Title { get; } = title;
    public string Href { get; } = href;
    public string Blurb { get; } = blurb;
}

/// <summary>What one examples app shows.</summary>
public sealed class SiteContent
{
    public const string Repo = "https://github.com/ahazelwood/NetWasm.UI.Contrib.Styles";

    /// <summary>The package's ID, as on NuGet.</summary>
    public string PackageId { get; init; } = "";

    /// <summary>The brand in the header: <c>NwUi.Contrib</c> and the accent part, such as <c>.Styles</c>.</summary>
    public string BrandAccent { get; init; } = "";

    public string Tagline { get; init; } = "";

    public string Headline { get; init; } = "";

    public string HeadlineAccent { get; init; } = "";

    public string Lead { get; init; } = "";

    /// <summary>The docs page on GitHub, relative to the repository's main branch.</summary>
    public string Docs { get; init; } = "README.md";

    /// <summary>The app's folder in the repository, for "View its source".</summary>
    public string SourceFolder { get; init; } = "";

    public string Use { get; init; } = "";

    public string UseLang { get; init; } = "nwui";

    public string UseCaption { get; init; } = "";

    /// <summary>The docs for AI coding agents, relative to this app: the main app publishes the repository's llms.txt.</summary>
    public string LlmsTxt { get; init; } = "llms.txt";

    public Example[] Examples { get; init; } = [];

    public OtherApp[] OtherApps { get; init; } = [];
}

/// <summary>The site shell: header, the examples (an overview and one page per example) and footer.</summary>
public sealed class Shell(SiteContent site) : Component
{
    protected override Node Build()
    {
        var routes = new Route[site.Examples.Length + 1];
        routes[0] = Route("/", Overview);
        for (var i = 0; i < site.Examples.Length; i++)
        {
            var example = site.Examples[i];
            routes[i + 1] = Route("/" + example.Slug, () => Show(example));
        }

        var nuGet = "https://www.nuget.org/packages/" + site.PackageId;
        var docs = SiteContent.Repo + "/blob/main/" + site.Docs;
        return Div(
            Class("shell"),
            Header(
                Class("site-header"),
                Div(
                    Class("container header-inner"),
                    Link("/", Class("brand"), Span(Class("brand-mark"), "N"), Span("NwUi.Contrib", Span(Class("brand-dot"), site.BrandAccent))),
                    Nav(
                        Class("site-nav"),
                        Attr("aria-label", "Main"),
                        Link("/", Class("active"), "Examples"),
                        External(docs, "Docs"),
                        External(nuGet, "NuGet"),
                        External(SiteContent.Repo, "GitHub ", Span(Class("version"), "v" + SiteInfo.Version))))),
            Main(
                Class("site-main container page examples"),
                El(
                    "aside",
                    Class("examples-nav"),
                    P(Class("eyebrow"), "Examples"),
                    Nav(
                        Attr("aria-label", "Examples"),
                        Link("/", Class(() => Router.Current!.IsActive("/", exact: true) ? "active" : null), "Overview"),
                        Spread(NavItems()),
                        Spread(OtherAppLinks()))),
                Div(Class("examples-main"), Routes(NotFound, routes))),
            Footer(
                Class("site-footer"),
                Div(
                    Class("container footer-inner"),
                    P("These examples are a NetWasm.UI app styled with the package. ", External(SiteContent.Repo + "/tree/main/" + site.SourceFolder, "View their source"), "."),
                    P(
                        Class("footer-links"),
                        External(SiteContent.Repo, "GitHub"),
                        External(nuGet, "NuGet"),
                        External(docs, "Docs"),
                        External(SiteContent.Repo + "/blob/main/docs/ai-assistants.md", "AI assistants"),
                        A(Href(site.LlmsTxt), "llms.txt"),
                        External("https://matengo.github.io/NetWasm.UI/", "NetWasm.UI"),
                        Span("MIT licensed")))));
    }

    /// <summary>A link that leaves the site (the router ignores it) and opens in a new tab.</summary>
    private static Element External(string href, params Content[] content) =>
        A(Href(href), Attr("target", "_blank"), Attr("rel", "noopener"), Spread(content));

    private void SetTitle(string title) =>
        SiteJs.SetTitle(title.Length == 0 ? site.PackageId + " – " + site.Tagline : title + " – " + site.PackageId);

    private Content[] NavItems()
    {
        var items = new Content[site.Examples.Length];
        for (var i = 0; i < site.Examples.Length; i++)
        {
            items[i] = NavLink("/" + site.Examples[i].Slug, "active", site.Examples[i].Title);
        }

        return items;
    }

    // Plain links, not Link: another app, so the browser loads it.
    private Content[] OtherAppLinks()
    {
        if (site.OtherApps.Length == 0)
        {
            return [];
        }

        var items = new Content[site.OtherApps.Length + 1];
        items[0] = Span(Class("nav-sep"), Attr("aria-hidden", "true"));
        for (var i = 0; i < site.OtherApps.Length; i++)
        {
            items[i + 1] = A(Href(site.OtherApps[i].Href), Class("other-app"), site.OtherApps[i].Title + " ↗");
        }

        return items;
    }

    private Node Overview()
    {
        SetTitle("");
        var cards = new Content[site.Examples.Length + site.OtherApps.Length];
        for (var i = 0; i < site.Examples.Length; i++)
        {
            var example = site.Examples[i];
            cards[i] = Link("/" + example.Slug, Class("example-card"), H3(example.Title), P(example.Blurb), Span(Class("feature-more"), "Try it →"));
        }

        for (var i = 0; i < site.OtherApps.Length; i++)
        {
            var app = site.OtherApps[i];
            cards[site.Examples.Length + i] = A(Href(app.Href), Class("example-card"), H3(app.Title), P(app.Blurb), Span(Class("feature-more"), "Open it ↗"));
        }

        return Div(
            Class("overview"),
            P(Class("eyebrow"), "Live examples"),
            H1(site.Headline, Span(Class("grad"), site.HeadlineAccent)),
            P(Class("lead"), site.Lead),
            Div(
                Class("quick-start"),
                new CodeBlock { Source = "dotnet add package " + site.PackageId, Lang = "sh", Caption = "Install" }.Render(),
                new CodeBlock { Source = site.Use, Lang = site.UseLang, Caption = site.UseCaption }.Render()),
            Div(Class("example-grid"), Spread(cards)));
    }

    private Node Show(Example example)
    {
        SetTitle(example.Title + " example");
        var sources = new Content[example.Files.Length];
        for (var i = 0; i < example.Files.Length; i++)
        {
            var file = example.Files[i];
            sources[i] = new SourceView { Path = file.Path(), Lang = file.Lang, Caption = file.Caption }.Render();
        }

        return Div(
            Class("example"),
            Attr("data-example", example.Slug),
            P(Class("eyebrow"), "Example"),
            H1(example.Title),
            P(Class("lead"), example.Blurb),
            Div(
                Class("example-split"),
                Div(Class("live"), Div(Class("live-label"), Span(Class("pulse")), "Live"), Div(Class("live-body"), example.Render())),
                Div(Class("sources"), Spread(sources))));
    }

    private Node NotFound()
    {
        SetTitle("Not found");
        return Div(Class("not-found"), H1("404"), P("Nothing lives at ", Html.Code(Text(() => Router.Current!.PathName)), "."), P(Link("/", "See all examples")));
    }
}
