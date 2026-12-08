using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NetWasm.UI.Contrib.Styles;

/// <summary>
/// A subset of SCSS, compiled in managed code: <c>//</c> comments, variables, nesting (flattened as Sass does, with
/// <c>&amp;-suffix</c>), mixins with <c>@content</c>, <c>@use</c> and <c>@import</c> of partials, <c>#{…}</c> interpolation,
/// <c>mix()</c> and two-argument <c>rgba()</c>. What it supports follows Sass's semantics; anything else (control flow,
/// functions, <c>@extend</c>, maps, arithmetic, built-in modules) is an error that names the feature, never different
/// output.
/// </summary>
internal sealed class ScssCompiler
{
    // At-rules whose blocks hold style rules: inside a rule they bubble up, wrapping the parent selector.
    private static readonly HashSet<string> GroupingRules = new(System.StringComparer.Ordinal)
    {
        "media", "supports", "container", "layer", "scope", "starting-style", "document",
    };

    private static readonly Dictionary<string, string> Unsupported = new(System.StringComparer.Ordinal)
    {
        ["if"] = "@if", ["else"] = "@else", ["each"] = "@each", ["for"] = "@for", ["while"] = "@while",
        ["function"] = "@function", ["return"] = "@return", ["extend"] = "@extend", ["at-root"] = "@at-root",
        ["forward"] = "@forward", ["debug"] = "@debug", ["warn"] = "@warn", ["error"] = "@error",
    };

    // Sass functions that aren't CSS: an error rather than passing them to the browser.
    private static readonly HashSet<string> SassFunctions = new(System.StringComparer.OrdinalIgnoreCase)
    {
        "darken", "lighten", "saturate", "desaturate", "adjust-hue", "adjust-color", "scale-color", "change-color",
        "complement", "opacify", "fade-in", "transparentize", "fade-out", "percentage", "map-get", "map-merge",
        "map-keys", "map-values", "map-has-key", "map-remove", "nth", "length", "join", "append", "index", "zip",
        "str-index", "str-insert", "str-length", "str-slice", "to-upper-case", "to-lower-case", "quote", "unquote",
        "type-of", "inspect", "unit", "unitless", "comparable", "random", "variable-exists", "global-variable-exists",
        "mixin-exists", "function-exists", "call", "get-function", "unique-id", "if", "set-nth", "list-separator",
        "is-bracketed", "selector-nest", "selector-append", "selector-replace", "selector-unify", "simple-selectors",
        "selector-parse", "is-superselector", "ie-hex-str", "adjust", "scale", "red", "green", "blue", "hue",
        "saturation", "lightness", "whiteness", "blackness",
    };

    private static readonly HashSet<string> SassModules = new(System.StringComparer.Ordinal)
    {
        "math", "color", "map", "list", "string", "meta", "selector",
    };

    // Functions whose arguments are CSS math: a variable next to an operator is fine there.
    private static readonly HashSet<string> CssMath = new(System.StringComparer.OrdinalIgnoreCase)
    {
        "calc", "min", "max", "clamp", "round", "mod", "rem", "sin", "cos", "tan", "asin", "acos", "atan", "atan2",
        "pow", "sqrt", "hypot", "log", "exp", "abs", "sign",
    };

