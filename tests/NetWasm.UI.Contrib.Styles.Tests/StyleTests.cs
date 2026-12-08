using System.Text;
using NetWasm.UI.Contrib.Styles;

namespace NetWasm.UI.Contrib.Styles.Tests;

/// <summary>The BundleStyles task's CSS, SCSS, class renaming, generated constants and attribute scoping.</summary>
public class StyleTests
{
    // A project folder in the platform's own path form (C:\p\ on Windows, /p/ elsewhere); the files are in memory.
    private static readonly string Dir = Path.Combine(Path.GetPathRoot(Environment.CurrentDirectory)!, "p") + Path.DirectorySeparatorChar;

    private static string Suffix => StyleScope.Suffix("App", Dir + "Card.nwui", Dir);

    /// <summary>Bundles the given files (paths relative to <see cref="Dir"/>); Card.nwui exists unless given.</summary>
    private static StyleBundler.Result Run(Dictionary<string, string> files, string[]? loadPaths = null, string rootNamespace = "App")
    {
        if (!files.ContainsKey("Card.nwui"))
        {
            files["Card.nwui"] = "<div></div>";
        }

        var templates = files.Where(f => f.Key.EndsWith(".nwui", StringComparison.Ordinal)).Select(f => (Dir + f.Key.Replace('/', Path.DirectorySeparatorChar), f.Value));
        var sides = files.Where(f => f.Key.EndsWith(".nwui.css", StringComparison.Ordinal) || f.Key.EndsWith(".nwui.scss", StringComparison.Ordinal))
            .Select(f => (Dir + f.Key.Replace('/', Path.DirectorySeparatorChar), f.Value));
        return StyleBundler.Bundle(
            templates,
            sides,
            "App",
            Dir,
            rootNamespace,
            loadPaths ?? Array.Empty<string>(),
            path =>
            {
                var relative = path.StartsWith(Dir, StringComparison.OrdinalIgnoreCase) ? path.Substring(Dir.Length) : path;
                return files.TryGetValue(relative.Replace('\\', '/'), out var text) ? text : null;
            });
    }

    private static StyleBundler.Result Side(string css, string extension = "css") =>
        Run(new Dictionary<string, string> { ["Card.nwui." + extension] = css });

    /// <summary>Card.nwui.css's output without the per-file comment lines, asserting there are no diagnostics.</summary>
    private static string Css(string css, string extension = "css")
    {
        var result = Side(css, extension);
        Assert.Empty(result.Diagnostics);
        return Rules(result.Css);
    }

    private static string Rules(string css) =>
        string.Join("\n", css.Split('\n').Where(l => l.Length > 0 && !l.StartsWith("/*", StringComparison.Ordinal)));

    /// <summary>SCSS compiled on its own (no renaming), for the SCSS subset's tests.</summary>
    private static string Scss(string scss, Dictionary<string, string>? files = null)
    {
        files ??= new Dictionary<string, string>();
        var source = new StyleSource(Dir + "x.scss", scss, 0);
        var nodes = ScssCompiler.Compile(CssParser.Parse(scss, source, scss: true), Array.Empty<string>(), path =>
        {
            var relative = path.StartsWith(Dir, StringComparison.OrdinalIgnoreCase) ? path.Substring(Dir.Length) : path;
            return files.TryGetValue(relative.Replace('\\', '/'), out var text) ? text : null;
        });
        var b = new StringBuilder();
        CssWriter.Write(nodes, b);
        return Rules(b.ToString());
    }

    private static StyleDiagnostic ScssError(string scss) =>
        Assert.Single(Side("$a: 1px;\n" + scss, "scss").Diagnostics);

    // ---- scope names ----

    [Fact]
    public void Scope_names_are_stable_and_short()
    {
        var name = StyleScope.Name("App", Dir + "Card.nwui", Dir);
        Assert.Matches("^nw-[0-9a-z]{8}$", name);
        Assert.Equal(name, StyleScope.Name("App", "C:/p/Card.nwui", "C:/p"));
        Assert.NotEqual(name, StyleScope.Name("Other", Dir + "Card.nwui", Dir));
        Assert.NotEqual(name, StyleScope.Name("App", Dir + "Pages\\Card.nwui", Dir));
        Assert.Equal(name.Substring(3), Suffix);
    }

    // ---- class names ----

