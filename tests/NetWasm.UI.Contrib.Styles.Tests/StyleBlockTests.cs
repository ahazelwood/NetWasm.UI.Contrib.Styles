using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using NetWasm.UI.Contrib;

namespace NetWasm.UI.Contrib.Styles.Tests;

/// <summary>&lt;style&gt;, &lt;style scoped&gt; and &lt;style module&gt; blocks in .nwui files.</summary>
public class StyleBlockTests
{
    private static readonly string Dir = Path.Combine(Path.GetPathRoot(Environment.CurrentDirectory)!, "p") + Path.DirectorySeparatorChar;

    private static string Attribute => StyleScope.Name("App", Dir + "Card.nwui", Dir);

    private static string Suffix => StyleScope.Suffix("App", Dir + "Card.nwui", Dir);

    private static List<StyleBlock> Find(string template) => StyleBlocks.Find(template, new StyleSource(Dir + "Card.nwui", template, 0));

    private static StyleBundler.Result Run(string card, Dictionary<string, string>? more = null, bool styleBlocks = true)
    {
        var files = new Dictionary<string, string>(more ?? new Dictionary<string, string>()) { ["Card.nwui"] = card };
        return StyleBundler.Bundle(
            files.Where(f => f.Key.EndsWith(".nwui", StringComparison.Ordinal)).Select(f => (Dir + f.Key, f.Value)),
            files.Where(f => f.Key.EndsWith(".nwui.css", StringComparison.Ordinal) || f.Key.EndsWith(".nwui.scss", StringComparison.Ordinal)).Select(f => (Dir + f.Key, f.Value)),
            "App",
            Dir,
            "App",
            Array.Empty<string>(),
            path => files.TryGetValue(path.Substring(Dir.Length).Replace('\\', '/'), out var text) ? text : null,
            styleBlocks: styleBlocks);
    }

    private static string Rules(string css) =>
        string.Join("\n", css.Split('\n').Where(l => l.Length > 0 && !l.StartsWith("/*", StringComparison.Ordinal)));

    [Fact]
    public void Finds_the_blocks_beside_the_root_element_in_order()
    {
        var blocks = Find("<div class=\"card\"></div>\n<style scoped>.a{}</style>\n<style module lang=\"scss\">.b{}</style>\n<STYLE>.c{}</STYLE>");

        Assert.Equal(3, blocks.Count);
        Assert.Equal(StyleBlockKind.Scoped, blocks[0].Kind);
        Assert.False(blocks[0].IsScss);
        Assert.Equal(".a{}", blocks[0].Content);
        Assert.Equal(StyleBlockKind.Module, blocks[1].Kind);
        Assert.True(blocks[1].IsScss);
        Assert.Equal(StyleBlockKind.Global, blocks[2].Kind);
        Assert.Equal(".c{}", blocks[2].Content);
    }

    [Fact]
    public void A_style_element_inside_the_markup_is_not_a_block()
    {
        Assert.Empty(Find("<div><style>.inner{}</style><p>x</p></div>"));
        Assert.Single(Find("<div><section><style>.inner{}</style></section></div><style>.outer{}</style>"));
    }

    [Theory]
    [InlineData("<div>@foreach (var x in new List<int> { 1 }) { <span>@x</span> }</div>")]
    [InlineData("<div>@if (a < b) { <b>less</b> }</div>")]
    [InlineData("<div>@(a < b ? \"<x\" : \"y\")</div>")]
    [InlineData("<div>@{ var list = new List<string>(); }</div>")]
    [InlineData("<div>@* <span> <style>.no{}</style> *@</div>")]
    [InlineData("<div><!-- <span> --></div>")]
    [InlineData("<div><br><img src=\"a.png\"><input /><Child Text=\"a > b\" /></div>")]
    [InlineData("<div title='<span>'><script>if (a < b) {}</script><textarea><b></textarea></div>")]
    [InlineData("<div>@@media <i>x</i></div>")]
    public void Csharp_comments_void_and_raw_text_elements_keep_the_depth(string root)
    {
        var blocks = Find(root + "\n<style scoped>.ok{}</style>\n@code {\n    string Text = \"<style>\"; // <div>\n    /* <p> */ char c = '<';\n}");

        Assert.Single(blocks);
        Assert.Equal(".ok{}", blocks[0].Content);
    }

