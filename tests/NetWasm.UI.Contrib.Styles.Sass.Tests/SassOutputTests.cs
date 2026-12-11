using NetWasm.UI.Contrib;

namespace NetWasm.UI.Contrib.Styles.Sass.Tests;

/// <summary>Sass's stderr (run with --no-color --no-unicode) read into errors and warnings with file, line and column.</summary>
public class SassOutputTests
{
    private static readonly string Dir = Path.Combine(Path.GetPathRoot(Environment.CurrentDirectory)!, "p");

    private static string At(params string[] parts) => Path.GetFullPath(Path.Combine(new[] { Dir }.Concat(parts).ToArray()));

    [Fact]
    public void An_error_is_at_the_first_frame()
    {
        const string stderr = """
            Error: Undefined variable.
              ,
            2 |   color: $nope;
              |          ^^^^^
              '
              Card.nwui.scss 2:10  root stylesheet
            """;
        var m = Assert.Single(SassOutput.Parse(stderr, Dir));
        Assert.Equal(SassMessageKind.Error, m.Kind);
        Assert.Equal("Undefined variable.", m.Message);
        Assert.Equal(At("Card.nwui.scss"), m.File);
        Assert.Equal((2, 10), (m.Line, m.Column));
    }

    [Fact]
    public void An_error_in_a_partial_is_at_the_partial()
    {
        const string stderr = """
            Error: Undefined mixin.
              ,
            3 |   @include missing;
              |   ^^^^^^^^^^^^^^^^
              '
              styles/_theme.scss 3:3   @use
              Pages/Panel.nwui.scss 1:1  root stylesheet
            """;
        var m = Assert.Single(SassOutput.Parse(stderr, Dir));
        Assert.Equal(At("styles", "_theme.scss"), m.File);
        Assert.Equal((3, 3), (m.Line, m.Column));
    }

    [Fact]
    public void Several_files_give_several_errors()
    {
        const string stderr = """
            Error: expected "{".
              ,
            1 | .a
              |   ^
              '
              A.nwui.scss 1:3  root stylesheet
            Error: Can't find stylesheet to import.
              ,
            1 | @use "missing";
              | ^^^^^^^^^^^^^^
              '
              B.nwui.scss 1:1  root stylesheet
            """;
        var all = SassOutput.Parse(stderr, Dir);
        Assert.Equal(2, all.Count);
        Assert.Equal("expected \"{\".", all[0].Message);
        Assert.Equal(At("B.nwui.scss"), all[1].File);
        Assert.Equal("Can't find stylesheet to import.", all[1].Message);
    }

    [Fact]
    public void A_warn_is_a_warning()
    {
        const string stderr = """
            WARNING: Careful: $size is 0.
                Card.nwui.scss 4:3  root stylesheet

            """;
        var m = Assert.Single(SassOutput.Parse(stderr, Dir));
        Assert.Equal(SassMessageKind.Warning, m.Kind);
        Assert.Equal("Careful: $size is 0.", m.Message);
        Assert.Equal((4, 3), (m.Line, m.Column));
    }

    [Fact]
    public void A_deprecation_is_a_warning_without_its_link()
    {
        const string stderr = """
            Deprecation Warning [global-builtin]: Global built-in functions are deprecated and will be removed in Dart Sass 3.0.0.
            Use color.adjust instead.

            More info and automated migrator: https://sass-lang.com/d/import

              ,
            6 | .y { color: darken(#888, 10%); }
              |             ^^^^^^^^^^^^^^^^^
              '
                Card.nwui.scss 6:13  root stylesheet

            """;
        var m = Assert.Single(SassOutput.Parse(stderr, Dir));
        Assert.Equal(SassMessageKind.Warning, m.Kind);
        Assert.Equal("Deprecation: Global built-in functions are deprecated and will be removed in Dart Sass 3.0.0. Use color.adjust instead.", m.Message);
        Assert.Equal((6, 13), (m.Line, m.Column));
    }

    [Fact]
    public void A_snippet_line_that_looks_like_a_frame_is_not_one()
    {
        const string stderr = """
            Error: Expected expression.
              ,
            7 |   grid-area: a 1:2  b;
              |              ^
              '
              Card.nwui.scss 7:14  root stylesheet
            """;
        var m = Assert.Single(SassOutput.Parse(stderr, Dir));
        Assert.Equal((7, 14), (m.Line, m.Column));
        Assert.Equal(At("Card.nwui.scss"), m.File);
    }

    [Fact]
    public void A_debug_line_is_a_message_at_its_line()
    {
        var m = Assert.Single(SassOutput.Parse("Card.nwui.scss:3 DEBUG: 16px\n", Dir));
        Assert.Equal(SassMessageKind.Debug, m.Kind);
        Assert.Equal("16px", m.Message);
        Assert.Equal(3, m.Line);
    }

    [Fact]
    public void An_error_without_a_frame_has_no_location()
    {
        var m = Assert.Single(SassOutput.Parse("Error: Cannot open file: missing.scss\n", Dir));
        Assert.Equal(SassMessageKind.Error, m.Kind);
        Assert.Null(m.File);
        Assert.Equal("Cannot open file: missing.scss", m.Message);
    }

    [Fact]
    public void Paths_may_be_absolute_or_file_urls()
    {
        var absolute = At("lib", "_x.scss");
        Assert.Equal(absolute, SassOutput.FullPath(absolute, Dir));
        Assert.Equal(absolute, SassOutput.FullPath(new Uri(absolute).AbsoluteUri, Dir));
        Assert.Equal(absolute, SassOutput.FullPath("lib/_x.scss", Dir));
    }

    [Fact]
    public void Unicode_borders_are_read_too()
    {
        const string stderr = "Error: Undefined variable.\n  ╷\n2 │   color: $nope;\n  │          ^^^^^\n  ╵\n  Card.nwui.scss 2:10  root stylesheet\n";
        var m = Assert.Single(SassOutput.Parse(stderr, Dir));
        Assert.Equal((2, 10), (m.Line, m.Column));
    }
}
