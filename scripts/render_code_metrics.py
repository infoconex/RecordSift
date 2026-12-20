"""Summarize Microsoft source metrics and explicitly labeled lexical estimates."""

import argparse
from collections import defaultdict
import json
from pathlib import Path
import re
import xml.etree.ElementTree as ET


def metrics(node):
    result = {item.attrib["Name"]: int(item.attrib["Value"])
              for item in node.findall("./Metrics/Metric")}
    for name in ("SourceLines", "ExecutableLines", "CyclomaticComplexity", "MaintainabilityIndex"):
        if name not in result:
            raise ValueError(f"Missing metric {name}.")
    return result


def source_files(root, project):
    path = root / project
    result = []
    for item in ET.parse(path).getroot().iter():
        if item.tag.rsplit("}", 1)[-1] != "Compile":
            continue
        name = item.get("Include", "").replace("\\", "/")
        if not name.endswith(".cs") or any(char in name for char in "*?"):
            raise ValueError(f"Unsupported Compile item in {project}: {name}")
        source = (path.parent / name).resolve()
        source.relative_to(root.resolve())
        if not source.is_file():
            raise ValueError(f"Missing compiled source: {source}")
        result.append(source)
    return result


def lexical_counts(files, root, find_duplicates):
    classes = interfaces = 0
    blocks = defaultdict(list)
    declaration = re.compile(
        r"^\s*(?:(?:public|private|protected|internal|abstract|sealed|static|partial|new|unsafe)\s+)*"
        r"(class|interface)\s+@?[A-Za-z_][A-Za-z_0-9]*"
    )
    for path in files:
        lines = path.read_text(encoding="utf-8-sig").splitlines()
        content = []
        for number, line in enumerate(lines, 1):
            match = declaration.match(line)
            if match:
                classes += match.group(1) == "class"
                interfaces += match.group(1) == "interface"
            stripped = line.strip()
            if stripped and not stripped.startswith(("//", "/*", "*")):
                content.append((number, stripped))
        if not find_duplicates or path.name.lower().endswith(".designer.cs"):
            continue
        for index in range(len(content) - 4):
            window = tuple(line for _, line in content[index:index + 5])
            if sum(map(len, window)) >= 100:
                blocks[window].append((path.relative_to(root).as_posix(), content[index][0]))
    return classes, interfaces, [locations for locations in blocks.values()
                                 if len({file for file, _ in locations}) > 1]


def relative_file(value, root):
    value = value.replace("\\", "/")
    prefix = root.resolve().as_posix().rstrip("/") + "/"
    if value.lower().startswith(prefix.lower()):
        return value[len(prefix):]
    return value


def summarize(root, directory):
    manifest = json.loads((directory / "projects.json").read_text(encoding="utf-8-sig"))
    projects, hotspots, duplicate_blocks = [], [], []
    for entry in manifest:
        project = entry["project"]
        group = "production" if project.startswith("src/") else "test" if project.startswith("tests/") else None
        if group is None:
            raise ValueError(f"Unknown project group: {project}")
        report = ET.parse(directory / entry["report"]).getroot()
        targets = [target for target in report.findall("./Targets/Target")
                   if target.get("Name", "").replace(chr(92), "/").rsplit("/", 1)[-1] == entry["target"]]
        assembly = targets[0].find("./Assembly") if len(targets) == 1 else None
        if report.tag != "CodeMetricsReport" or assembly is None:
            raise ValueError(f"Invalid or missing metrics target for {project}.")
        total = metrics(assembly)
        types = assembly.findall(".//NamedType")
        methods = assembly.findall(".//Method")
        if total["SourceLines"] <= 0 or not types or not methods:
            raise ValueError(f"Empty metrics for {project}; check project loading.")
        files = source_files(root, project)
        classes, interfaces, duplicates = lexical_counts(files, root, group == "production")
        duplicate_blocks.extend(duplicates)
        projects.append({
            "project": project, "group": group, **total,
            "named_types": len(types), "methods": len(methods),
            "estimated_class_declarations": classes,
            "estimated_interface_declarations": interfaces,
        })
        if group == "production":
            for method in methods:
                values = metrics(method)
                hotspots.append({
                    "project": project, "name": method.get("Name", ""),
                    "file": relative_file(method.get("File", ""), root),
                    "line": method.get("Line", ""),
                    "complexity": values["CyclomaticComplexity"],
                    "source_lines": values["SourceLines"],
                    "maintainability_index": values["MaintainabilityIndex"],
                })
    if not any(p["group"] == "production" for p in projects) or not any(p["group"] == "test" for p in projects):
        raise ValueError("Both production and test metrics are required.")
    warning_text = (directory / "build-warnings.log").read_text(encoding="utf-8-sig")
    warnings = set()
    for line in warning_text.splitlines():
        match = re.search(r"^(.*?\bwarning\s+[A-Z]+\d+:.*?)(?:\s+\[.*\.csproj\])?$", line.strip(), re.I)
        if match:
            warnings.add(match.group(1).strip())
    hotspots.sort(key=lambda item: (-item["complexity"], -item["source_lines"], item["file"], str(item["line"])))
    duplicate_blocks.sort(key=lambda locations: (-len(locations), locations))
    return {"projects": projects, "production_hotspots": hotspots[:20],
            "lexical_duplicate_block_candidates": duplicate_blocks,
            "unique_build_warning_lines": sorted(warnings)}


def cell(value):
    return str(value).replace("|", "\\|").replace("\n", " ")


def markdown(result):
    lines = [
        "# RecordSift code metrics", "",
        "Source lines, executable lines, cyclomatic complexity and maintainability index come from Microsoft metrics. "
        "Class/interface declarations and repeated blocks are lexical estimates. No threshold is enforced.", "",
        "| Project | Source lines | Executable lines | Named types | Methods | Complexity | MI | Classes* | Interfaces* |",
        "| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |",
    ]
    for p in result["projects"]:
        lines.append("| " + " | ".join(map(cell, (
            p["project"], p["SourceLines"], p["ExecutableLines"], p["named_types"], p["methods"],
            p["CyclomaticComplexity"], p["MaintainabilityIndex"],
            p["estimated_class_declarations"], p["estimated_interface_declarations"]))) + " |")
    lines += ["", "*Lexical declaration estimates include compiled generated files and may miss unusual formatting.",
              "", "## Production methods to inspect", "",
              "| Method | Source | Complexity | Source lines | MI |",
              "| :--- | :--- | ---: | ---: | ---: |"]
    for h in result["production_hotspots"]:
        lines.append("| " + " | ".join(map(cell, (
            h["name"], f'{h["file"]}:{h["line"]}', h["complexity"],
            h["source_lines"], h["maintainability_index"]))) + " |")
    lines += ["", "## Other indicators", "",
              f'- Unique build warning lines: {len(result["unique_build_warning_lines"])}.',
              f'- Repeated five-line production block candidates: {len(result["lexical_duplicate_block_candidates"])}.',
              "- Block candidates are exact trimmed-line matches across files, not a semantic clone rate.",
              "- Cognitive complexity is not measured by this tool. Review hotspots in context.", ""]
    return "\n".join(lines)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--input", type=Path, required=True)
    args = parser.parse_args()
    result = summarize(args.root.resolve(), args.input)
    (args.input / "summary.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    (args.input / "summary.md").write_text(markdown(result), encoding="utf-8")


if __name__ == "__main__":
    main()
