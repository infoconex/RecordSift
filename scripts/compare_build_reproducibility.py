"""Compare independently built RecordSift outputs without modifying them."""

import argparse
from datetime import datetime, timezone
import hashlib
import json
import ntpath
import re
import struct
import sys
import uuid
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

COMPONENTS = (
    "Domain", "Application", "Infrastructure.Csv",
    "Infrastructure.Reporting", "Infrastructure.Xlsx",
)
NAMES = tuple("RecordSift." + component for component in COMPONENTS)
PACKAGE = "RecordSift.0.1.0-rc.1.nupkg"
REQUIRED = {name + ext for name in NAMES for ext in (".dll", ".xml")} | {PACKAGE}
OPTIONAL = {name + ".pdb" for name in NAMES}
CORE_TYPE = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties"
CORE_PART = re.compile(r"package/services/metadata/core-properties/[0-9a-fA-F-]{32,36}\.psmdcp")
CORE_PLACEHOLDER = "package/services/metadata/core-properties/normalized.psmdcp"


def digest(data):
    return hashlib.sha256(data).hexdigest()


def pe_details(data):
    """Read basic PE and CodeView metadata, returning an empty result for non-PE data."""
    try:
        if data[:2] != b"MZ":
            return {}
        pe = struct.unpack_from("<I", data, 0x3C)[0]
        if data[pe:pe + 4] != b"PE\0\0":
            return {}
        sections = struct.unpack_from("<H", data, pe + 6)[0]
        timestamp = struct.unpack_from("<I", data, pe + 8)[0]
        optional_size = struct.unpack_from("<H", data, pe + 20)[0]
        optional = pe + 24
        magic = struct.unpack_from("<H", data, optional)[0]
        if magic not in (0x10B, 0x20B):
            return {"coffTimestamp": timestamp}
        directory = optional + (96 if magic == 0x10B else 112)
        if directory + 56 > optional + optional_size:
            return {"coffTimestamp": timestamp}
        debug_rva, debug_size = struct.unpack_from("<II", data, directory + 48)
        table = optional + optional_size

        def offset(rva):
            for index in range(sections):
                section = table + index * 40
                virtual_size, address, raw_size, raw = struct.unpack_from("<IIII", data, section + 8)
                if address <= rva < address + max(virtual_size, raw_size):
                    return raw + rva - address
            return None

        result = {"coffTimestamp": timestamp, "codeView": []}
        # Read the module MVID from the CLI metadata GUID heap when present.
        if directory + 120 <= optional + optional_size:
            cli_rva = struct.unpack_from("<I", data, directory + 112)[0]
            cli = offset(cli_rva) if cli_rva else None
            if cli is not None:
                metadata_rva = struct.unpack_from("<I", data, cli + 8)[0]
                root = offset(metadata_rva)
                if root is not None and data[root:root + 4] == b"BSJB":
                    version_length = struct.unpack_from("<I", data, root + 12)[0]
                    position = root + 16 + ((version_length + 3) & ~3)
                    stream_count = struct.unpack_from("<H", data, position + 2)[0]
                    position += 4
                    streams = {}
                    for _ in range(min(stream_count, 64)):
                        relative, size = struct.unpack_from("<II", data, position)
                        end = data.index(b"\0", position + 8, position + 40)
                        stream_name = data[position + 8:end].decode("ascii", "replace")
                        streams[stream_name] = (root + relative, size)
                        position = (end + 4) & ~3
                    tables = streams.get("#~", streams.get("#-"))
                    guid_heap = streams.get("#GUID")
                    if tables and guid_heap:
                        start = tables[0]
                        heap_flags = data[start + 6]
                        valid = struct.unpack_from("<Q", data, start + 8)[0]
                        if valid & 1:
                            table_data = start + 24 + 4 * bin(valid).count("1")
                            string_size = 4 if heap_flags & 1 else 2
                            guid_size = 4 if heap_flags & 2 else 2
                            mvid_index = int.from_bytes(
                                data[table_data + 2 + string_size:table_data + 2 + string_size + guid_size],
                                "little")
                            if 0 < mvid_index <= guid_heap[1] // 16:
                                guid_offset = guid_heap[0] + (mvid_index - 1) * 16
                                result["mvid"] = str(uuid.UUID(bytes_le=data[guid_offset:guid_offset + 16]))
        debug_offset = offset(debug_rva) if debug_rva else None
        if debug_offset is None:
            return result
        for index in range(min(debug_size // 28, 100)):
            entry = debug_offset + index * 28
            kind, size = struct.unpack_from("<II", data, entry + 12)
            pointer = struct.unpack_from("<I", data, entry + 24)[0]
            if kind == 2 and size >= 24 and data[pointer:pointer + 4] == b"RSDS":
                guid = str(uuid.UUID(bytes_le=data[pointer + 4:pointer + 20]))
                age = struct.unpack_from("<I", data, pointer + 20)[0]
                path = data[pointer + 24:pointer + size].split(b"\0", 1)[0].decode("utf-8", "replace")
                result["codeView"].append({"guid": guid, "age": age, "path": path})
        return result
    except (IndexError, ValueError, struct.error):
        return {"parseError": True}


def read_package(path):
    """Hash uncompressed entries and preserve ZIP metadata for separate comparison."""
    contents, metadata, order = {}, {}, []
    with zipfile.ZipFile(path) as archive:
        for entry in archive.infolist():
            name = entry.filename
            if name in contents:
                raise ValueError("Duplicate ZIP entry: " + name)
            contents[name] = archive.read(entry)
            order.append(name)
            metadata[name] = {
                "dateTime": entry.date_time, "compression": entry.compress_type,
                "flags": entry.flag_bits, "externalAttributes": entry.external_attr,
                "extra": entry.extra.hex(), "comment": entry.comment.hex(),
                "createSystem": entry.create_system, "createVersion": entry.create_version,
                "extractVersion": entry.extract_version,
            }
        comment = archive.comment.hex()

    # NuGet may generate a unique name for the OPC core-properties part.
    # Normalize only that part's name and its explicitly typed relationship target.
    normalized = dict(contents)
    core_part = None
    rels = contents.get("_rels/.rels")
    if rels:
        try:
            root = ET.fromstring(rels)
            matches = [element for element in root if element.get("Type") == CORE_TYPE]
            if len(matches) == 1:
                target = matches[0].get("Target", "")
                part = target.lstrip("/")
                if CORE_PART.fullmatch(part) and part in contents:
                    target_bytes = target.encode("utf-8")
                    if rels.count(target_bytes) == 1 and CORE_PLACEHOLDER not in contents:
                        normalized["_rels/.rels"] = rels.replace(
                            target_bytes, target.replace(part, CORE_PLACEHOLDER).encode("utf-8"))
                        normalized[CORE_PLACEHOLDER] = normalized.pop(part)
                        core_part = part
        except ET.ParseError:
            pass
    hashes = lambda entries: {name: digest(value) for name, value in entries.items()}
    return {
        "entries": hashes(contents), "normalizedEntries": hashes(normalized),
        "metadata": metadata, "order": order, "comment": comment, "corePart": core_part,
    }


def load_build(directory, expected_source):
    environment = json.loads((directory / "environment.json").read_text(encoding="utf-8-sig"))
    if environment.get("sourceCommit") != expected_source:
        raise ValueError("Build source does not match expected commit: " + str(directory))
    files = {path.name: path for path in (directory / "files").iterdir() if path.is_file()}
    missing = REQUIRED - files.keys()
    unexpected = files.keys() - REQUIRED - OPTIONAL
    if missing or unexpected:
        raise ValueError("Invalid output inventory. Missing: %s. Unexpected: %s." %
                         (sorted(missing), sorted(unexpected)))
    return environment, files


def compare(left, right, expected_source):
    env_a, files_a = load_build(left, expected_source)
    env_b, files_b = load_build(right, expected_source)
    artifacts = []
    for name in sorted(REQUIRED | OPTIONAL):
        a = files_a[name].read_bytes() if name in files_a else None
        b = files_b[name].read_bytes() if name in files_b else None
        row = {
            "name": name,
            "sha256A": digest(a) if a is not None else None,
            "sha256B": digest(b) if b is not None else None,
            "status": ("not generated" if a is None and b is None else
                       "missing in A" if a is None else "missing in B" if b is None else
                       "identical" if a == b else "different"),
        }
        if a is not None and b is not None and a != b:
            row["firstDifferentOffset"] = next(
                (index for index, pair in enumerate(zip(a, b)) if pair[0] != pair[1]),
                min(len(a), len(b)))
        if name.endswith((".dll", ".pdb")):
            for label, data, environment in (("A", a, env_a), ("B", b, env_b)):
                if data is None:
                    continue
                checkout = environment.get("checkoutPath", "")
                row["checkoutPathPresent" + label] = bool(checkout and any(
                    checkout.encode(encoding) in data for encoding in ("utf-8", "utf-16-le")))
                if name.endswith(".dll"):
                    row["pe" + label] = pe_details(data)
        artifacts.append(row)

    package_a, package_b = read_package(files_a[PACKAGE]), read_package(files_b[PACKAGE])
    entries_a, entries_b = package_a["entries"], package_b["entries"]
    for label, entries, files in (("A", entries_a, files_a), ("B", entries_b, files_b)):
        for name in NAMES:
            for extension in (".dll", ".xml"):
                filename = name + extension
                if entries.get("lib/net48/" + filename) != digest(files[filename].read_bytes()):
                    raise ValueError("Package payload differs from build %s: %s" % (label, filename))
    entry_differences = [
        {"name": name, "sha256A": entries_a.get(name), "sha256B": entries_b.get(name)}
        for name in sorted(entries_a.keys() | entries_b.keys())
        if entries_a.get(name) != entries_b.get(name)
    ]
    metadata_differences = [
        name for name in sorted(package_a["metadata"].keys() | package_b["metadata"].keys())
        if package_a["metadata"].get(name) != package_b["metadata"].get(name)
    ]
    package = {
        "entryBytesEqual": entries_a == entries_b,
        "opcCorePartNormalizedEqual": package_a["normalizedEntries"] == package_b["normalizedEntries"],
        "entryDifferences": entry_differences, "zipMetadataDifferences": metadata_differences,
        "zipOrderEqual": package_a["order"] == package_b["order"],
        "zipCommentEqual": package_a["comment"] == package_b["comment"],
        "corePartA": package_a["corePart"], "corePartB": package_b["corePart"],
    }
    return {"sourceCommit": expected_source, "environmentA": env_a, "environmentB": env_b,
            "artifacts": artifacts, "package": package}


def markdown(report):
    env_a, env_b = report["environmentA"], report["environmentB"]
    lines = ["# Clean Windows build comparison", "", "Source: " + report["sourceCommit"], "",
             "| Environment | A | B |", "|---|---|---|"]
    for key in ("imageOS", "imageVersion", "windowsVersion", "msbuildVersion",
                "compilerVersion", "nugetVersion", "checkoutPath"):
        def cell(value):
            return str(value).replace("|", "\\|").replace("\n", " ")
        lines.append("| %s | %s | %s |" % (key, cell(env_a.get(key)), cell(env_b.get(key))))
    lines += ["", "| Artifact | Raw bytes | SHA-256 A | SHA-256 B |",
              "|---|---|---|---|"]
    for row in report["artifacts"]:
        lines.append("| %s | %s | %s | %s |" % (
            row["name"], row["status"], row["sha256A"] or "—", row["sha256B"] or "—"))
    package = report["package"]
    lines += ["", "## Package comparisons", "",
              "- Uncompressed entry names and bytes equal: %s" % package["entryBytesEqual"],
              "- With generated OPC core-properties part name and target normalized: %s" %
              package["opcCorePartNormalizedEqual"],
              "- ZIP entry order equal: %s" % package["zipOrderEqual"],
              "- ZIP comment equal: %s" % package["zipCommentEqual"],
              "- Entries with differing ZIP metadata or presence: %s" % len(package["zipMetadataDifferences"]),
              "", "### Differing uncompressed entries", ""]
    if package["entryDifferences"]:
        lines.extend("- " + row["name"] for row in package["entryDifferences"])
    else:
        lines.append("None.")
    lines += ["", "Detailed PE/CodeView data, checkout-path observations, package entry hashes, "
              "compiler settings and dependency hashes are in report.json. "
              "Normalization does not establish raw package equality. "
              "Results apply only to these two jobs and this source commit.", ""]
    return "\n".join(lines)


def verify_release(report, left, right, source_epoch):
    """Check raw output equality and the settings used by the supported Release build."""
    errors = []
    environments = (report["environmentA"], report["environmentB"])
    toolchain = ("imageOS", "imageVersion", "windowsVersion", "msbuildVersion",
                 "compilerVersion", "nugetVersion", "targetingPackFiles", "restoredPackages")
    for key in toolchain:
        if not environments[0].get(key) or environments[0].get(key) != environments[1].get(key):
            errors.append("Toolchain or dependency evidence differs or is missing: " + key)

    for label, environment in zip(("A", "B"), environments):
        if environment.get("configuration") != "Release|Any CPU":
            errors.append(label + ": expected Release|Any CPU")
        root = environment.get("checkoutPath", "")
        settings = environment.get("projectSettings", [])
        if sorted(item.get("project", "") for item in settings) != sorted(NAMES):
            errors.append(label + ": incomplete production project settings")
        for project in settings:
            properties = project.get("properties", {})
            mapping = str(properties.get("PathMap", "")).rsplit("=", 1)
            if (str(properties.get("Deterministic", "")).lower() != "true" or
                    len(mapping) != 2 or not root or
                    ntpath.normcase(ntpath.normpath(mapping[0])) != ntpath.normcase(ntpath.normpath(root)) or
                    mapping[1] != "/_/recordsift"):
                errors.append(label + ": invalid deterministic settings for " + str(project.get("project")))
        tasks = environment.get("observedCompilerTaskParameters", [])
        if not any(re.match(r"Task Parameter:Deterministic=true(?:\s|$)", t, re.IGNORECASE) for t in tasks):
            errors.append(label + ": deterministic compiler task parameter missing")
        if not any(t.startswith("Task Parameter:PathMap=" + root + "=/_/recordsift") for t in tasks):
            errors.append(label + ": mapped compiler task parameter missing")

    required = REQUIRED | OPTIONAL
    rows = {row["name"]: row for row in report["artifacts"]}
    for name in sorted(required):
        if rows.get(name, {}).get("status") != "identical":
            errors.append("Raw output differs or is missing: " + name)

    # ZIP timestamps have two-second resolution. NuGet writes the supplied UTC time.
    try:
        date = datetime.fromtimestamp(int(source_epoch), timezone.utc)
        expected = (date.year, date.month, date.day, date.hour, date.minute, date.second // 2 * 2)
        for label, directory in (("A", left), ("B", right)):
            with zipfile.ZipFile(directory / "files" / PACKAGE) as archive:
                if not archive.infolist() or any(item.date_time != expected for item in archive.infolist()):
                    errors.append(label + ": package timestamps do not match the source commit")
    except (ValueError, OverflowError, OSError, zipfile.BadZipFile) as error:
        errors.append("Cannot verify package timestamp: " + str(error))
    return errors


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("left", type=Path)
    parser.add_argument("right", type=Path)
    parser.add_argument("--expected-source", required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--verify-release", action="store_true", help="Check supported Release outputs")
    parser.add_argument("--source-epoch", help="Source commit time in Unix seconds for release verification")
    args = parser.parse_args()
    if args.verify_release and (not args.source_epoch or not args.source_epoch.isdigit()):
        parser.error("--verify-release requires a numeric --source-epoch")
    if not re.fullmatch(r"[0-9a-f]{40}", args.expected_source):
        parser.error("Expected source must be a full lowercase Git SHA")
    report = compare(args.left, args.right, args.expected_source)
    args.output.mkdir(parents=True, exist_ok=True)
    (args.output / "report.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    (args.output / "report.md").write_text(markdown(report), encoding="utf-8")
    print(markdown(report))
    if args.verify_release:
        errors = verify_release(report, args.left, args.right, args.source_epoch)
        if errors:
            print("Release reproducibility verification failed:\n" + "\n".join(errors), file=sys.stderr)
            raise SystemExit(1)
        print("Supported Release outputs match byte for byte.")


if __name__ == "__main__":
    main()