    [Fact]
    public void A_block_after_the_code_block_is_found_and_code_braces_in_strings_are_skipped()
    {
        var blocks = Find("<div></div>\n@code {\n    string s = \"}\";\n    string v = @\"a \"\" } b\";\n}\n<style>.after{}</style>");

        Assert.Equal(".after{}", Assert.Single(blocks).Content);
    }

    [Theory]
    [InlineData("<div></div><style scope>.a{}</style>", "'scope' isn't an attribute")]
    [InlineData("<div></div><style scoped module>.a{}</style>", "either scoped or module")]
    [InlineData("<div></div><style lang=\"less\">.a{}</style>", "lang=\"less\" isn't supported")]
    [InlineData("<div></div><style>.a{}", "no </style>")]
    public void A_block_that_cant_be_read_is_an_error_at_the_template(string template, string message)
    {
        var result = Run(template);

        var d = Assert.Single(result.Diagnostics);
        Assert.Contains(message, d.Message, StringComparison.Ordinal);
        Assert.Equal(Dir + "Card.nwui", d.File);
        Assert.Equal(1, d.Line);
        Assert.True(d.Code is "NWCS012" or "NWCS001", d.Code);
    }

    [Fact]
    public void A_scoped_block_gets_the_scope_attribute_and_keeps_its_class_names()
    {
        var result = Run("<article class=\"card\"><h3 class=\"title\">x</h3></article>\n<style scoped>\n.card { color: red; }\nh3 { margin: 0; }\n.card :deep(.note) { color: green; }\n:global(.dark) .title { color: white; }\n</style>");

        Assert.Empty(result.Diagnostics);
        Assert.Equal(
            $".card[{Attribute}]{{color: red;}}\nh3[{Attribute}]{{margin: 0;}}\n.card[{Attribute}] .note{{color: green;}}\n.dark .title[{Attribute}]{{color: white;}}",
            Rules(result.Css));
        Assert.Contains("/* Card.nwui <style scoped> */", result.Css);
        Assert.Equal(string.Empty, result.Code);
    }

