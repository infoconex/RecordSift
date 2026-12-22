"""Summarize controlled compiler and NuGet experiments without changing outputs."""

import argparse
import json
import ntpath
import re
from pathlib import Path

import compare_build_reproducibility as baseline

MODES = ("deterministic", "mapped")
LABELS = ("A", "B", "C")
PACKAGES = ("ordinary", "clock", "fixed")


def package_path(build, variant):
    if variant == "ordinary":
        return build / "files" / baseline.PACKAGE
    return build / ("nuget-" + variant) / baseline.PACKAGE


def compare_packages(a, b, variant):
    paths = (package_path(a, variant), package_path(b, variant))
    packages = [baseline.read_package(path) for path in paths]
    for build, package in zip((a, b), packages):
        for name in baseline.NAMES:
            for extension in (".dll", ".xml"):
                filename = name + extension
                expected = baseline.digest((build / "files" / filename).read_bytes())
                if package["entries"].get("lib/net48/" + filename) != expected:
                    raise ValueError("Package payload differs from build: " + variant + "/" + filename)
    left, right = packages
    names = sorted(left["entries"].keys() | right["entries"].keys())
    differences = [
        {"name": name, "sha256A": left["entries"].get(name), "sha256B": right["entries"].get(name)}
        for name in names if left["entries"].get(name) != right["entries"].get(name)
    ]
    metadata = [
        name for name in sorted(left["metadata"].keys() | right["metadata"].keys())
        if left["metadata"].get(name) != right["metadata"].get(name)
    ]
    return {
        "sha256A": baseline.digest(paths[0].read_bytes()),
        "sha256B": baseline.digest(paths[1].read_bytes()),
        "entryBytesEqual": left["entries"] == right["entries"],
        "opcCorePartNormalizedEqual": left["normalizedEntries"] == right["normalizedEntries"],
        "entryDifferences": differences,
        "zipMetadataDifferences": metadata,
        "zipMetadataFields": {
            name: {field: [left["metadata"].get(name, {}).get(field), right["metadata"].get(name, {}).get(field)]
                   for field in sorted(left["metadata"].get(name, {}).keys() | right["metadata"].get(name, {}).keys())
                   if left["metadata"].get(name, {}).get(field) != right["metadata"].get(name, {}).get(field)}
            for name in metadata
        },
        "zipDateTimes": [sorted({tuple(entry["dateTime"]) for entry in package["metadata"].values()})
                         for package in packages],
        "zipOrderEqual": left["order"] == right["order"],
        "zipCommentEqual": left["comment"] == right["comment"],
    }


def validate_environment(build, source, mode):
    environment, _ = baseline.load_build(build, source)
    experiment = environment.get("experiment", {})
    if experiment.get("compilerMode") != mode or not experiment.get("packageVariantsMeasured"):
        raise ValueError("Missing or incorrect experiment settings: " + str(build))
    if not str(experiment.get("sourceDateEpoch", "")).isdigit():
        raise ValueError("Missing source commit timestamp: " + str(build))
    parameters = environment.get("observedCompilerTaskParameters", [])
    if not any(re.search(r"Task Parameter:Deterministic=true(?:\s|$)", item, re.IGNORECASE)
               for item in parameters):
        raise ValueError("Compiler task did not report deterministic mode: " + str(build))
    if mode == "mapped" and not any(
            item.startswith("Task Parameter:PathMap=") and "/_/recordsift" in item
            for item in parameters):
        raise ValueError("Compiler task did not report path mapping: " + str(build))
    settings = environment.get("projectSettings", [])
    if len(settings) != len(baseline.NAMES):
        raise ValueError("Incomplete project settings: " + str(build))
    for project in settings:
        properties = project["properties"]
        if str(properties.get("Deterministic", "")).lower() != "true":
            raise ValueError("Deterministic property was not evaluated as true: " + str(build))
        path_map = str(properties.get("PathMap", ""))
        if mode == "mapped":
            if environment["checkoutPath"].lower() not in path_map.lower() or "/_/recordsift" not in path_map:
                raise ValueError("Expected checkout mapping absent: " + str(build))
        elif path_map:
            raise ValueError("Deterministic-only control must not use path mapping: " + str(build))
    return environment