    [Theory]
    [InlineData(".a", ".a-S")]
    [InlineData(".a .b", ".a-S .b-S")]
    [InlineData(".a > .b + .c ~ .d", ".a-S > .b-S + .c-S ~ .d-S")]
    [InlineData(".a, .b", ".a-S,.b-S")]
    [InlineData(".a:hover::before", ".a-S:hover::before")]
    [InlineData(".a h2", ".a-S h2")]
    [InlineData("h2.title", "h2.title-S")]
    [InlineData("li:not(.x)", "li:not(.x-S)")]
    [InlineData(".a:is(.b, .c)", ".a-S:is(.b-S, .c-S)")]
    [InlineData(".a[class~=\"b\"]", ".a-S[class~=\"b\"]")]
    [InlineData(".a[data-x=\".b\"]", ".a-S[data-x=\".b\"]")]
    [InlineData("#id.a", "#id.a-S")]
    [InlineData(":global(.dark) .a", ".dark .a-S")]
    [InlineData(":global(body)", "body")]
    [InlineData(".card-title_2", ".card-title_2-S")]
    [InlineData(".-x", ".-x-S")]
    public void Classes_are_renamed(string selector, string expected)
    {
        Assert.Equal(expected.Replace("S", Suffix) + "{color: red;}", Css(selector + " { color: red; }"));
    }

    [Theory]
    [InlineData("h2")]
    [InlineData("*")]
    [InlineData("#main")]
    [InlineData(".a, p")]
    public void A_rule_that_names_no_class_of_the_component_is_an_error(string selector)
    {
        var d = Assert.Single(Side("\n" + selector + " { color: red; }").Diagnostics);
        Assert.Equal("NWCS009", d.Code);
        Assert.Equal(2, d.Line);
        Assert.Contains(":global(", d.Message);
    }

    [Fact]
    public void Nested_rules_and_grouping_rules_are_renamed()
    {
        var s = "-" + Suffix;
        var css = Css(".card {\n  color: red;\n  &:hover { color: blue; }\n  h2 { margin: 0; }\n  .title { margin: 0; }\n  @media (width > 600px) { & > .x { color: green; } }\n}\n@media print { .card { display: none; } }");
        Assert.Equal($".card{s}{{color: red;&:hover{{color: blue;}}h2{{margin: 0;}}.title{s}{{margin: 0;}}@media (width > 600px){{& > .x{s}{{color: green;}}}}}}\n@media print{{.card{s}{{display: none;}}}}", css);
    }

    [Fact]
    public void Keyframes_and_font_faces_are_left_alone()
    {
        var css = Css("@keyframes spin { from { rotate: 0deg; } 50% { rotate: 180deg; } }\n@font-face { font-family: X; src: url(x.woff2); }\n.a { animation: spin 1s; }");
        Assert.Equal("@keyframes spin{from{rotate: 0deg;}50%{rotate: 180deg;}}\n@font-face{font-family: X;src: url(x.woff2);}\n.a-" + Suffix + "{animation: spin 1s;}", css);
    }

    [Fact]
    public void Import_in_component_styles_is_an_error()
    {
        var d = Assert.Single(Side("\n\n@import \"x.css\";").Diagnostics);
        Assert.Equal("NWCS002", d.Code);
        Assert.Equal(3, d.Line);
    }

    [Fact]
    public void Ampersand_suffix_in_plain_css_says_to_use_scss()
    {
        var d = Assert.Single(Side(".a { &-title { color: red; } }").Diagnostics);
        Assert.Equal("NWCS003", d.Code);
        Assert.Contains(".nwui.scss", d.Message);
    }

    [Fact]
    public void Deep_needs_the_core_and_says_so()
    {
        var d = Assert.Single(Side(".a :deep(.b) { color: red; }").Diagnostics);
        Assert.Equal("NWCS010", d.Code);
    }

    // ---- bundle and constants ----

    [Fact]
    public void Constants_hold_the_new_names_in_the_component_namespace()
    {
        var result = Run(new Dictionary<string, string>
        {
            ["Pages/Card.nwui"] = "<div></div>",
            ["Pages/Card.nwui.css"] = ".card { color: red; }\n.card-title, .is_open { margin: 0; }\n:global(.dark) .card { color: white; }",
        });
        Assert.Empty(result.Diagnostics);
        var suffix = StyleScope.Suffix("App", Dir + "Pages\\Card.nwui", Dir);
        Assert.Contains("namespace App.Pages\n{", result.Code);
        Assert.Contains("internal static partial class CardCss", result.Code);
        Assert.Contains($"public const string Card = \"card-{suffix}\";", result.Code);
        Assert.Contains($"public const string CardTitle = \"card-title-{suffix}\";", result.Code);
        Assert.Contains($"public const string IsOpen = \"is_open-{suffix}\";", result.Code);
        Assert.DoesNotContain("Dark", result.Code);
        Assert.StartsWith("// <auto-generated/>", result.Code);
    }

