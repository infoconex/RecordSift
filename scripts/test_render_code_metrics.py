"""Regression tests for the metrics summary and lexical estimates."""

import json
from pathlib import Path
import tempfile
import unittest

from render_code_metrics import lexical_counts, metrics, source_files, summarize, markdown


def metric_xml():
    return """<Metrics>
      <Metric Name="SourceLines" Value="12" />
      <Metric Name="ExecutableLines" Value="5" />
      <Metric Name="CyclomaticComplexity" Value="3" />
      <Metric Name="MaintainabilityIndex" Value="80" />
    </Metrics>"""


class CodeMetricsTests(unittest.TestCase):
    def test_summary_uses_assembly_and_method_metrics(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            output = root / "output"
            output.mkdir()
            manifest = []
            for group, name in (("src", "Production"), ("tests", "Tests")):
                folder = root / group / name
                folder.mkdir(parents=True)
                (folder / "Example.cs").write_text("public class Example {}\n", encoding="utf-8")
                (folder / (name + ".csproj")).write_text(
                    '<Project><ItemGroup><Compile Include="Example.cs" /></ItemGroup></Project>',
                    encoding="utf-8",
                )
                report = name + ".metrics.xml"
                (output / report).write_text(
                    f'<CodeMetricsReport><Targets><Target Name="{name}.csproj"><Assembly>' + metric_xml() +
                    "<Namespaces><Namespace><Types><NamedType><Members><Method "
                    'Name="Example.Run" File="' + str(folder / "Example.cs") + '" Line="1">' +
                    metric_xml() + "</Method></Members></NamedType></Types></Namespace>"
                    "</Namespaces></Assembly></Target></Targets></CodeMetricsReport>",
                    encoding="utf-8",
                )
                manifest.append({"project": f"{group}/{name}/{name}.csproj", "report": report, "target": name + ".csproj"})
            (output / "projects.json").write_text(json.dumps(manifest), encoding="utf-8")
            (output / "build-warnings.log").write_text("", encoding="utf-8")
            result = summarize(root, output)
            self.assertEqual(len(result["projects"]), 2)
            self.assertEqual(result["projects"][0]["estimated_class_declarations"], 1)
            self.assertEqual(result["production_hotspots"][0]["complexity"], 3)
            self.assertIn("src/Production/Example.cs:1", markdown(result))

    def test_missing_metrics_and_unsupported_compile_items_fail(self):
        import xml.etree.ElementTree as ET
        with self.assertRaises(ValueError):
            metrics(ET.fromstring("<Assembly><Metrics /></Assembly>"))
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            (root / "project.csproj").write_text(
                '<Project><Compile Include="*.cs" /></Project>', encoding="utf-8")
            with self.assertRaises(ValueError):
                source_files(root, "project.csproj")

    def test_lexical_counts_and_cross_file_repetition(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            first, second = root / "A.cs", root / "B.cs"
            repeated = "\n".join("ExecuteOperationWithAnIdenticalName();" for _ in range(5))
            first.write_text("public class Example {}\n" + repeated, encoding="utf-8")
            second.write_text("internal interface IExample {}\n" + repeated, encoding="utf-8")
            classes, interfaces, blocks = lexical_counts([first, second], root, True)
            self.assertEqual((classes, interfaces), (1, 1))
            self.assertEqual(len(blocks), 1)


if __name__ == "__main__":
    unittest.main()