def summarize_pair(a, b, source):
    result = baseline.compare(a, b, source)
    env_a, env_b = result["environmentA"], result["environmentB"]
    toolchain_keys = ("imageOS", "imageVersion", "windowsVersion", "msbuildVersion",
                      "compilerVersion", "nugetVersion", "targetingPackFiles", "restoredPackages")
    return {
        "checkoutPaths": [env_a["checkoutPath"], env_b["checkoutPath"]],
        "sameCheckoutPath": ntpath.normcase(ntpath.normpath(env_a["checkoutPath"])) ==
                            ntpath.normcase(ntpath.normpath(env_b["checkoutPath"])),
        "toolchainMatches": {key: env_a.get(key) == env_b.get(key) for key in toolchain_keys},
        "artifacts": result["artifacts"],
        "packages": {variant: compare_packages(a, b, variant) for variant in PACKAGES},
    }


def summarize(inputs, source):
    if len(source) != 40 or any(char not in "0123456789abcdef" for char in source):
        raise ValueError("Expected a full lowercase source SHA")
    report = {"sourceCommit": source, "modes": {}, "environments": {}}
    epochs = set()
    for mode in MODES:
        builds = {label: inputs / ("experiment-" + mode + "-" + label) for label in LABELS}
        for label, build in builds.items():
            environment = validate_environment(build, source, mode)
            report["environments"][mode + "-" + label] = environment
            epochs.add(str(environment["experiment"]["sourceDateEpoch"]))
        report["modes"][mode] = {
            "A-B": summarize_pair(builds["A"], builds["B"], source),
            "A-C": summarize_pair(builds["A"], builds["C"], source),
        }
    if len(epochs) != 1:
        raise ValueError("Source timestamp differs across builds")
    report["sourceDateEpoch"] = epochs.pop()
    return report


def markdown(report):
    lines = ["# Deterministic build experiment", "", "Source: " + report["sourceCommit"],
             "", "Commit timestamp: " + report["sourceDateEpoch"], "",
             "| Compiler | Pair | Same checkout path | DLL identical | PDB identical | XML identical |",
             "|---|---|---|---:|---:|---:|"]
    for mode, pairs in report["modes"].items():
        for pair, data in pairs.items():
            counts = [sum(row["name"].endswith(ext) and row["status"] == "identical"
                          for row in data["artifacts"]) for ext in (".dll", ".pdb", ".xml")]
            lines.append("| %s | %s | %s | %d/5 | %d/5 | %d/5 |" %
                         (mode, pair, data["sameCheckoutPath"], *counts))
    lines += ["", "| Compiler | Pair | Package mode | Raw equal | Entry bytes equal | ZIP metadata differences |",
              "|---|---|---|---|---|---:|"]
    for mode, pairs in report["modes"].items():
        for pair, data in pairs.items():
            for variant, package in data["packages"].items():
                lines.append("| %s | %s | %s | %s | %s | %d |" % (
                    mode, pair, variant, package["sha256A"] == package["sha256B"],
                    package["entryBytesEqual"], len(package["zipMetadataDifferences"])))
    lines += ["", "A-B uses different checkout suffixes. A-C is the same-suffix control. "
              "Actual paths and toolchains are recorded in report.json. "
              "Equality applies only to the observed jobs and source. Differences do not fail the experiment.", ""]
    return "\n".join(lines)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("inputs", type=Path)
    parser.add_argument("--expected-source", required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    report = summarize(args.inputs, args.expected_source)
    args.output.mkdir(parents=True, exist_ok=True)
    (args.output / "report.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    (args.output / "report.md").write_text(markdown(report), encoding="utf-8")
    print(markdown(report))


if __name__ == "__main__":
    main()