    private readonly IReadOnlyList<string> loadPaths;
    private readonly System.Func<string, string?> readFile;
    private readonly Dictionary<string, Env> modules = new(System.StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> loading = new(System.StringComparer.OrdinalIgnoreCase);

    private ScssCompiler(IReadOnlyList<string> loadPaths, System.Func<string, string?> readFile)
    {
        this.loadPaths = loadPaths;
        this.readFile = readFile;
    }

    /// <summary>Compiles parsed SCSS (<see cref="CssParser"/> in SCSS mode) into plain CSS nodes.</summary>
    /// <param name="loadPaths">Extra folders for <c>@use</c> and <c>@import</c>, after the importing file's own folder.</param>
    /// <param name="readFile">Reads a file, or returns null when it doesn't exist.</param>
    public static List<CssNode> Compile(List<CssNode> nodes, IReadOnlyList<string> loadPaths, System.Func<string, string?> readFile)
    {
        var compiler = new ScssCompiler(loadPaths, readFile);
        var output = new List<CssNode>();
        compiler.Process(nodes, new Env(null), new Ctx(output, null, null, false, null));
        return output;
    }

    private sealed class Env
    {
        public Env(Env? parent) => Parent = parent;

        public Env? Parent { get; }
        public Dictionary<string, string> Vars { get; } = new(System.StringComparer.Ordinal);
        public Dictionary<string, Mixin> Mixins { get; } = new(System.StringComparer.Ordinal);

        /// <summary>Modules loaded with <c>@use … as ns</c> (on a file's root environment).</summary>
        public Dictionary<string, Env> Modules { get; } = new(System.StringComparer.Ordinal);

        public Env Root => Parent?.Root ?? this;

        public bool TryGet(string name, out string value)
        {
            for (var e = this; e is not null; e = e.Parent)
            {
                if (e.Vars.TryGetValue(name, out value!))
                {
                    return true;
                }
            }

            value = string.Empty;
            return false;
        }

        public Mixin? FindMixin(string name)
        {
            for (var e = this; e is not null; e = e.Parent)
            {
                if (e.Mixins.TryGetValue(name, out var m))
                {
                    return m;
                }
            }

            return null;
        }

        public Env? FindModule(string name)
        {
            for (var e = this; e is not null; e = e.Parent)
            {
                if (e.Modules.TryGetValue(name, out var m))
                {
                    return m;
                }
            }

            return null;
        }
    }

    private sealed class Mixin
    {
        public Mixin(List<(string Name, string? Default)> parameters, List<CssNode> body, Env closure)
        {
            Parameters = parameters;
            Body = body;
            Closure = closure;
        }

        public List<(string Name, string? Default)> Parameters { get; }
        public List<CssNode> Body { get; }
        public Env Closure { get; }
    }

    /// <summary>Where output goes while compiling a block.</summary>
    private sealed class Ctx
    {
        public Ctx(List<CssNode> output, List<string>? parents, CssRule? rule, bool structured, (List<CssNode> Body, Env Env, Ctx? Outer)? content)
        {
            Output = output;
            Parents = parents;
            Rule = rule;
            Structured = structured;
            Content = content;
        }

        /// <summary>The flat list rules are added to: the stylesheet, or an at-rule's block.</summary>
        public List<CssNode> Output { get; }

        /// <summary>The resolved selectors of the enclosing rule; null outside rules.</summary>
        public List<string>? Parents { get; }

        /// <summary>The output rule that receives declarations written in the enclosing rule.</summary>
        public CssRule? Rule { get; }

        /// <summary>Inside <c>@keyframes</c>, <c>@font-face</c> and the like: blocks are kept as written.</summary>
        public bool Structured { get; }

        /// <summary>The <c>@include</c> block that <c>@content</c> in the running mixin stands for.</summary>
        public (List<CssNode> Body, Env Env, Ctx? Outer)? Content { get; }

        public Ctx With(List<CssNode>? output = null, List<string>? parents = null, CssRule? rule = null) =>
            new(output ?? Output, parents ?? Parents, rule ?? Rule, Structured, Content);
    }

    private void Process(List<CssNode> nodes, Env env, Ctx ctx)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case CssDeclaration d:
                    Declaration(d, env, ctx);
                    break;
                case CssRule r:
                    Rule(r, env, ctx);
                    break;
                case CssAtRule a:
                    AtRule(a, env, ctx);
                    break;
            }
        }
    }

    private void Declaration(CssDeclaration d, Env env, Ctx ctx)
    {
        var text = d.Text;
        if (text.StartsWith("$", System.StringComparison.Ordinal))
        {
            Assign(d, env);
            return;
        }

        var colon = IndexOutsideInterpolation(text, ':');
        if (colon <= 0)
        {
            throw Error("NWCS001", $"Expected a declaration ('property: value'), found '{Short(text)}'.", d);
        }

        var name = Interpolate(text.Substring(0, colon).Trim(), env, d);
        var rawValue = text.Substring(colon + 1).Trim();

        // Like Sass, a custom property's value is CSS as written: only #{…} is evaluated.
        var value = name.StartsWith("--", System.StringComparison.Ordinal) ? Interpolate(rawValue, env, d) : Evaluate(rawValue, env, d);
        var output = new CssDeclaration(name + ": " + value, d.Origin, d.Offset);
        if (ctx.Structured)
        {
            ctx.Output.Add(output);
            return;
        }

        if (ctx.Rule is null)
        {
            throw Error("NWCS001", $"'{Short(text)}' must be inside a rule.", d);
        }

        ctx.Rule.Body.Add(output);
    }

    private void Assign(CssDeclaration d, Env env)
    {
        var colon = d.Text.IndexOf(':');
        if (colon < 0)
        {
            throw Error("NWCS001", $"Expected '{d.Text}: value'.", d);
        }

        var name = d.Text.Substring(1, colon - 1).Trim();
        if (name.IndexOf('.') >= 0)
        {
            throw Error("NWCS004", "Assigning to another module's variable isn't supported by the built-in SCSS.", d);
        }

        var value = d.Text.Substring(colon + 1).Trim();
        var isDefault = false;
        var isGlobal = false;
        while (true)
        {
            if (EndsWithFlag(ref value, "!default"))
            {
                isDefault = true;
            }
            else if (EndsWithFlag(ref value, "!global"))
            {
                isGlobal = true;
            }
            else
            {
                break;
            }
        }

        if (isDefault && env.TryGet(name, out var existing) && existing != "null")
        {
            return;
        }

        var target = isGlobal ? env.Root : env;
        target.Vars[name] = Evaluate(value, env, d);
    }

    private static bool EndsWithFlag(ref string value, string flag)
    {
        if (value.EndsWith(flag, System.StringComparison.OrdinalIgnoreCase))
        {
            value = value.Substring(0, value.Length - flag.Length).TrimEnd();
            return true;
        }

        return false;
    }

    private void Rule(CssRule r, Env env, Ctx ctx)
    {
        var selector = Interpolate(r.Selector, env, r);
        if (ctx.Structured)
        {
            // Inside @keyframes and the like: 'from', '50%'… kept as written.
            var kept = new CssRule(selector, r.Origin, r.Offset);
            ctx.Output.Add(kept);
            Process(r.Body, new Env(env), new Ctx(kept.Body, null, null, true, ctx.Content));
            return;
        }

        var children = new List<string>();
        foreach (var part in CssScoper.SplitTopLevel(selector, ','))
        {
            var child = part.Trim();
            if (child.Length == 0)
            {
                continue;
            }

            if (child.IndexOf('%') >= 0 && IsPlaceholder(child))
            {
                throw Error("NWCS004", $"Placeholder selectors ('{child}') only work with @extend, which the built-in SCSS doesn't support. Use a mixin instead.", r);
            }

            children.Add(child);
        }

        var resolved = new List<string>();
        if (ctx.Parents is null)
        {
            foreach (var child in children)
            {
                if (HasParentReference(child))
                {
                    throw Error("NWCS001", $"'&' in '{child}' has no parent selector here.", r);
                }

                resolved.Add(child);
            }
        }
        else
        {
            foreach (var parent in ctx.Parents)
            {
                foreach (var child in children)
                {
                    resolved.Add(HasParentReference(child) ? ReplaceParentReference(child, parent) : parent + " " + child);
                }
            }
        }

        // The rule's own declarations come first, then its nested rules (as Sass writes them).
        var rule = new CssRule(string.Join(",", resolved), r.Origin, r.Offset);
        ctx.Output.Add(rule);
        Process(r.Body, new Env(env), ctx.With(parents: resolved, rule: rule));
        if (rule.Body.Count == 0)
        {
            ctx.Output.Remove(rule);
        }
    }

    private void AtRule(CssAtRule a, Env env, Ctx ctx)
    {
        if (Unsupported.TryGetValue(a.Name, out var feature))
        {
            throw Error("NWCS004", $"{feature} isn't supported by the built-in SCSS.", a);
        }

        switch (a.Name)
        {
            case "mixin":
                DefineMixin(a, env);
                return;
            case "include":
                Include(a, env, ctx);
                return;
            case "content":
                if (ctx.Content is not { } content)
                {
                    throw Error("NWCS001", "@content is only allowed in a mixin.", a);
                }

                Process(content.Body, new Env(content.Env), new Ctx(ctx.Output, ctx.Parents, ctx.Rule, ctx.Structured, content.Outer?.Content));
                return;
            case "use":
                Use(a, env, ctx);
                return;
            case "import":
                Import(a, env, ctx);
                return;
        }

        var prelude = a.Prelude.Length == 0 ? string.Empty : Evaluate(a.Prelude, env, a);
        if (a.Body is null)
        {
            ctx.Output.Add(new CssAtRule(a.Name, prelude, null, a.Origin, a.Offset));
            return;
        }

        var body = new List<CssNode>();
        var output = new CssAtRule(a.Name, prelude, body, a.Origin, a.Offset);
        ctx.Output.Add(output);
        if (ctx.Structured || !GroupingRules.Contains(a.Name))
        {
            // @font-face, @keyframes, @property, @page…: declarations and blocks as written.
            Process(a.Body, new Env(env), new Ctx(body, null, null, true, ctx.Content));
            return;
        }

        if (ctx.Parents is null)
        {
            Process(a.Body, new Env(env), new Ctx(body, null, null, false, ctx.Content));
            return;
        }

        // Inside a rule: the at-rule moves out and wraps the parent selector around what it holds.
        var wrapper = new CssRule(string.Join(",", ctx.Parents), a.Origin, a.Offset);
        body.Add(wrapper);
        Process(a.Body, new Env(env), new Ctx(body, ctx.Parents, wrapper, false, ctx.Content));
        if (wrapper.Body.Count == 0)
        {
            body.Remove(wrapper);
        }
    }

    private static void DefineMixin(CssAtRule a, Env env)
    {
        if (a.Body is null)
        {
            throw Error("NWCS001", "@mixin needs a block.", a);
        }

        var (name, args) = SplitCall(a.Prelude, a);
        var parameters = new List<(string, string?)>();
        if (args is not null)
        {
            foreach (var p in CssScoper.SplitTopLevel(args, ','))
            {
                var param = p.Trim();
                if (param.Length == 0)
                {
                    continue;
                }

                if (param.EndsWith("...", System.StringComparison.Ordinal))
                {
                    throw Error("NWCS004", "Variable arguments ('...') aren't supported by the built-in SCSS.", a);
                }

                if (param[0] != '$')
                {
                    throw Error("NWCS001", $"A mixin parameter starts with '$': '{param}'.", a);
                }

                var colon = param.IndexOf(':');
                parameters.Add(colon < 0
                    ? (param.Substring(1).Trim(), null)
                    : (param.Substring(1, colon - 1).Trim(), param.Substring(colon + 1).Trim()));
            }
        }

        env.Mixins[name] = new Mixin(parameters, a.Body, env);
    }

    private void Include(CssAtRule a, Env env, Ctx ctx)
    {
        var prelude = a.Prelude;
        if (System.Text.RegularExpressions.Regex.IsMatch(prelude, @"\)\s*using\s*\(|^\S+\s+using\s*\("))
        {
            throw Error("NWCS004", "'@include … using (…)' isn't supported by the built-in SCSS.", a);
        }

        var (name, args) = SplitCall(prelude, a);
        Mixin? mixin;
        var dot = name.IndexOf('.');
        if (dot > 0)
        {
            var ns = name.Substring(0, dot);
            var module = env.FindModule(ns) ?? throw Error("NWCS006", $"There is no module '{ns}' here: add '@use \"{ns}\";'.", a);
            mixin = module.FindMixin(name.Substring(dot + 1));
        }
        else
        {
            mixin = env.FindMixin(name);
        }

        if (mixin is null)
        {
            throw Error("NWCS006", $"Undefined mixin '{name}'.", a);
        }

        var callEnv = new Env(mixin.Closure);
        var positional = new List<string>();
        var named = new Dictionary<string, string>(System.StringComparer.Ordinal);
        if (args is not null)
        {
            foreach (var part in CssScoper.SplitTopLevel(args, ','))
            {
                var arg = part.Trim();
                if (arg.Length == 0)
                {
                    continue;
                }

                if (arg.EndsWith("...", System.StringComparison.Ordinal))
                {
                    throw Error("NWCS004", "Variable arguments ('...') aren't supported by the built-in SCSS.", a);
                }

                var m = System.Text.RegularExpressions.Regex.Match(arg, @"^\$([A-Za-z_][\w-]*)\s*:\s*([\s\S]*)$");
                if (m.Success)
                {
                    named[m.Groups[1].Value] = Evaluate(m.Groups[2].Value, env, a);
                }
                else
                {
                    if (named.Count > 0)
                    {
                        throw Error("NWCS001", "Positional arguments must come before named ones.", a);
                    }

                    positional.Add(Evaluate(arg, env, a));
                }
            }
        }

        if (positional.Count > mixin.Parameters.Count)
        {
            throw Error("NWCS001", $"Mixin '{name}' takes {mixin.Parameters.Count} argument(s), but {positional.Count} were passed.", a);
        }

        for (var i = 0; i < mixin.Parameters.Count; i++)
        {
            var (param, defaultValue) = mixin.Parameters[i];
            if (i < positional.Count)
            {
                callEnv.Vars[param] = positional[i];
            }
            else if (named.TryGetValue(param, out var value))
            {
                callEnv.Vars[param] = value;
                named.Remove(param);
            }
            else if (defaultValue is not null)
            {
                callEnv.Vars[param] = Evaluate(defaultValue, callEnv, a);
            }
            else
            {
                throw Error("NWCS001", $"Missing argument ${param} for mixin '{name}'.", a);
            }
        }

        foreach (var extra in named.Keys)
        {
            throw Error("NWCS001", $"Mixin '{name}' has no parameter ${extra}.", a);
        }

        var content = a.Body is null ? ((List<CssNode>, Env, Ctx?)?)null : (a.Body, env, ctx);
        Process(mixin.Body, callEnv, new Ctx(ctx.Output, ctx.Parents, ctx.Rule, ctx.Structured, content));
    }

    private void Use(CssAtRule a, Env env, Ctx ctx)
    {
        var m = System.Text.RegularExpressions.Regex.Match(a.Prelude, @"^([""'])(?<url>[^""']+)\1\s*(?:as\s+(?<ns>\*|[A-Za-z_][\w-]*))?\s*(?<rest>[\s\S]*)$");
        if (!m.Success)
        {
            throw Error("NWCS001", "Expected '@use \"file\"' (optionally 'as name' or 'as *').", a);
        }

        if (m.Groups["rest"].Value.Trim().Length > 0)
        {
            throw Error("NWCS004", "'@use … with (…)' isn't supported by the built-in SCSS.", a);
        }

        var url = m.Groups["url"].Value;
        if (url.StartsWith("sass:", System.StringComparison.Ordinal))
        {
            throw Error("NWCS004", $"The built-in module '{url}' isn't supported by the built-in SCSS.", a);
        }

        var (module, isNew, moduleOutput) = Load(url, a);
        if (isNew)
        {
            ctx.Output.AddRange(moduleOutput);
        }

        var ns = m.Groups["ns"].Success ? m.Groups["ns"].Value : DefaultNamespace(url);
        if (ns == "*")
        {
            foreach (var v in module.Vars)
            {
                env.Root.Vars[v.Key] = v.Value;
            }

            foreach (var mx in module.Mixins)
            {
                env.Root.Mixins[mx.Key] = mx.Value;
            }
        }
        else
        {
            env.Root.Modules[ns] = module;
        }
    }

    private void Import(CssAtRule a, Env env, Ctx ctx)
    {
        foreach (var part in CssScoper.SplitTopLevel(a.Prelude, ','))
        {
            var url = part.Trim();
            if (url.Length < 2 || url[0] is not ('"' or '\'') || url[url.Length - 1] != url[0])
            {
                throw Error("NWCS002", $"'@import {url}' is a CSS import, which component styles can't hold. Link the stylesheet as an asset (NwUiAsset) instead.", a);
            }

            url = url.Substring(1, url.Length - 2);
            if (url.EndsWith(".css", System.StringComparison.OrdinalIgnoreCase) || url.Contains("://"))
            {
                throw Error("NWCS002", $"'@import \"{url}\"' is a CSS import, which component styles can't hold. Link the stylesheet as an asset (NwUiAsset) instead.", a);
            }

            var (path, text) = Resolve(url, a);
            if (!loading.Add(path))
            {
                throw Error("NWCS001", $"'{url}' imports itself.", a);
            }

            try
            {
                var nodes = CssParser.Parse(text, new StyleSource(path, text, 0), scss: true);

                // @import shares the importer's variables and mixins, and writes its CSS in place.
                Process(nodes, env, ctx);
            }
            finally
            {
                loading.Remove(path);
            }
        }
    }

    private (Env Module, bool IsNew, List<CssNode> Output) Load(string url, CssNode at)
    {
        var (path, text) = Resolve(url, at);
        if (modules.TryGetValue(path, out var known))
        {
            return (known, false, new List<CssNode>());
        }

        if (!loading.Add(path))
        {
            throw Error("NWCS001", $"'{url}' is used in a loop.", at);
        }

        try
        {
            var nodes = CssParser.Parse(text, new StyleSource(path, text, 0), scss: true);
            var module = new Env(null);
            var output = new List<CssNode>();
            Process(nodes, module, new Ctx(output, null, null, false, null));
            modules[path] = module;
            return (module, true, output);
        }
        finally
        {
            loading.Remove(path);
        }
    }

    /// <summary>Finds a partial: <c>_x.scss</c>, <c>x.scss</c>, <c>x/_index.scss</c> or <c>x/index.scss</c>, next to the importing file, then in the load paths.</summary>
    private (string Path, string Text) Resolve(string url, CssNode at)
    {
        var dirs = new List<string>();
        var own = System.IO.Path.GetDirectoryName(at.Origin.Path);
        if (!string.IsNullOrEmpty(own))
        {
            dirs.Add(own!);
        }

        dirs.AddRange(loadPaths);
        var relative = url.Replace('/', System.IO.Path.DirectorySeparatorChar);
        var dir = System.IO.Path.GetDirectoryName(relative) ?? string.Empty;
        var file = System.IO.Path.GetFileName(relative);
        var hasExtension = file.EndsWith(".scss", System.StringComparison.OrdinalIgnoreCase);
        var stem = hasExtension ? file.Substring(0, file.Length - 5) : file;
        var candidates = new[]
        {
            System.IO.Path.Combine(dir, "_" + stem + ".scss"),
            System.IO.Path.Combine(dir, stem + ".scss"),
            System.IO.Path.Combine(dir, stem, "_index.scss"),
            System.IO.Path.Combine(dir, stem, "index.scss"),
        };
        foreach (var root in dirs)
        {
            foreach (var candidate in candidates)
            {
                var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, candidate));
                if (readFile(full) is { } text)
                {
                    return (full, text);
                }
            }
        }

        throw Error("NWCS007", $"Can't find '{url}' (looked for _{stem}.scss and {stem}.scss next to the file and in NetWasmUIContribStylesScssLoadPaths).", at);
    }

    private static string DefaultNamespace(string url)
    {
        var name = url.Substring(url.LastIndexOf('/') + 1);
        if (name.EndsWith(".scss", System.StringComparison.OrdinalIgnoreCase))
        {
            name = name.Substring(0, name.Length - 5);
        }

        return name.TrimStart('_');
    }

    private static (string Name, string? Args) SplitCall(string prelude, CssNode at)
    {
        prelude = prelude.Trim();
        var open = prelude.IndexOf('(');
        if (open < 0)
        {
            if (prelude.Length == 0)
            {
                throw Error("NWCS001", "Expected a mixin name.", at);
            }

            return (prelude, null);
        }

        var close = prelude.LastIndexOf(')');
        if (close < open || prelude.Substring(close + 1).Trim().Length > 0)
        {
            throw Error("NWCS001", $"Expected 'name(…)', found '{Short(prelude)}'.", at);
        }

        return (prelude.Substring(0, open).Trim(), prelude.Substring(open + 1, close - open - 1));
    }

    // ---- selectors ----

    private static bool IsPlaceholder(string selector)
    {
        foreach (var part in CssScoper.SplitCompounds(selector))
        {
            if (!part.IsCombinator && part.Text.StartsWith("%", System.StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasParentReference(string selector) => IndexOfOutside(selector, '&', 0) >= 0;

    private static string ReplaceParentReference(string selector, string parent)
    {
        var b = new StringBuilder();
        var i = 0;
        while (true)
        {
            var at = IndexOfOutside(selector, '&', i);
            if (at < 0)
            {
                b.Append(selector, i, selector.Length - i);
                return b.ToString();
            }

            b.Append(selector, i, at - i).Append(parent);
            i = at + 1;
        }
    }

    private static int IndexOfOutside(string s, char c, int from)
    {
        var depth = 0;
        for (var i = from; i < s.Length; i++)
        {
            var ch = s[i];
            if (ch is '"' or '\'')
            {
                var quote = ch;
                i++;
                while (i < s.Length && s[i] != quote)
                {
                    i += s[i] == '\\' ? 2 : 1;
                }

                continue;
            }

            if (ch == '\\')
            {
                i++;
            }
            else if (ch == '[')
            {
                depth++;
            }
            else if (ch == ']')
            {
                depth--;
            }
            else if (ch == c && depth == 0)
            {
                return i;
            }
        }

        return -1;
    }

    private static int IndexOutsideInterpolation(string s, char c)
    {
        var depth = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '#' && i + 1 < s.Length && s[i + 1] == '{')
            {
                depth++;
                i++;
            }
            else if (s[i] == '}' && depth > 0)
            {
                depth--;
            }
            else if (s[i] == c && depth == 0)
            {
                return i;
            }
        }

        return -1;
    }

    // ---- values ----

    /// <summary>Evaluates only <c>#{…}</c> (selectors, property names, custom property values).</summary>
    private string Interpolate(string text, Env env, CssNode at)
    {
        if (text.IndexOf("#{", System.StringComparison.Ordinal) < 0)
        {
            return text;
        }

        var b = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] == '#' && i + 1 < text.Length && text[i + 1] == '{')
            {
                var close = InterpolationEnd(text, i + 2, at);
                b.Append(Unquote(Evaluate(text.Substring(i + 2, close - i - 2), env, at)));
                i = close + 1;
                continue;
            }

            b.Append(text[i]);
            i++;
        }

        return b.ToString();
    }

    private static int InterpolationEnd(string text, int from, CssNode at)
    {
        var depth = 1;
        for (var i = from; i < text.Length; i++)
        {
            if (text[i] == '{')
            {
                depth++;
            }
            else if (text[i] == '}' && --depth == 0)
            {
                return i;
            }
        }

        throw Error("NWCS001", "Missing '}' to close '#{'.", at);
    }

    /// <summary>
    /// Evaluates a SassScript value as far as the subset goes: variables, interpolation, <c>mix()</c> and two-argument
    /// <c>rgba()</c>/<c>rgb()</c>. Everything else is copied as CSS.
    /// </summary>
    private string Evaluate(string text, Env env, CssNode at) => Evaluate(text, env, at, mathDepth: 0);

    private string Evaluate(string text, Env env, CssNode at, int mathDepth)
    {
        var b = new StringBuilder();
        var i = 0;

        // The functions we are inside of, and whether each is CSS math.
        var functions = new Stack<bool>();
        while (i < text.Length)
        {
            var c = text[i];
            if (c is '"' or '\'')
            {
                // Strings are copied, with #{…} evaluated inside them.
                var end = i + 1;
                while (end < text.Length && text[end] != c)
                {
                    end += text[end] == '\\' ? 2 : 1;
                }

                var inner = text.Substring(i + 1, System.Math.Min(text.Length, end) - i - 1);
                b.Append(c).Append(Interpolate(inner, env, at)).Append(c);
                i = System.Math.Min(text.Length, end + 1);
                continue;
            }

            if (c == '#' && i + 1 < text.Length && text[i + 1] == '{')
            {
                var close = InterpolationEnd(text, i + 2, at);
                b.Append(Unquote(Evaluate(text.Substring(i + 2, close - i - 2), env, at)));
                i = close + 1;
                continue;
            }

            if (c == '$' && i + 1 < text.Length && IsNameStart(text[i + 1]))
            {
                var end = ScanName(text, i + 1);
                var name = text.Substring(i + 1, end - i - 1);
                if (!env.TryGet(name, out var value))
                {
                    throw Error("NWCS006", $"Undefined variable '${name}'.", at);
                }

                CheckArithmetic(text, i, end, mathDepth > 0 || Contains(functions, true), at);
                b.Append(value);
                i = end;
                continue;
            }

            if (IsNameStart(c) && (i == 0 || !IsNamePart(text[i - 1])))
            {
                var end = ScanName(text, i);

                // ns.$var and ns.function(
                if (end + 1 < text.Length && text[end] == '.' && (text[end + 1] == '$' || IsNameStart(text[end + 1])))
                {
                    var ns = text.Substring(i, end - i);
                    if (text[end + 1] == '$' && end + 2 < text.Length && IsNameStart(text[end + 2]))
                    {
                        var nameEnd = ScanName(text, end + 2);
                        var name = text.Substring(end + 2, nameEnd - end - 2);
                        var module = env.FindModule(ns) ?? throw Error("NWCS006", $"There is no module '{ns}' here: add '@use \"{ns}\";'.", at);
                        if (!module.TryGet(name, out var value))
                        {
                            throw Error("NWCS006", $"Undefined variable '{ns}.${name}'.", at);
                        }

                        CheckArithmetic(text, i, nameEnd, mathDepth > 0 || Contains(functions, true), at);
                        b.Append(value);
                        i = nameEnd;
                        continue;
                    }

                    var fnEnd = ScanName(text, end + 1);
                    if (fnEnd < text.Length && text[fnEnd] == '(' && (SassModules.Contains(ns) || env.FindModule(ns) is not null))
                    {
                        throw Error("NWCS004", $"The function '{ns}.{text.Substring(end + 1, fnEnd - end - 1)}()' isn't supported by the built-in SCSS.", at);
                    }
                }

                if (end < text.Length && text[end] == '(')
                {
                    var fn = text.Substring(i, end - i);
                    var close = MatchingParen(text, end, at);
                    var lower = fn.ToLowerInvariant();
                    if (lower is "mix" or "rgba" or "rgb")
                    {
                        var args = new List<string>();
                        foreach (var arg in CssScoper.SplitTopLevel(text.Substring(end + 1, close - end - 1), ','))
                        {
                            args.Add(Evaluate(arg.Trim(), env, at, mathDepth));
                        }

                        if (lower == "mix")
                        {
                            b.Append(Colors.Mix(args, at));
                            i = close + 1;
                            continue;
                        }

                        if (args.Count == 2)
                        {
                            b.Append(Colors.WithAlpha(args[0], args[1]));
                            i = close + 1;
                            continue;
                        }

                        b.Append(fn).Append('(').Append(string.Join(", ", args)).Append(')');
                        i = close + 1;
                        continue;
                    }

                    if (SassFunctions.Contains(fn) && !IsCssFunctionUse(lower))
                    {
                        throw Error("NWCS004", $"The Sass function '{fn}()' isn't supported by the built-in SCSS.", at);
                    }

                    functions.Push(CssMath.Contains(fn));
                    b.Append(fn).Append('(');
                    i = end + 1;
                    continue;
                }

                b.Append(text, i, end - i);
                i = end;
                continue;
            }

            if (c == '(')
            {
                // A bare parenthesis inside CSS math (calc((a + b) * 2)) stays math.
                functions.Push(functions.Count > 0 && functions.Peek());
            }
            else if (c == ')' && functions.Count > 0)
            {
                functions.Pop();
            }

            b.Append(c);
            i++;
        }

        return b.ToString();
    }

    // CSS has filter functions with Sass names; they are only CSS in those positions, which we can't tell apart, so
    // the colour-channel ones that CSS lacks stay errors and the rest pass.
    private static bool IsCssFunctionUse(string fn) => fn is "saturate" or "length" or "index";

    private static bool Contains(Stack<bool> stack, bool value)
    {
        foreach (var v in stack)
        {
            if (v == value)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A variable next to an arithmetic operator outside CSS math would need Sass arithmetic.</summary>
    private static void CheckArithmetic(string text, int start, int end, bool inMath, CssNode at)
    {
        if (inMath)
        {
            return;
        }

        var before = start - 1;
        while (before >= 0 && text[before] == ' ')
        {
            before--;
        }

        var after = end;
        while (after < text.Length && text[after] == ' ')
        {
            after++;
        }

        var spacedBefore = before >= 0 && before < start - 1;
        var spacedAfter = after < text.Length && after > end;
        var operatorBefore = before >= 0 && (text[before] is '*' or '+' or '%' || (text[before] == '/' && before > 0 && text[before - 1] != '/') || (text[before] == '-' && spacedBefore && before > 0 && text[before - 1] == ' '));
        var operatorAfter = after < text.Length && (text[after] is '*' or '+' or '%' || text[after] == '/' || (text[after] == '-' && spacedAfter && after + 1 < text.Length && text[after + 1] == ' '));
        if (operatorBefore || operatorAfter)
        {
            throw Error("NWCS005", $"Arithmetic ('{Short(text)}') isn't supported by the built-in SCSS. Write it with calc(), which keeps the variables: calc({Short(text)}).", at);
        }
    }

    private static int MatchingParen(string s, int open, CssNode at)
    {
        var depth = 0;
        for (var i = open; i < s.Length; i++)
        {
            if (s[i] is '"' or '\'')
            {
                var quote = s[i];
                i++;
                while (i < s.Length && s[i] != quote)
                {
                    i += s[i] == '\\' ? 2 : 1;
                }
            }
            else if (s[i] == '(')
            {
                depth++;
            }
            else if (s[i] == ')' && --depth == 0)
            {
                return i;
            }
        }

        throw Error("NWCS001", "Missing ')'.", at);
    }

    private static bool IsNameStart(char c) => char.IsLetter(c) || c is '_' or '-' || c > 127;

    private static bool IsNamePart(char c) => char.IsLetterOrDigit(c) || c is '_' or '-' || c > 127;

    private static int ScanName(string s, int i)
    {
        while (i < s.Length && IsNamePart(s[i]))
        {
            i++;
        }

        return i;
    }

    private static string Unquote(string value)
    {
        var v = value.Trim();
        return v.Length >= 2 && v[0] is '"' or '\'' && v[v.Length - 1] == v[0] ? v.Substring(1, v.Length - 2) : value;
    }

    private static string Short(string text) => text.Length <= 60 ? text : text.Substring(0, 57) + "...";

    private static StyleException Error(string code, string message, CssNode at) => new(code, message, at.Origin, at.Offset);
}

/// <summary>The colour work the SCSS subset does: <c>mix()</c> and <c>rgba($color, $alpha)</c>.</summary>
internal static class Colors
{
    private static readonly Dictionary<string, string> Named = new(System.StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = "#000000", ["white"] = "#ffffff", ["red"] = "#ff0000", ["green"] = "#008000", ["blue"] = "#0000ff",
        ["yellow"] = "#ffff00", ["cyan"] = "#00ffff", ["aqua"] = "#00ffff", ["magenta"] = "#ff00ff", ["fuchsia"] = "#ff00ff",
        ["gray"] = "#808080", ["grey"] = "#808080", ["silver"] = "#c0c0c0", ["maroon"] = "#800000", ["olive"] = "#808000",
        ["lime"] = "#00ff00", ["navy"] = "#000080", ["purple"] = "#800080", ["teal"] = "#008080", ["orange"] = "#ffa500",
        ["transparent"] = "#00000000",
    };

    /// <summary>
    /// Sass's <c>mix($a, $b, $weight: 50%)</c>. Literal colours are mixed exactly as Sass does; anything else (custom
    /// properties, other colour syntaxes) becomes <c>color-mix(in srgb, …)</c>, which is the same mix for opaque colours.
    /// </summary>
    public static string Mix(List<string> args, CssNode at)
    {
        if (args.Count is < 2 or > 3)
        {
            throw new StyleException("NWCS001", "mix() takes two colours and an optional weight.", at.Origin, at.Offset);
        }

        var weight = args.Count == 3 ? args[2].Trim() : "50%";
        if (TryParse(args[0], out var a) && TryParse(args[1], out var b) && TryPercent(weight, out var p))
        {
            // Sass: the weight is adjusted by the difference in alpha.
            var w = (2 * p) - 1;
            var alphaDelta = a.A - b.A;
            var w1 = ((w * alphaDelta == -1 ? w : (w + alphaDelta) / (1 + (w * alphaDelta))) + 1) / 2;
            var w2 = 1 - w1;
            return Format(
                (a.R * w1) + (b.R * w2),
                (a.G * w1) + (b.G * w2),
                (a.B * w1) + (b.B * w2),
                (a.A * p) + (b.A * (1 - p)));
        }

        return args.Count == 3
            ? "color-mix(in srgb, " + args[0].Trim() + " " + weight + ", " + args[1].Trim() + ")"
            : "color-mix(in srgb, " + args[0].Trim() + ", " + args[1].Trim() + ")";
    }

    /// <summary>Sass's <c>rgba($color, $alpha)</c>: the colour with that alpha.</summary>
    public static string WithAlpha(string color, string alpha)
    {
        if (TryParse(color, out var c) && double.TryParse(alpha.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return Format(c.R, c.G, c.B, value);
        }

        // Relative colour syntax: in every browser NetWasm runs in.
        return "rgb(from " + color.Trim() + " r g b / " + alpha.Trim() + ")";
    }

    private static bool TryPercent(string text, out double value)
    {
        value = 0;
        if (!text.EndsWith("%", System.StringComparison.Ordinal))
        {
            return false;
        }

        if (!double.TryParse(text.Substring(0, text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
        {
            return false;
        }

        value = percent / 100;
        return value is >= 0 and <= 1;
    }

    internal static bool TryParse(string text, out (double R, double G, double B, double A) color)
    {
        color = default;
        var t = text.Trim();
        if (Named.TryGetValue(t, out var hex))
        {
            t = hex;
        }

        if (t.Length < 4 || t[0] != '#')
        {
            return false;
        }

        var digits = t.Substring(1);
        foreach (var ch in digits)
        {
            if (!System.Uri.IsHexDigit(ch))
            {
                return false;
            }
        }

        if (digits.Length is 3 or 4)
        {
            var expanded = new StringBuilder();
            foreach (var ch in digits)
            {
                expanded.Append(ch).Append(ch);
            }

            digits = expanded.ToString();
        }

        if (digits.Length is not (6 or 8))
        {
            return false;
        }

        int Channel(int i) => int.Parse(digits.Substring(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        color = (Channel(0), Channel(2), Channel(4), digits.Length == 8 ? Channel(6) / 255.0 : 1);
        return true;
    }

    private static string Format(double r, double g, double b, double a)
    {
        int Round(double v) => (int)System.Math.Round(System.Math.Max(0, System.Math.Min(255, v)), System.MidpointRounding.AwayFromZero);
        if (a >= 1)
        {
            return "#" + Round(r).ToString("x2", CultureInfo.InvariantCulture) + Round(g).ToString("x2", CultureInfo.InvariantCulture) + Round(b).ToString("x2", CultureInfo.InvariantCulture);
        }

        var alpha = System.Math.Round(System.Math.Max(0, a), 4).ToString("0.####", CultureInfo.InvariantCulture);
        return "rgba(" + Round(r).ToString(CultureInfo.InvariantCulture) + ", " + Round(g).ToString(CultureInfo.InvariantCulture) + ", " + Round(b).ToString(CultureInfo.InvariantCulture) + ", " + alpha + ")";
    }
}
