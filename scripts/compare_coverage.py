"""Compare direct Cobertura counts to a reviewed, versioned baseline."""

import argparse
import json
from pathlib import Path
import xml.etree.ElementTree as ET


def counts(covered, valid):
    if type(covered) is not int or type(valid) is not int or valid <= 0 or not 0 <= covered <= valid:
        raise ValueError("Coverage counts must satisfy 0 <= covered <= valid and valid > 0.")
    return covered, valid


def read_baseline(path):
    data = json.loads(path.read_text(encoding="utf-8"))
    if data.get("schema_version") != 1:
        raise ValueError("Unsupported coverage baseline schema.")
    return {kind: counts(data[kind]["covered"], data[kind]["valid"])
            for kind in ("lines", "branches")}


def read_coverage(path):
    root = ET.parse(path).getroot()
    if root.tag != "coverage":
        raise ValueError("Expected a Cobertura coverage root.")
    return {kind: counts(int(root.attrib[kind + "-covered"]), int(root.attrib[kind + "-valid"]))
            for kind in ("lines", "branches")}


def render_comparison(current, baseline):
    result = [
        "## Coverage comparison",
        "",
        "Compared with the reviewed baseline in `config/coverage-baseline.json`. "
        "Changes are percentage points (pp); denominators can change with the source.",
        "",
        "| Metric | Baseline | Current | Change |",
        "| :--- | ---: | ---: | ---: |",
    ]
    for kind in ("lines", "branches"):
        before, before_valid = baseline[kind]
        after, after_valid = current[kind]
        previous_rate = 100 * before / before_valid
        current_rate = 100 * after / after_valid
        change = current_rate - previous_rate
        if abs(change) < 0.005:
            change = 0.0
        result.append(
            f"| {kind.title()} | {before}/{before_valid} ({previous_rate:.2f}%) "
            f"| {after}/{after_valid} ({current_rate:.2f}%) | {change:+.2f} pp |"
        )
    return "\n".join(result) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--coverage", type=Path, required=True)
    parser.add_argument("--baseline", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    report = render_comparison(read_coverage(args.coverage), read_baseline(args.baseline))
    args.output.write_text(report, encoding="utf-8")


if __name__ == "__main__":
    main()
