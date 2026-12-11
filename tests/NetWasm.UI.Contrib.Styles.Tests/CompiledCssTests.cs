using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using NetWasm.UI.Contrib;

namespace NetWasm.UI.Contrib.Styles.Tests;

/// <summary>
/// The hand-over to a package that compiles side files itself (NetWasm.UI.Contrib.Styles.Sass): a side file's
/// <c>CompiledCss</c> is bundled as plain CSS in place of the side file.
/// </summary>
public class CompiledCssTests
{
    private static readonly string Dir = Path.Combine(Path.GetPathRoot(Environment.CurrentDirectory)!, "p") + Path.DirectorySeparatorChar;

    private static StyleBundler.Result Bundle(string sideText, string compiledPath)
    {
        var side = Dir + "Card.nwui.scss";
        return StyleBundler.Bundle(
            new[] { (Dir + "Card.nwui", "<div></div>") },
            new[] { (side, sideText) },
            "App",
            Dir,
            "App",
            Array.Empty<string>(),
            _ => null,
            new Dictionary<string, string> { [side] = compiledPath });
    }

    [Fact]
    public void Compiled_css_is_bundled_as_css_and_labelled_with_the_side_file()
    {
        // Sass's expanded output: what the built-in subset would reject (a map, @each) is already gone.
        var result = Bundle(".btn-primary {\n  color: #00f;\n}\n\n.btn-danger {\n  color: #f00;\n}\n", Dir + "obj/Card.nwui.css");
        Assert.Empty(result.Diagnostics);
        var suffix = StyleScope.Suffix("App", Dir + "Card.nwui", Dir);
        Assert.StartsWith("/* Card.nwui.scss */\n", result.Css);
        Assert.Contains(".btn-primary-" + suffix, result.Css);
        Assert.Contains("public const string BtnDanger = \"btn-danger-" + suffix + "\";", result.Code);
        Assert.Contains("from Card.nwui.scss.", result.Code);
    }

    [Fact]
    public void A_compiled_file_is_not_compiled_again_by_the_built_in_scss()
    {
        // As CSS, '$x' is just a value; the built-in SCSS would call it an undefined variable (NWCS006).
        var result = Bundle(".a {\n  grid-area: $x;\n}\n", Dir + "obj/Card.nwui.css");
        Assert.Empty(result.Diagnostics);
        Assert.Contains("$x", result.Css);
    }

    [Fact]
    public void Errors_in_compiled_css_are_at_the_compiled_file_and_name_the_side_file()
    {
        var compiled = Dir + "obj" + Path.DirectorySeparatorChar + "Card.nwui.css";
        var d = Assert.Single(Bundle(".a {\n  color: red;\n}\n\nh2 {\n  margin: 0;\n}\n", compiled).Diagnostics);
        Assert.Equal("NWCS009", d.Code);
        Assert.Equal(compiled, d.File);
        Assert.Equal(5, d.Line);
        Assert.EndsWith("(in the CSS compiled from Card.nwui.scss)", d.Message);
    }

    [Fact]
    public void The_task_reads_CompiledCss_and_leaves_other_side_files_as_they_are()
    {
        var dir = Directory.CreateTempSubdirectory("nwcs-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "Card.nwui"), "<div></div>");
            File.WriteAllText(Path.Combine(dir, "Card.nwui.scss"), "@if true { .never { color: red; } }");
            File.WriteAllText(Path.Combine(dir, "Badge.nwui"), "<span></span>");
            File.WriteAllText(Path.Combine(dir, "Badge.nwui.css"), ".badge { color: blue; }");
            Directory.CreateDirectory(Path.Combine(dir, "obj"));
            File.WriteAllText(Path.Combine(dir, "obj", "Card.nwui.css"), ".card {\n  color: green;\n}\n");

            var engine = new Engine();
            var task = new BundleStyles
            {
                BuildEngine = engine,
                Templates = new ITaskItem[] { new TaskItem(Path.Combine(dir, "Card.nwui")), new TaskItem(Path.Combine(dir, "Badge.nwui")) },
                SideFiles = new ITaskItem[]
                {
                    new TaskItem(Path.Combine(dir, "Card.nwui.scss"), new Dictionary<string, string> { ["CompiledCss"] = "obj/Card.nwui.css" }),
                    new TaskItem(Path.Combine(dir, "Badge.nwui.css")),
                },
                ProjectDirectory = dir,
                AssemblyName = "App",
                RootNamespace = "App",
                OutputFile = Path.Combine(dir, "out", "App.styles.css"),
                CodeFile = Path.Combine(dir, "out", "App.styles.g.cs"),
            };

            Assert.True(task.Execute(), string.Join("\n", engine.Errors));
            var css = File.ReadAllText(task.OutputFile);
            Assert.Contains("/* Card.nwui.scss */", css);
            Assert.Contains(".card-", css);
            Assert.DoesNotContain("never", css);
            Assert.Contains(".badge-", css);

            // A CompiledCss that isn't there is an error at the side file.
            File.Delete(Path.Combine(dir, "obj", "Card.nwui.css"));
            engine.Errors.Clear();
            Assert.False(task.Execute());
            Assert.Contains(engine.Errors, e => e.Contains("Card.nwui.scss", StringComparison.Ordinal) && e.Contains("doesn't exist", StringComparison.Ordinal));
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
