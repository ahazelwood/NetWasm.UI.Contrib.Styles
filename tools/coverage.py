"""Line and branch coverage of the packages, from the Cobertura files of `dotnet test --collect:"XPlat Code Coverage"`.

    python tools/coverage.py <results folder> [--floor tools/coverage-floor.json] [--summary file.md]

Every coverage.cobertura.xml below the folder is merged (a line is covered if any test run covered it), so the
three test projects can run separately. Prints a table per package and the least covered files. With --floor, fails
when a package's line or branch coverage is below its floor. With --summary, also writes the tables as Markdown (CI
passes $GITHUB_STEP_SUMMARY). See "Code coverage" in CONTRIBUTING.md.
"""
import argparse
import json
import pathlib
import re
import sys
import xml.etree.ElementTree as ET

parser = argparse.ArgumentParser()
parser.add_argument("results")
parser.add_argument("--floor")
parser.add_argument("--summary")
args = parser.parse_args()

# (package, file) -> line number -> [hits, branches covered, branches]
files: dict[tuple[str, str], dict[int, list[int]]] = {}
reports = sorted(pathlib.Path(args.results).rglob("coverage.cobertura.xml"))
if not reports:
    sys.exit(f"::error::No coverage.cobertura.xml below {args.results}")
for report in reports:
    root = ET.parse(report).getroot()
    sources = [s.text or "" for s in root.iter("source")]
    for package in root.iter("package"):
        name = package.get("name")
        for cls in package.iter("class"):
            # Filenames are relative to one of the report's sources (or absolute): resolve, then name it from src/.
            filename = cls.get("filename")
            candidates = [pathlib.Path(src) / filename for src in sources] + [pathlib.Path(filename)]
            full = next((c for c in candidates if c.is_file()), candidates[0])
            path = re.sub(r"^.*?/src/", "src/", full.as_posix())
            lines = files.setdefault((name, path), {})
            for line in cls.iter("line"):
                number = int(line.get("number"))
                entry = lines.setdefault(number, [0, 0, 0])
                entry[0] = max(entry[0], int(line.get("hits")))
                cond = re.match(r"\d+% \((\d+)/(\d+)\)", line.get("condition-coverage") or "")
                if cond:
                    entry[1] = max(entry[1], int(cond.group(1)))
                    entry[2] = max(entry[2], int(cond.group(2)))


def totals(entries):
    lines = covered = branches = branches_covered = 0
    for hits, bc, b in entries:
        lines += 1
        covered += hits > 0
        branches += b
        branches_covered += bc
    return covered, lines, branches_covered, branches


def pct(a, b):
    return 100.0 * a / b if b else 100.0


packages: dict[str, list] = {}
for (package, _), lines in files.items():
    packages.setdefault(package, []).extend(lines.values())

out = ["| Package | Lines | Branches |", "|---|---:|---:|"]
results = {}
for package in sorted(packages):
    c, l, bc, b = totals(packages[package])
    results[package] = (pct(c, l), pct(bc, b))
    out.append(f"| {package} | {pct(c, l):.1f}% ({c}/{l}) | {pct(bc, b):.1f}% ({bc}/{b}) |")

out += ["", "Least covered files (lines):", "", "| File | Lines | Branches |", "|---|---:|---:|"]
ranked = sorted(files.items(), key=lambda kv: pct(*totals(kv[1].values())[:2]))
for (package, path), lines in ranked[:12]:
    c, l, bc, b = totals(lines.values())
    out.append(f"| {path} | {pct(c, l):.1f}% ({c}/{l}) | {pct(bc, b):.1f}% ({bc}/{b}) |")

failures = []
if args.floor:
    floors = json.loads(pathlib.Path(args.floor).read_text(encoding="utf-8"))
    for package, floor in floors.items():
        if package.startswith("$"):
            continue
        if package not in results:
            failures.append(f"{package}: no coverage data")
            continue
        line, branch = results[package]
        if line < floor["lines"]:
            failures.append(f"{package}: line coverage {line:.1f}% is below its floor of {floor['lines']}%")
        if branch < floor["branches"]:
            failures.append(f"{package}: branch coverage {branch:.1f}% is below its floor of {floor['branches']}%")

text = "\n".join(out)
print(text)
if args.summary:
    with open(args.summary, "a", encoding="utf-8") as summary:
        summary.write("## Code coverage\n\n" + text + "\n")
for failure in failures:
    print(f"::error::{failure}")
sys.exit(1 if failures else 0)
