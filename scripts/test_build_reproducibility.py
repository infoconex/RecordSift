"""Regression tests for the measurement comparison, using synthetic artifacts only."""

import json
import struct
import tempfile
import unittest
import uuid
import zipfile
from pathlib import Path

import compare_build_reproducibility as comparison

SOURCE = "a" * 40


def make_build(root, timestamp=(2025, 1, 1, 0, 0, 0), core=None):
    files = root / "files"
    files.mkdir(parents=True)
    (root / "environment.json").write_text(json.dumps({
        "sourceCommit": SOURCE, "checkoutPath": str(root),
    }), encoding="utf-8")
    with zipfile.ZipFile(files / comparison.PACKAGE, "w") as package:
        for name in comparison.NAMES:
            for extension in (".dll", ".xml"):
                filename = name + extension
                contents = ("test " + filename).encode()
                (files / filename).write_bytes(contents)
                package.writestr(zipfile.ZipInfo("lib/net48/" + filename, timestamp), contents)
        if core:
            part = "package/services/metadata/core-properties/" + core + ".psmdcp"
            rel = ('<Relationships><Relationship Type="' + comparison.CORE_TYPE +
                   '" Target="/' + part + '" /></Relationships>')
            package.writestr(zipfile.ZipInfo("_rels/.rels", timestamp), rel)
            package.writestr(zipfile.ZipInfo(part, timestamp), b"core properties")
    return root


class ComparisonTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)

    def tearDown(self):
        self.temp.cleanup()

    def test_identical_outputs_and_absent_symbols(self):
        a = make_build(self.root / "a")
        b = make_build(self.root / "b")
        report = comparison.compare(a, b, SOURCE)
        self.assertTrue(report["package"]["entryBytesEqual"])
        self.assertTrue(report["package"]["opcCorePartNormalizedEqual"])
        self.assertEqual(5, sum(row["status"] == "not generated" for row in report["artifacts"]))
        self.assertFalse(any(row["status"] == "different" for row in report["artifacts"]))

    def test_zip_metadata_does_not_hide_raw_difference(self):
        a = make_build(self.root / "a")
        b = make_build(self.root / "b", timestamp=(2026, 1, 1, 0, 0, 0))
        report = comparison.compare(a, b, SOURCE)
        package = report["package"]
        self.assertTrue(package["entryBytesEqual"])
        self.assertTrue(package["zipMetadataDifferences"])
        row = next(row for row in report["artifacts"] if row["name"] == comparison.PACKAGE)
        self.assertEqual("different", row["status"])

    def test_generated_core_part_name_is_normalized_only_for_opc_comparison(self):
        a = make_build(self.root / "a", core="a" * 32)
        b = make_build(self.root / "b", core="b" * 32)
        report = comparison.compare(a, b, SOURCE)["package"]
        self.assertFalse(report["entryBytesEqual"])
        self.assertTrue(report["opcCorePartNormalizedEqual"])

    def test_wrong_source_is_rejected(self):
        a = make_build(self.root / "a")
        b = make_build(self.root / "b")
        with self.assertRaisesRegex(ValueError, "source"):
            comparison.compare(a, b, "b" * 40)

    def test_missing_required_output_is_rejected(self):
        a = make_build(self.root / "a")
        b = make_build(self.root / "b")
        (b / "files" / (comparison.NAMES[0] + ".dll")).unlink()
        with self.assertRaisesRegex(ValueError, "inventory"):
            comparison.compare(a, b, SOURCE)

    def test_package_payload_must_match_own_build(self):
        a = make_build(self.root / "a")
        b = make_build(self.root / "b")
        (b / "files" / (comparison.NAMES[0] + ".dll")).write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "payload"):
            comparison.compare(a, b, SOURCE)

    def test_pdb_difference_is_reported(self):
        a = make_build(self.root / "a")
        b = make_build(self.root / "b")
        name = comparison.NAMES[0] + ".pdb"
        (a / "files" / name).write_bytes(str(a).encode())
        report = comparison.compare(a, b, SOURCE)
        row = next(row for row in report["artifacts"] if row["name"] == name)
        self.assertEqual("missing in B", row["status"])
        self.assertTrue(row["checkoutPathPresentA"])

    def test_pe_timestamp_codeview_and_module_id(self):
        data = bytearray(2048)
        data[:2] = b"MZ"
        struct.pack_into("<I", data, 0x3C, 0x80)
        data[0x80:0x84] = b"PE\0\0"
        struct.pack_into("<H", data, 0x86, 1)
        struct.pack_into("<I", data, 0x88, 123)
        struct.pack_into("<H", data, 0x94, 224)
        optional = 0x98
        struct.pack_into("<H", data, optional, 0x10B)
        directory = optional + 96
        struct.pack_into("<II", data, directory + 48, 0x2000, 28)
        struct.pack_into("<I", data, directory + 112, 0x2040)
        struct.pack_into("<IIII", data, optional + 224 + 8, 0x600, 0x2000, 0x600, 0x200)
        struct.pack_into("<II", data, 0x200 + 12, 2, 30)
        struct.pack_into("<I", data, 0x200 + 24, 0x300)
        module = uuid.UUID("00112233-4455-6677-8899-aabbccddeeff")
        data[0x300:0x304] = b"RSDS"
        data[0x304:0x314] = module.bytes_le
        struct.pack_into("<I", data, 0x314, 1)
        data[0x318:0x31E] = b"x.pdb\0"
        struct.pack_into("<I", data, 0x240 + 8, 0x2180)
        root = 0x300 + 0x80
        data[root:root + 4] = b"BSJB"
        struct.pack_into("<I", data, root + 12, 4)
        struct.pack_into("<H", data, root + 22, 2)
        position = root + 24
        struct.pack_into("<II", data, position, 0x60, 64)
        data[position + 8:position + 12] = b"#~\0\0"
        position += 12
        struct.pack_into("<II", data, position, 0xA0, 16)
        data[position + 8:position + 16] = b"#GUID\0\0\0"
        tables = root + 0x60
        struct.pack_into("<Q", data, tables + 8, 1)
        struct.pack_into("<I", data, tables + 24, 1)
        struct.pack_into("<H", data, tables + 28 + 4, 1)
        data[root + 0xA0:root + 0xB0] = module.bytes_le
        result = comparison.pe_details(bytes(data))
        self.assertEqual(123, result["coffTimestamp"])
        self.assertEqual(str(module), result["mvid"])
        self.assertEqual("x.pdb", result["codeView"][0]["path"])


if __name__ == "__main__":
    unittest.main()
