using NetWasm.UI.Contrib;

namespace NetWasm.UI.Contrib.Styles.Targets.Tests;

/// <summary>
/// The task with the real, pinned Lightning CSS for this machine: downloaded once (checked against both hashes) into
/// the test output folder, then run on bundles like the ones NetWasm.UI.Contrib.Styles writes.
/// </summary>
public class LightningCssTests
{
    private static readonly string Cache = Path.Combine(AppContext.BaseDirectory, "lightningcss-cache");

    private const string Old = "chrome 100, firefox 100, safari 15";

    private static (bool Ok, string Css, Engine Engine, TempDir Dir) Run(string bundle, string browsers, bool minify = false)
    {
        var dir = new TempDir();
        var input = Path.Combine(dir.Path, "obj", "bundle", "App.styles.css");
        Directory.CreateDirectory(Path.GetDirectoryName(input)!);
        File.WriteAllText(input, bundle);
        var engine = new Engine();
        var task = new LightningCss
        {
            BuildEngine = engine,
            InputFile = input,
            OutputFile = Path.Combine(dir.Path, "obj", "App.styles.css"),
            Browsers = browsers,
            Minify = minify,
            CacheDirectory = Cache,
            ProjectDirectory = dir.Path,
            ProjectFile = Path.Combine(dir.Path, "App.csproj"),
        };
        var ok = task.Execute();
        var css = File.Exists(task.OutputFile) ? File.ReadAllText(task.OutputFile) : "";
        Assert.False(File.Exists(task.OutputFile + ".tmp"));
        return (ok, css, engine, dir);
    }

    private static string Ok(string bundle, string browsers, bool minify = false)
    {
        var (ok, css, engine, dir) = Run(bundle, browsers, minify);
        using (dir)
        {
            Assert.Empty(engine.Errors);
            Assert.True(ok);
            return css;
        }
    }

    [Fact]
    public void The_pinned_binary_is_cached_by_version_and_platform()
    {
        Ok("/* A.nwui.css */\n.a-x{color: red;}\n", "");
        var build = LightningCssRelease.ForThisMachine()!;
        var binary = Path.Combine(Cache, LightningCssRelease.Version, build.Platform, build.BinaryName);
        Assert.True(File.Exists(binary));
        LightningCssInstaller.Verify(binary, build);
    }

    [Fact]
    public void Nesting_is_lowered_for_browsers_without_it()
    {
        var css = Ok("/* Card.nwui.css */\n.card-x{color: red;&:hover{color: blue;}h2{margin: 0;}.title-x{margin: 1px;}}\n", Old);
        Assert.DoesNotContain("&", css);
        Assert.Contains(".card-x:hover", css);
        Assert.Contains(".card-x h2", css);
        Assert.Contains(".card-x .title-x", css);
    }

    [Fact]
    public void Nesting_is_kept_for_the_browsers_NwUi_runs_in()
    {
        var css = Ok("/* Card.nwui.css */\n.card-x{color: red;&:hover{color: blue;}}\n", "chrome >= 137, edge >= 137, firefox >= 131, safari >= 18.4, ios_saf >= 18.4");
        Assert.Contains("&:hover", css);
    }

    [Fact]
    public void Modern_colours_get_fallbacks()
    {
        var css = Ok("/* Card.nwui.css */\n.card-x{color: oklch(50% 0.2 30);background: color-mix(in srgb, red 50%, blue);}\n", Old);
        Assert.DoesNotContain("color-mix", css);
        // A colour old browsers read comes first; oklch() may follow for the ones that have it.
        var color = css.IndexOf("color:", StringComparison.Ordinal);
        Assert.True(color >= 0);
        Assert.DoesNotContain("oklch", css.Substring(color, css.IndexOf(';', color) - color));
    }

    [Fact]
    public void Vendor_prefixes_are_added()
    {
        var css = Ok("/* Card.nwui.css */\n.card-x{user-select: none;}\n", Old);
        Assert.Contains("-webkit-user-select: none", css);
        Assert.Contains("user-select: none", css.Replace("-webkit-user-select", ""));
    }

    [Fact]
    public void Minified_output_is_one_line()
    {
        var css = Ok("/* Card.nwui.css */\n.card-x {\n  color: red;\n}\n/* Badge.nwui.css */\n.badge-y {\n  color: #ffffff;\n}\n", Old, minify: true);
        Assert.Equal(".card-x{color:red}.badge-y{color:#fff}", css.Trim());
    }

    [Fact]
    public void A_bad_browsers_query_is_NWCS102_on_the_project()
    {
        var (ok, _, engine, dir) = Run("/* Card.nwui.css */\n.card-x{color: red;}\n", "nonsense browsers 12");
        using (dir)
        {
            Assert.False(ok);
            var e = Assert.Single(engine.Errors);
            Assert.Equal("NWCS102", e.Code);
            Assert.Equal(Path.Combine(dir.Path, "App.csproj"), e.File);
            Assert.False(File.Exists(Path.Combine(dir.Path, "obj", "App.styles.css")));
        }
    }

    [Fact]
    public void A_stylesheet_Lightning_CSS_rejects_is_NWCS101_on_its_side_stylesheet()
    {
        // The bundler checks syntax first, so this is rare: here a selector Lightning CSS doesn't accept.
        var (ok, _, engine, dir) = Run("/* Card.nwui.css */\n.card-x{color: red;}\n/* Pages/Panel.nwui.css */\n.panel-y:nth-child(foo){color: red;}\n", Old);
        using (dir)
        {
            Assert.False(ok);
            var e = Assert.Single(engine.Errors);
            Assert.Equal("NWCS101", e.Code);
            Assert.Equal(Path.Combine(dir.Path, "Pages", "Panel.nwui.css"), e.File);
            Assert.Contains("App.styles.css:4:", e.Message);
        }
    }
}
