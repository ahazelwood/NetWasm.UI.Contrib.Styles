using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using NetWasm.UI.Contrib;

namespace NetWasm.UI.Contrib.Styles.Sass.Tests;

/// <summary>
/// The real Dart Sass: downloaded once (pinned version, SHA-256 checked) into a cache folder for the tests, then run by
/// the CompileSass task, and its CSS bundled by NetWasm.UI.Contrib.Styles. Needs network access the first time.
/// </summary>
[Trait("Category", "DartSass")]
public class DartSassTests
{
    /// <summary>Shared by the tests and kept between runs, so Dart Sass is downloaded once per machine.</summary>
    private static readonly string Cache = Path.Combine(Path.GetTempPath(), "netwasm-ui-contrib-styles-sass-tests");

    private sealed class Project : IDisposable
    {
        public Project()
        {
            Dir = Directory.CreateTempSubdirectory("nwcs-sass-").FullName;
        }

        public string Dir { get; }

        public string Write(string relative, string text)
        {
            var path = Path.Combine(Dir, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
            return path;
        }

        public ITaskItem Side(string relative) =>
            new TaskItem(Path.Combine(Dir, relative.Replace('/', Path.DirectorySeparatorChar)), new Dictionary<string, string>
            {
                ["CompiledCss"] = Path.Combine("obj", "sass", Path.ChangeExtension(relative, ".css")),
            });

        public string Compiled(string relative) => File.ReadAllText(Path.Combine(Dir, "obj", "sass", Path.ChangeExtension(relative, ".css")));

        public void Dispose()
        {
            try
            {
                Directory.Delete(Dir, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static (bool Ok, Engine Engine) Compile(Project project, ITaskItem[] sides, ITaskItem[]? loadPaths = null)
    {
        var engine = new Engine();
        var task = new CompileSass
        {
            BuildEngine = engine,
            SideFiles = sides,
            LoadPaths = loadPaths ?? Array.Empty<ITaskItem>(),
            ProjectDirectory = project.Dir,
            Version = SetupTests.Version(),
            Archives = SetupTests.Archives().Select(a => (ITaskItem)new TaskItem(a.Platform, new Dictionary<string, string> { ["File"] = a.File, ["Sha256"] = a.Sha256 })).ToArray(),
            DownloadUrl = "https://github.com/sass/dart-sass/releases/download",
            CacheDirectory = Cache,
        };
        return (task.Execute(), engine);
    }

    [Fact]
    public void What_the_built_in_subset_rejects_compiles()
    {
        using var p = new Project();
        p.Write("Palette.nwui.scss", """
            @use "sass:map";
            @use "sass:math";

            $colors: (primary: #0060a0, danger: #b00020);

            @function rem($px) {
              @return math.div($px, 16px) * 1rem;
            }

            @each $name, $color in $colors {
              .btn-#{$name} { color: $color; padding: rem(8px); }
            }

            .palette {
              @if map.has-key($colors, primary) { border-color: map.get($colors, primary); } @else { border-color: black; }
              @for $i from 1 through 2 { &.gap-#{$i} { gap: $i * 4px; } }
            }
            """);

        var (ok, engine) = Compile(p, new[] { p.Side("Palette.nwui.scss") });
        Assert.True(ok, string.Join("\n", engine.Errors));
        var css = p.Compiled("Palette.nwui.scss");
        Assert.Contains(".btn-primary {", css);
        Assert.Contains(".btn-danger {", css);
        Assert.Contains("padding: 0.5rem;", css);
        Assert.Contains("border-color: #0060a0;", css);
        Assert.Contains(".palette.gap-2 {", css);
        Assert.Contains("gap: 8px;", css);
        Assert.DoesNotContain("@charset", css);
    }

    [Fact]
    public void An_error_in_a_partial_is_NWCS101_at_the_partial()
    {
        using var p = new Project();
        p.Write("_theme.scss", "$ok: 1px;\n.x { color: $nope; }\n");
        var side = p.Write("Card.nwui.scss", "@use \"theme\";\n.card { margin: 0; }\n");

        var (ok, engine) = Compile(p, new[] { p.Side("Card.nwui.scss") });
        Assert.False(ok, string.Join("\n", engine.Errors));
        var error = Assert.Single(engine.Diagnostics, d => d.Code == "NWCS101");
        Assert.Equal(Path.Combine(p.Dir, "_theme.scss"), error.File);
        Assert.Equal((2, 13), (error.Line, error.Column));
        Assert.Contains("Undefined variable", error.Message);
        Assert.False(File.Exists(Path.Combine(p.Dir, "obj", "sass", "Card.nwui.css")));
        Assert.True(File.Exists(side));
    }

    [Fact]
    public void Every_file_is_compiled_and_every_error_reported()
    {
        using var p = new Project();
        p.Write("A.nwui.scss", ".a {\n  color: red\n  margin: 0;\n}\n");
        p.Write("B.nwui.scss", ".b { color: blue; }\n");
        p.Write("C.nwui.scss", "@use \"missing\";\n");

        var (ok, engine) = Compile(p, new[] { p.Side("A.nwui.scss"), p.Side("B.nwui.scss"), p.Side("C.nwui.scss") });
        Assert.False(ok);
        var errors = engine.Diagnostics.Where(d => d.Code == "NWCS101").OrderBy(d => d.File).ToList();
        Assert.Equal(2, errors.Count);
        Assert.Equal(Path.Combine(p.Dir, "A.nwui.scss"), errors[0].File);
        Assert.Equal(Path.Combine(p.Dir, "C.nwui.scss"), errors[1].File);
        Assert.Equal((1, 1), (errors[1].Line, errors[1].Column));
        Assert.Contains("blue", p.Compiled("B.nwui.scss"));
    }

    [Fact]
    public void A_warn_is_NWCS102_and_the_build_goes_on()
    {
        using var p = new Project();
        p.Write("Card.nwui.scss", ".card {\n  @warn \"careful\";\n  color: red;\n}\n");

        var (ok, engine) = Compile(p, new[] { p.Side("Card.nwui.scss") });
        Assert.True(ok, string.Join("\n", engine.Errors));
        var warning = Assert.Single(engine.Diagnostics, d => d.Code == "NWCS102");
        Assert.Equal(Path.Combine(p.Dir, "Card.nwui.scss"), warning.File);
        Assert.Equal(2, warning.Line);
        Assert.Contains("careful", warning.Message);
    }

    [Fact]
    public void Load_paths_find_partials()
    {
        using var p = new Project();
        p.Write("styles/_tokens.scss", "$radius: 6px;\n");
        p.Write("Card.nwui.scss", "@use \"tokens\";\n.card { border-radius: tokens.$radius * 2; }\n");

        var (ok, engine) = Compile(p, new[] { p.Side("Card.nwui.scss") }, new ITaskItem[] { new TaskItem(Path.Combine(p.Dir, "styles")) });
        Assert.True(ok, string.Join("\n", engine.Errors));
        Assert.Contains("border-radius: 12px;", p.Compiled("Card.nwui.scss"));
    }

    [Fact]
    public void The_bundler_scopes_what_Sass_compiled()
    {
        using var p = new Project();
        p.Write("Palette.nwui", "<div></div>");
        p.Write("Palette.nwui.scss", "$sizes: (sm: 4px, lg: 8px);\n@each $k, $v in $sizes { .pad-#{$k} { padding: $v; } }\n");

        var sides = new[] { p.Side("Palette.nwui.scss") };
        var (ok, engine) = Compile(p, sides);
        Assert.True(ok, string.Join("\n", engine.Errors));

        var bundle = new BundleStyles
        {
            BuildEngine = engine,
            Templates = new ITaskItem[] { new TaskItem(Path.Combine(p.Dir, "Palette.nwui")) },
            SideFiles = sides,
            ProjectDirectory = p.Dir,
            AssemblyName = "App",
            RootNamespace = "App",
            OutputFile = Path.Combine(p.Dir, "obj", "App.styles.css"),
            CodeFile = Path.Combine(p.Dir, "obj", "App.styles.g.cs"),
        };
        Assert.True(bundle.Execute(), string.Join("\n", engine.Errors));
        var css = File.ReadAllText(bundle.OutputFile);
        var code = File.ReadAllText(bundle.CodeFile);
        Assert.Matches(@"\.pad-sm-[0-9a-z]{8}\{", css);
        Assert.Contains("/* Palette.nwui.scss */", css);
        Assert.Contains("public const string PadLg = \"pad-lg-", code);
    }

    internal sealed class Engine : IBuildEngine
    {
        public List<(string Code, string? File, int Line, int Column, string Message)> Diagnostics { get; } = new();

        public IEnumerable<string> Errors => Diagnostics.Select(d => $"{d.File}({d.Line},{d.Column}): {d.Code}: {d.Message}");

        public bool ContinueOnError => false;
        public int LineNumberOfTaskNode => 0;
        public int ColumnNumberOfTaskNode => 0;
        public string ProjectFileOfTaskNode => string.Empty;

        public void LogErrorEvent(BuildErrorEventArgs e) => Diagnostics.Add((e.Code, e.File, e.LineNumber, e.ColumnNumber, e.Message!));
        public void LogWarningEvent(BuildWarningEventArgs e) => Diagnostics.Add((e.Code, e.File, e.LineNumber, e.ColumnNumber, e.Message!));
        public void LogMessageEvent(BuildMessageEventArgs e) { }
        public void LogCustomEvent(CustomBuildEventArgs e) { }
        public bool BuildProjectFile(string projectFileName, string[] targetNames, System.Collections.IDictionary globalProperties, System.Collections.IDictionary targetOutputs) => true;
    }
}
