using System.Collections;
using Microsoft.Build.Framework;
using NetWasm.UI.Contrib;

namespace NetWasm.UI.Contrib.Styles.Targets.Tests;

/// <summary>The command line, error mapping and output writing of the LightningCss task, without running it.</summary>
public class TaskTests
{
    private static readonly string Dir = Path.Combine(Path.GetPathRoot(Environment.CurrentDirectory)!, "p") + Path.DirectorySeparatorChar;

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("chrome >= 100, safari 15", "\"chrome >= 100, safari 15\"")]
    [InlineData("a\"b", "\"a\\\"b\"")]
    [InlineData(@"C:\a b\", "\"C:\\a b\\\\\"")]
    [InlineData(@"C:\a\b", @"C:\a\b")]
    [InlineData("", "\"\"")]
    public void Arguments_are_quoted_for_the_command_line(string arg, string expected)
    {
        Assert.Equal(expected, LightningCss.Quote(arg));
    }

    [Fact]
    public void The_command_line_has_the_query_minify_output_and_input()
    {
        Assert.Equal("--targets \">= 1%, not dead\" --minify -o out.css \"in put.css\"", LightningCss.Arguments(" >= 1%, not dead ", true, "in put.css", "out.css"));
        Assert.Equal("-o out.css in.css", LightningCss.Arguments("", false, "in.css", "out.css"));
    }

    private const string Bundle = "/* Card.nwui.css */\n.card-x{color: red;}\n/* Pages/Panel.nwui.css */\n.panel-y{color: red;}\n.panel-y:bad(){color: red;}\n";

    private static TargetsDiagnostic Map(string output, string browsers = "defaults") =>
        LightningCssErrors.Map(output, Dir + "obj/bundle/App.styles.css", Bundle, Dir, Dir + "App.csproj", browsers);

    // What the command line prints: it panics with the Debug form of the error (paths escaped, lines from 0).
    private static string Panic(string value) =>
        "\nthread 'main' (9660) panicked at src\\main.rs:196:45:\ncalled `Result::unwrap()` on an `Err` value: " + value +
        "\nnote: run with `RUST_BACKTRACE=1` environment variable to display a backtrace\n";

    private static string At(int line, int column) =>
        $"loc: Some(ErrorLocation {{ filename: \"{(@"\\?\" + Dir + "obj/bundle/App.styles.css").Replace("\\", "\\\\")}\", line: {line}, column: {column} }})";

    [Fact]
    public void A_stylesheet_error_is_reported_on_the_side_stylesheet_it_came_from()
    {
        var d = Map(Panic("Error { kind: UnexpectedToken(Ident(\"foo\")), " + At(4, 9) + " }"));
        Assert.Equal("NWCS101", d.Code);
        Assert.Equal(Path.GetFullPath(Dir + "Pages/Panel.nwui.css"), d.File);
        Assert.Contains("UnexpectedToken(Ident(\"foo\"))", d.Message);
        Assert.Contains("App.styles.css:5:9", d.Message);
        Assert.Contains(".panel-y:bad(){color: red;}", d.Message);

        d = Map(Panic("Error { kind: InvalidMediaQuery, " + At(1, 1) + " }"));
        Assert.Equal(Path.GetFullPath(Dir + "Card.nwui.css"), d.File);
        Assert.Contains("InvalidMediaQuery", d.Message);
    }

    [Fact]
    public void An_error_in_a_style_block_is_reported_on_its_template()
    {
        const string bundle = "/* Widgets/Card.nwui <style scoped> */\n.card[nw-x]:bad(){color: red;}\n";
        var d = LightningCssErrors.Map(
            Panic("Error { kind: UnexpectedToken(Ident(\"bad\")), " + At(1, 12) + " }"),
            Dir + "obj/bundle/App.styles.css",
            bundle,
            Dir,
            Dir + "App.csproj",
            "defaults");

        Assert.Equal("NWCS101", d.Code);
        Assert.Equal(Path.GetFullPath(Dir + "Widgets/Card.nwui"), d.File);
        Assert.Contains(".card[nw-x]:bad(){color: red;}", d.Message);
    }

    [Theory]
    [InlineData("BrowserNotFound(\"nonsense\")")]
    [InlineData("UnknownBrowserVersion(\"chrome\", \"9999\")")]
    [InlineData("Nom(\" or\")")]
    [InlineData("UnknownQuery(\",\")")]
    public void A_browsers_query_error_is_reported_on_the_project(string value)
    {
        var d = Map(Panic(value), "nonsense");
        Assert.Equal("NWCS102", d.Code);
        Assert.Equal(Dir + "App.csproj", d.File);
        Assert.Contains("NetWasmUIContribStylesBrowsers", d.Message);
        Assert.Contains("'nonsense'", d.Message);
        Assert.Contains(value, d.Message);
    }

    [Fact]
    public void Anything_else_is_reported_as_it_is()
    {
        var d = Map(Panic("Os { code: 2, kind: NotFound, message: \"The system cannot find the file specified.\" }"));
        Assert.Equal("NWCS105", d.Code);
        Assert.Contains("NotFound", d.Message);
        d = Map("Segmentation fault");
        Assert.Equal("NWCS105", d.Code);
        Assert.Contains("Segmentation fault", d.Message);
        Assert.Equal("NWCS105", Map("").Code);
    }

    [Fact]
    public void Unchanged_output_keeps_its_content_and_gets_a_new_time()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "sub", "a.css");
        LightningCss.WriteIfChanged(path, ".a{}");
        var old = DateTime.UtcNow.AddHours(-1);
        File.SetLastWriteTimeUtc(path, old);
        LightningCss.WriteIfChanged(path, ".a{}");
        Assert.True(File.GetLastWriteTimeUtc(path) > old);
        Assert.Equal(".a{}", File.ReadAllText(path));
        LightningCss.WriteIfChanged(path, ".b{}");
        Assert.Equal(".b{}", File.ReadAllText(path));
    }

    [Fact]
    public void An_empty_bundle_is_copied_without_running_anything()
    {
        using var dir = new TempDir();
        var input = Path.Combine(dir.Path, "in.css");
        File.WriteAllText(input, "");
        var engine = new Engine();
        var task = new LightningCss { BuildEngine = engine, InputFile = input, OutputFile = Path.Combine(dir.Path, "out.css"), ProjectDirectory = dir.Path, Executable = Path.Combine(dir.Path, "missing") };
        Assert.True(task.Execute());
        Assert.Equal("", File.ReadAllText(task.OutputFile));
    }

    [Fact]
    public void A_missing_binary_of_your_own_is_NWCS103()
    {
        using var dir = new TempDir();
        var input = Path.Combine(dir.Path, "in.css");
        File.WriteAllText(input, ".a{color:red}");
        var engine = new Engine();
        var task = new LightningCss { BuildEngine = engine, InputFile = input, OutputFile = Path.Combine(dir.Path, "out.css"), ProjectDirectory = dir.Path, ProjectFile = "App.csproj", Executable = Path.Combine(dir.Path, "missing") };
        Assert.False(task.Execute());
        var e = Assert.Single(engine.Errors);
        Assert.Equal("NWCS103", e.Code);
        Assert.Equal("App.csproj", e.File);
        Assert.False(File.Exists(task.OutputFile));
    }
}

/// <summary>Collects what a task logs.</summary>
internal sealed class Engine : IBuildEngine
{
    public List<BuildErrorEventArgs> Errors { get; } = new();
    public List<BuildWarningEventArgs> Warnings { get; } = new();
    public List<string> Messages { get; } = new();

    public bool ContinueOnError => false;
    public int LineNumberOfTaskNode => 0;
    public int ColumnNumberOfTaskNode => 0;
    public string ProjectFileOfTaskNode => "test.proj";

    public bool BuildProjectFile(string projectFileName, string[] targetNames, IDictionary globalProperties, IDictionary targetOutputs) => false;
    public void LogCustomEvent(CustomBuildEventArgs e) { }
    public void LogErrorEvent(BuildErrorEventArgs e) => Errors.Add(e);
    public void LogMessageEvent(BuildMessageEventArgs e) => Messages.Add(e.Message ?? "");
    public void LogWarningEvent(BuildWarningEventArgs e) => Warnings.Add(e);
}