    [Fact]
    public void Constants_follow_an_explicit_namespace()
    {
        var result = Run(new Dictionary<string, string>
        {
            ["Card.nwui"] = "@namespace My.Widgets\n<div></div>",
            ["Card.nwui.css"] = ".a { color: red; }",
        });
        Assert.Contains("namespace My.Widgets\n{", result.Code);
    }

    [Fact]
    public void Without_a_namespace_the_constants_are_global()
    {
        var result = Run(new Dictionary<string, string> { ["Card.nwui.css"] = ".a { color: red; }" }, rootNamespace: "");
        Assert.DoesNotContain("namespace", result.Code);
        Assert.Contains("internal static partial class CardCss\n{", result.Code);
    }

    [Fact]
    public void Two_classes_with_the_same_constant_name_are_an_error()
    {
        var d = Assert.Single(Side(".card-x { color: red; }\n.card_x { color: blue; }").Diagnostics);
        Assert.Equal("NWCS011", d.Code);
        Assert.Contains("CardX", d.Message);
    }

    [Theory]
    [InlineData("title", "Title")]
    [InlineData("card-title", "CardTitle")]
    [InlineData("btn--primary", "BtnPrimary")]
    [InlineData("is_open", "IsOpen")]
    [InlineData("2col", "_2col")]
    [InlineData("-x", "X")]
    public void Class_names_become_pascal_case_members(string css, string member)
    {
        Assert.Equal(member, Identifiers.Pascal(css));
    }

    [Fact]
    public void Components_are_bundled_in_path_order_with_their_side_files()
    {
        var result = Run(new Dictionary<string, string>
        {
            ["B.nwui"] = "<div></div>",
            ["B.nwui.css"] = ".b { color: red; }",
            ["A.nwui"] = "<div></div>",
            ["A.nwui.scss"] = "$c: blue;\n.a { color: $c; }",
        });
        Assert.Empty(result.Diagnostics);
        var a = StyleScope.Suffix("App", Dir + "A.nwui", Dir);
        var b = StyleScope.Suffix("App", Dir + "B.nwui", Dir);
        Assert.Equal($"/* A.nwui.scss */\n.a-{a}{{color: blue;}}\n/* B.nwui.css */\n.b-{b}{{color: red;}}\n", result.Css);
        Assert.True(result.Code.IndexOf("class ACss", StringComparison.Ordinal) < result.Code.IndexOf("class BCss", StringComparison.Ordinal));
    }

    [Fact]
    public void A_side_stylesheet_without_its_component_is_a_warning()
    {
        var d = Assert.Single(Run(new Dictionary<string, string> { ["Other.nwui.css"] = ".a { color: red; }" }).Diagnostics);
        Assert.True(d.IsWarning);
        Assert.Equal("NWCS008", d.Code);
    }

    [Fact]
    public void A_project_without_side_stylesheets_writes_nothing()
    {
        var result = Run(new Dictionary<string, string>());
        Assert.Equal(string.Empty, result.Css);
        Assert.Equal(string.Empty, result.Code);
    }

    [Fact]
    public void Errors_point_at_the_line_in_the_side_file()
    {
        var d = Assert.Single(Side("\n.a {\n  color: $nope;\n}", "scss").Diagnostics);
        Assert.Equal("NWCS006", d.Code);
        Assert.Equal(Dir + "Card.nwui.scss", d.File);
        Assert.Equal(3, d.Line);
        Assert.False(d.IsWarning);
    }

    [Fact]
    public void Diagnostics_format_like_msbuild()
    {
        var d = new StyleDiagnostic("NWCS001", "Bad.", "C:\\p\\Card.nwui.css", 3, 4, isWarning: false);
        Assert.Equal("C:\\p\\Card.nwui.css(3,4): error NWCS001: Bad.", d.ToString());
    }

    // ---- SCSS ----

    [Fact]
    public void Scss_is_compiled_before_renaming()
    {
        var s = "-" + Suffix;
        var css = Css("$c: red;\n.card { &-title { color: $c; } .x & { color: blue; } }", "scss");
        Assert.Equal($".card-title{s}{{color: red;}}\n.x{s} .card{s}{{color: blue;}}", css);
    }

