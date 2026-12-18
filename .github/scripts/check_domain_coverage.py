#!/usr/bin/env python3
"""Parse Cobertura XML coverage reports and enforce >= 70% domain line coverage."""

import glob
import os
import sys
import xml.etree.ElementTree as ET
from typing import NamedTuple


class ModuleCoverage(NamedTuple):
    name: str
    covered: int
    valid: int

    @property
    def percent(self) -> float:
        return (self.covered / self.valid * 100.0) if self.valid > 0 else 100.0


def parse_domain_coverage(coverage_file: str) -> list[ModuleCoverage]:
    """Extract line coverage metrics for all *.Domain packages in a Cobertura file."""
    root = ET.parse(coverage_file).getroot()
    modules: list[ModuleCoverage] = []

    for pkg in root.findall("./packages/package"):
        name = pkg.attrib.get("name", "")
        if not name.endswith(".Domain"):
            continue

        lines_valid = pkg.attrib.get("lines-valid")
        lines_covered = pkg.attrib.get("lines-covered")
        if lines_valid is not None and lines_covered is not None:
            valid = int(lines_valid)
            covered = int(lines_covered)
        else:
            line_elems = pkg.findall("./classes/class/lines/line")
            valid = len(line_elems)
            covered = sum(1 for line in line_elems if int(line.attrib.get("hits", "0")) > 0)

        modules.append(ModuleCoverage(name=name, covered=covered, valid=valid))

    return modules


def format_markdown_report(modules: list[ModuleCoverage], threshold: float) -> tuple[str, float]:
    """Format a Markdown summary table and return (report_text, overall_percent)."""
    total_covered = sum(m.covered for m in modules)
    total_valid = sum(m.valid for m in modules)
    overall_percent = (total_covered / total_valid * 100.0) if total_valid > 0 else 0.0

    lines = [
        "### Domain Line Coverage Report",
        "",
        "| Module | Covered | Valid | Line Coverage |",
        "|---|---:|---:|---:|",
    ]
    for mod in sorted(modules, key=lambda m: m.name):
        lines.append(f"| `{mod.name}` | {mod.covered} | {mod.valid} | {mod.percent:.2f}% |")
    lines.extend([
        f"| **Total Domain** | **{total_covered}** | **{total_valid}** | **{overall_percent:.2f}%** |",
        "",
        f"Minimum required domain line coverage: **{threshold:.2f}%**",
    ])
    return "\n".join(lines), overall_percent


def main() -> int:
    threshold = float(os.environ.get("DOMAIN_COVERAGE_THRESHOLD", "70.0"))
    pattern = sys.argv[1] if len(sys.argv) > 1 else "TestResults/**/coverage.cobertura.xml"
    files = glob.glob(pattern, recursive=True)
    if not files:
        print(f"ERROR: No coverage files found matching '{pattern}'", file=sys.stderr)
        return 1

    latest_file = max(files, key=os.path.getmtime)
    modules = parse_domain_coverage(latest_file)
    total_valid = sum(m.valid for m in modules)
    if total_valid == 0:
        print("ERROR: No *.Domain line coverage entries found.", file=sys.stderr)
        return 1

    report, overall_percent = format_markdown_report(modules, threshold)
    print(report)

    step_summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if step_summary:
        with open(step_summary, "a", encoding="utf-8") as f:
            f.write(report + "\n")

    if overall_percent < threshold:
        print(
            f"ERROR: Domain line coverage {overall_percent:.2f}% is below threshold {threshold:.2f}%",
            file=sys.stderr,
        )
        return 1

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