    [Fact]
    public void A_module_block_renames_classes_and_shares_the_constants_with_a_side_file()
    {
        var alone = Run("<div class=\"@CardCss.Card\"></div>\n<style module lang=\"scss\">\n$c: red;\n.card { color: $c; &-title { margin: 0; } }\n</style>");

        Assert.Empty(alone.Diagnostics);
        Assert.Equal($".card-{Suffix}{{color: red;}}\n.card-title-{Suffix}{{margin: 0;}}", Rules(alone.Css));
        Assert.Contains($"public const string Card = \"card-{Suffix}\";", alone.Code);
        Assert.Contains($"public const string CardTitle = \"card-title-{Suffix}\";", alone.Code);
        Assert.Contains("from Card.nwui &lt;style module&gt;.", alone.Code);

        var both = Run("<div></div>\n<style module>.extra { color: blue; }</style>", new Dictionary<string, string> { ["Card.nwui.css"] = ".card { color: red; }" });

        Assert.Empty(both.Diagnostics);
        Assert.Contains($"public const string Card = \"card-{Suffix}\";", both.Code);
        Assert.Contains($"public const string Extra = \"extra-{Suffix}\";", both.Code);
        Assert.Contains("from Card.nwui.css.", both.Code);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(both.Code, "class CardCss"));
    }

    [Fact]
    public void A_plain_block_is_written_as_it_is_and_all_blocks_go_in_order()
    {
        var result = Run("<div></div>\n<style>body { margin: 0; } h1 { color: red; }</style>\n<style scoped>p { color: blue; }</style>");

        Assert.Empty(result.Diagnostics);
        Assert.Equal($"body{{margin: 0;}}\nh1{{color: red;}}\np[{Attribute}]{{color: blue;}}", Rules(result.Css));
    }

    [Fact]
    public void Errors_in_a_block_are_at_the_line_and_column_in_the_template()
    {
        var result = Run("<div></div>\n\n<style scoped>\n.ok { color: red; }\n  .bad { color: red;\n</style>");

        var d = Assert.Single(result.Diagnostics);
        Assert.Equal("NWCS001", d.Code);
        Assert.Equal(Dir + "Card.nwui", d.File);
        Assert.Equal(6, d.Line); // a missing '}' is reported where the block ends, the </style> line

        var import = Assert.Single(Run("<div></div>\n<style scoped>\n@import url(a.css);\n</style>").Diagnostics);
        Assert.Equal("NWCS002", import.Code);
        Assert.Equal(3, import.Line);
        Assert.Equal(1, import.Column);
    }

    [Fact]
    public void Without_the_hooks_blocks_are_not_read()
    {
        var result = Run("<div></div>\n<style scoped>.card { color: red; }</style>", styleBlocks: false);

        Assert.Empty(result.Diagnostics);
        Assert.Equal(string.Empty, result.Css);
    }

    [Fact]
    public void A_template_without_blocks_adds_nothing()
    {
        var result = Run("<div><p>no styles</p></div>");

        Assert.Empty(result.Diagnostics);
        Assert.Equal(string.Empty, result.Css);
        Assert.Equal(string.Empty, result.Code);
    }

    [Fact]
    public void The_tasks_find_the_scoped_templates_and_bundle_the_blocks()
    {
        var dir = Directory.CreateTempSubdirectory("nwcs-blocks-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "Widgets"));
            File.WriteAllText(Path.Combine(dir, "Card.nwui"), "<div class=\"card\"></div>\n<style scoped>.card { color: red; }</style>");
            File.WriteAllText(Path.Combine(dir, "Widgets", "Pill.nwui"), "<span></span>\n<style module>.pill { color: blue; }</style>");
            File.WriteAllText(Path.Combine(dir, "Plain.nwui"), "<p>no styles</p>");
            File.WriteAllText(Path.Combine(dir, "Broken.nwui"), "<p></p>\n<style scoped wrong>.x{}</style>");
            var templates = new[] { "Card.nwui", "Widgets/Pill.nwui", "Plain.nwui", "Broken.nwui" }
                .Select(t => (ITaskItem)new TaskItem(Path.Combine(dir, t), new Dictionary<string, string> { ["NwUiElementAttributes"] = "data-x" }))
                .ToArray();

            var find = new FindScopedTemplates { BuildEngine = new Engine(), Templates = templates.Append(new TaskItem(Path.Combine(dir, "Gone.nwui"))).ToArray(), ProjectDirectory = dir, AssemblyName = "App" };
            Assert.True(find.Execute());
            var scoped = Assert.Single(find.Scoped);
            Assert.Equal(Path.Combine(dir, "Card.nwui"), scoped.ItemSpec);
            Assert.Equal(StyleScope.Name("App", Path.Combine(dir, "Card.nwui"), dir), scoped.GetMetadata("ScopeAttribute"));
            Assert.Equal("data-x", scoped.GetMetadata("NwUiElementAttributes"));

            var engine = new Engine();
            var bundle = new BundleStyles
            {
                BuildEngine = engine,
                Templates = templates.Take(3).ToArray(),
                ProjectDirectory = dir,
                AssemblyName = "App",
                RootNamespace = "App",
                StyleBlocks = true,
                OutputFile = Path.Combine(dir, "out", "App.styles.css"),
                CodeFile = Path.Combine(dir, "out", "App.styles.g.cs"),
            };
            Assert.True(bundle.Execute(), string.Join("\n", engine.Errors));
            var css = File.ReadAllText(bundle.OutputFile);
            Assert.Contains($".card[{scoped.GetMetadata("ScopeAttribute")}]", css);
            Assert.Contains("/* Widgets/Pill.nwui <style module> */", css);
            Assert.Contains("namespace App.Widgets", File.ReadAllText(bundle.CodeFile));

            bundle.Templates = templates;
            Assert.False(bundle.Execute());
            Assert.Contains(engine.Errors, e => e.Contains("Broken.nwui", StringComparison.Ordinal) && e.Contains("NWCS012", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private sealed class Engine : IBuildEngine
    {
        public List<string> Errors { get; } = new();

        public bool ContinueOnError => false;
        public int LineNumberOfTaskNode => 0;
        public int ColumnNumberOfTaskNode => 0;
        public string ProjectFileOfTaskNode => string.Empty;

        public void LogErrorEvent(BuildErrorEventArgs e) => Errors.Add($"{e.File}({e.LineNumber},{e.ColumnNumber}): {e.Code}: {e.Message}");
        public void LogWarningEvent(BuildWarningEventArgs e) => Errors.Add($"warning {e.Code}: {e.Message}");
        public void LogMessageEvent(BuildMessageEventArgs e) { }
        public void LogCustomEvent(CustomBuildEventArgs e) { }
        public bool BuildProjectFile(string projectFileName, string[] targetNames, System.Collections.IDictionary globalProperties, System.Collections.IDictionary targetOutputs) => true;
    }
}