    [Fact]
    public void Scss_variables_comments_and_nesting()
    {
        var css = Scss("// a comment\n$gap: 8px !default;\n$gap: 4px !default;\n.card {\n  padding: $gap; // trailing\n  &-title { margin: 0 0 $gap; }\n  &.open, &:hover { color: red; }\n  .x & { color: blue; }\n  > .body { margin: 0; }\n}");
        Assert.Equal(".card{padding: 8px;}\n.card-title{margin: 0 0 8px;}\n.card.open,.card:hover{color: red;}\n.x .card{color: blue;}\n.card > .body{margin: 0;}", css);
    }

    [Fact]
    public void Scss_variables_are_block_scoped()
    {
        var css = Scss("$c: red;\n.a { $c: blue; color: $c; }\n.b { color: $c; }\n.d { $c: green !global; }\n.e { color: $c; }");
        Assert.Equal(".a{color: blue;}\n.b{color: red;}\n.e{color: green;}", css);
    }

    [Fact]
    public void Scss_mixins_with_arguments_defaults_and_content()
    {
        var css = Scss("@mixin box($pad, $radius: 4px) { padding: $pad; border-radius: $radius; }\n@mixin dark { :global(.dark) & { @content; } }\n.a { @include box(2px); }\n.b { @include box($radius: 0, $pad: 1px); @include dark { color: white; } }");
        Assert.Equal(".a{padding: 2px;border-radius: 4px;}\n.b{padding: 1px;border-radius: 0;}\n:global(.dark) .b{color: white;}", css);
    }

    [Fact]
    public void Scss_media_queries_bubble_out_of_rules()
    {
        var css = Scss("$bp: 600px;\n.a {\n  color: red;\n  @media (min-width: $bp) { color: blue; .b { margin: 0; } }\n}");
        Assert.Equal(".a{color: red;}\n@media (min-width: 600px){.a{color: blue;}.a .b{margin: 0;}}", css);
    }

    [Fact]
    public void Scss_interpolation_in_selectors_properties_and_custom_properties()
    {
        var css = Scss("$name: icon;\n$side: left;\n$c: #fff;\n.#{$name}-x { margin-#{$side}: 1px; --c: #{$c}; --raw: $c; }");
        Assert.Equal(".icon-x{margin-left: 1px;--c: #fff;--raw: $c;}", css);
    }

    [Fact]
    public void Scss_use_and_import_partials()
    {
        var files = new Dictionary<string, string>
        {
            ["_colors.scss"] = "$primary: #336699;\n@mixin accent { color: $primary; }",
            ["theme/_index.scss"] = "$radius: 6px;",
        };
        var css = Scss("@use \"colors\";\n@use \"theme\" as *;\n.a { color: colors.$primary; border-radius: $radius; @include colors.accent; }", files);
        Assert.Equal(".a{color: #336699;border-radius: 6px;color: #336699;}", css);

        var imported = Scss("@import \"colors\";\n.a { @include accent; }", files);
        Assert.Equal(".a{color: #336699;}", imported);
    }

    [Fact]
    public void Scss_partials_are_found_in_load_paths()
    {
        var files = new Dictionary<string, string>
        {
            ["shared/_vars.scss"] = "$x: 3px;",
            ["Card.nwui.scss"] = "@use \"vars\";\n.a { margin: vars.$x; }",
        };
        var result = Run(files, new[] { Dir + "shared" });
        Assert.Empty(result.Diagnostics);
        Assert.Equal(".a-" + Suffix + "{margin: 3px;}", Rules(result.Css));
    }

    [Fact]
    public void Scss_partials_are_found_on_disk()
    {
        // Real files and the task's own way of reading them, so the platform's path handling is what's tested.
        var root = Path.Combine(Path.GetTempPath(), "nwcs-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Pages", "theme"));
            Directory.CreateDirectory(Path.Combine(root, "shared"));
            File.WriteAllText(Path.Combine(root, "Pages", "_colors.scss"), "$primary: #336699;");
            File.WriteAllText(Path.Combine(root, "Pages", "theme", "_index.scss"), "$radius: 6px;");
            File.WriteAllText(Path.Combine(root, "shared", "_vars.scss"), "$x: 3px;");
            var card = Path.Combine(root, "Pages", "Card.nwui");
            var scss = "@use \"colors\";\n@use \"theme\" as *;\n@use \"vars\";\n.a { color: colors.$primary; border-radius: $radius; margin: vars.$x; }";

