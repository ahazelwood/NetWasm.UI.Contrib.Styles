# AI coding assistants

NwUi.Contrib.Styles is new, so AI models haven't seen it in training. Without help, an agent writes `class="title"`
instead of `class="@CardCss.Title"`, puts the stylesheet in the wrong place, adds a `<style>` block or a `<link>`,
or writes SCSS the built-in compiler doesn't support. This page shows how to give an agent the package's docs. Use
one source or combine them:

| Source | What it is | Best for |
|---|---|---|
| [Lines for `AGENTS.md`](#lines-for-your-agentsmd) | A few rules to paste into your project's `AGENTS.md` | Every project that uses the package |
| [Agent skill](#the-agent-skill) | `skills/nwui-contrib-styles/SKILL.md`: the conventions, the rules agents get wrong, examples | Agents that load skills |
| [`llms.txt`](#llmstxt-and-llms-fulltxt) | An index of the docs, and all of them in one file | Chat tools, or pasting the docs into a prompt |

NetWasm.UI has the same sources for the framework itself; see its
[AI coding assistants](https://github.com/matengo/NetWasm.UI/blob/main/docs/ai-assistants.md) guide. Give an agent
both.

## Lines for your `AGENTS.md`

`dotnet new netwasm-ui` creates an `AGENTS.md` that agents such as GitHub Copilot, Codex and Cursor read. Add
these lines to it when the project uses this package:

```markdown
## Component styles (NwUi.Contrib.Styles)

- A component's styles go in `Card.nwui.css` (or `Card.nwui.scss`) next to `Card.nwui`. Nothing to import, link or
  register.
- Use the generated constants: `class="@CardCss.Title"`, never `class="title"`. `card-title` is `CardCss.CardTitle`;
  conditional: `class="@CardCss.Item @(open ? CardCss.IsOpen : null)"`.
- Every rule names a class of its component (`.card h2`, not `h2`); page-wide conditions use `:global(...)`. A
  parent's rules don't reach into child components.
- `<style scoped>` in a `.nwui` file only if the project's NwUi has template hooks (not 0.20/0.21); it keeps plain
  class names and reaches children with `:deep()`. A plain `<style>` is page-wide. No `@import` in component styles.
- The built-in SCSS has no `@if`/`@each`/maps/functions: use NwUi.Contrib.Styles.Sass for those.
- Read NWCS errors from `dotnet build`; they point at the side file's line.
- Docs: https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/llms-full.txt
```

For Claude Code, which reads `CLAUDE.md`, put `@AGENTS.md` in a `CLAUDE.md`.

## The agent skill

[`skills/nwui-contrib-styles/SKILL.md`](../skills/nwui-contrib-styles/SKILL.md) is the package on one page: setup,
what the package reads and writes, the sister packages, twelve rules agents get wrong, and what to check when styles
don't apply. The agent loads it when a task involves component styles.

Copy the `skills/nwui-contrib-styles` folder into your project, next to NetWasm.UI's `netwasm-ui` skill:

| Agent | Folder |
|---|---|
| GitHub Copilot (CLI, coding agent, VS Code) | `.github/skills/nwui-contrib-styles/` |
| Claude Code | `.claude/skills/nwui-contrib-styles/` |

Or put it in your user folder (`~/.copilot/skills/` or `~/.claude/skills/`) to use it in every project. Copy it
again when you upgrade the package.

## `llms.txt` and `llms-full.txt`

The examples site publishes two files in the [llms.txt](https://llmstxt.org) format:

- [llms.txt](https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/llms.txt): a summary, the rules, and a link to
  each document as raw Markdown.
- [llms-full.txt](https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/llms-full.txt): the README, the Sass and
  browser-targets guides and the skill in one file. Attach it to a chat, or give its URL to a tool that fetches
  documents.

Both are rebuilt with the site, from `main`. `llms.txt` is also in the repository root.

## Tips

- Name the package in the prompt ("style it with NwUi.Contrib.Styles"), or the agent may write global CSS in
  `index.html` or inline `style` attributes.
- Let the agent build: each NWCS error names the side file, line and column, and says what to write instead.
- The [examples](https://ahazelwood.github.io/NetWasm.UI.Contrib.Styles/) show each feature with its files; point
  the agent at the one closest to the task.