            var result = StyleBundler.Bundle(
                new[] { (card, "<div></div>") },
                new[] { (card + ".scss", scss) },
                "App",
                root,
                "App",
                new[] { Path.Combine(root, "shared") },
                path => File.Exists(path) ? File.ReadAllText(path) : null);

            Assert.Empty(result.Diagnostics);
            var suffix = StyleScope.Suffix("App", card, root);
            Assert.Equal(".a-" + suffix + "{color: #336699;border-radius: 6px;margin: 3px;}", Rules(result.Css));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("mix(#000, #fff)", "#808080")]
    [InlineData("mix(#ff0000, #0000ff, 25%)", "#4000bf")]
    [InlineData("mix(red, blue, 100%)", "#ff0000")]
    [InlineData("mix(var(--a), #fff, 30%)", "color-mix(in srgb, var(--a) 30%, #fff)")]
    [InlineData("rgba(#000, 0.5)", "rgba(0, 0, 0, 0.5)")]
    [InlineData("rgba($c, .25)", "rgba(17, 34, 51, 0.25)")]
    [InlineData("rgba(var(--a), 0.5)", "rgb(from var(--a) r g b / 0.5)")]
    [InlineData("rgba(0, 0, 0, 0.5)", "rgba(0, 0, 0, 0.5)")]
    [InlineData("calc($w * 2)", "calc(10px * 2)")]
    [InlineData("-$w", "-10px")]
    public void Scss_values(string value, string expected)
    {
        Assert.Equal(".a{x: " + expected + ";}", Scss("$c: #123;\n$w: 10px;\n.a { x: " + value + "; }"));
    }

    [Theory]
    [InlineData("@if $a { .a { color: red; } }", "NWCS004", "@if")]
    [InlineData("@each $x in a, b { .a { color: red; } }", "NWCS004", "@each")]
    [InlineData("@function f() { @return 1; }", "NWCS004", "@function")]
    [InlineData(".a { @extend .b; }", "NWCS004", "@extend")]
    [InlineData("%p { color: red; }", "NWCS004", "Placeholder")]
    [InlineData("@use \"sass:math\";", "NWCS004", "sass:math")]
    [InlineData(".a { color: darken(#fff, 10%); }", "NWCS004", "darken()")]
    [InlineData(".a { width: $a * 2; }", "NWCS005", "calc(")]
    [InlineData(".a { width: $a + $a; }", "NWCS005", "Arithmetic")]
    [InlineData(".a { @include nope; }", "NWCS006", "Undefined mixin 'nope'")]
    [InlineData("@use \"missing\";", "NWCS007", "Can't find 'missing'")]
    public void Unsupported_scss_is_an_error_that_names_it(string scss, string code, string message)
    {
        var d = ScssError(scss);
        Assert.Equal(code, d.Code);
        Assert.Contains(message, d.Message);
    }

    // ---- attribute scoping (waits for a template compiler hook) ----

    [Theory]
    [InlineData(".a", ".a[S]")]
    [InlineData(".a .b", ".a .b[S]")]
    [InlineData(".a > .b + .c ~ .d", ".a > .b + .c ~ .d[S]")]
    [InlineData(".a, .b", ".a[S],.b[S]")]
    [InlineData("a:hover", "a:hover[S]")]
    [InlineData(".a::before", ".a[S]::before")]
    [InlineData(".a:before", ".a[S]:before")]
    [InlineData("li:not(.x)::marker", "li:not(.x)[S]::marker")]
    [InlineData("input[type=\"a b\"]", "input[type=\"a b\"][S]")]
    [InlineData(".a :deep(.b)", ".a[S] .b")]
    [InlineData(".a:deep(.b .c)", ".a[S] .b .c")]
    [InlineData(":deep(.b)", "[S] .b")]
    [InlineData(":global(.dark) .a", ".dark .a[S]")]
    [InlineData(":global(body)", "body")]
    [InlineData("*", "*[S]")]
    public void Attribute_scoping_rewrites_the_last_compound(string selector, string expected)
    {
        var text = selector + " { color: red; }";
        var nodes = CssParser.Parse(text, new StyleSource(Dir + "x.css", text, 0), scss: false);
        CssScoper.Scope(nodes, "nw-test");
        var b = new StringBuilder();
        CssWriter.Write(nodes, b);
        Assert.Equal(expected.Replace("S", "nw-test") + "{color: red;}", Rules(b.ToString()));
    }
}
