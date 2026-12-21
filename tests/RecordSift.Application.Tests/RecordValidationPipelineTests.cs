using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using RecordSift.Application.Importing;
using RecordSift.Domain.Diagnostics;
using RecordSift.Domain.Results;
using RecordSift.Domain.Schema;

namespace RecordSift.Application.Tests
{
    [TestFixture]
    [Category("Unit")]
    public sealed class RecordValidationPipelineTests
    {
        private static TypedImportResult<string> Process(
            IReadOnlyList<ImportDataRow> rows,
            Func<IReadOnlyDictionary<string, string>, string> map,
            bool failFast = false,
            DuplicateIdentifierRule<string> duplicate = null,
            IEnumerable<RecordValidationRule<string>> rules = null,
            CancellationToken token = default(CancellationToken))
        {
            var schema = new ImportSchema(new[] {
                new ExpectedColumn("Id", true, true),
                new ExpectedColumn("Value", true, true, null, 3),
                new ExpectedColumn("Default", false, false, "fallback")
            });
            var bindings = schema.BindHeaders(new[] { "Id", "Value" }).Bindings;
            return RecordValidationPipeline.Process(rows, bindings, schema, "source",
                map, null, duplicate, rules, "empty", "completed", "rejected",
                failFast, "stopped", token, "canceled");
        }

        private static ImportDataRow Row(int number, string id, string value)
        {
            return new ImportDataRow(number, new[] { id, value }, "Sheet", number + 4);
        }

        [Test]
        [Property("Verification", "Regression")]
        [Property("Requirement", "FR-028")]
        public void Process_PreservesValidationOrderProvenanceAndDuplicateState()
        {
            var mapped = new List<string>();
            var result = Process(new[] {
                Row(1, "1", "ok"), Row(2, "2", "long"),
                Row(3, "1", "ok"), Row(4, "3", "ok")
            }, values => {
                Assert.That(values["Default"], Is.EqualTo("fallback"));
                mapped.Add(values["Id"]);
                return values["Id"];
            }, duplicate: DuplicateIdentifierRule<string>.ForKey("Id", id => id),
                rules: new[] { new RecordValidationRule<string>("Id", id => id != "3") });

            Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
            Assert.That(result.Summary.ProcessedCount, Is.EqualTo(4));
            Assert.That(result.Summary.AcceptedCount, Is.EqualTo(1));
            Assert.That(result.AcceptedRecords, Is.EqualTo(new[] { "1" }));
            Assert.That(mapped, Is.EqualTo(new[] { "1", "1", "3" }));
            Assert.That(result.Diagnostics.Select(d => d.Code), Is.EqualTo(new[] {
                DiagnosticCodes.FieldLengthOutOfRange,
                DiagnosticCodes.DuplicateIdentifier,
                DiagnosticCodes.ValidationFailed
            }));
            Assert.That(result.Diagnostics.Select(d => d.Row), Is.EqualTo(new int?[] { 2, 3, 4 }));
            Assert.That(result.Diagnostics.Select(d => d.PhysicalRow), Is.EqualTo(new int?[] { 6, 7, 8 }));
            Assert.That(result.Diagnostics.Select(d => d.Worksheet), Is.All.EqualTo("Sheet"));
        }

        [TestCase(false)]
        [TestCase(true)]
        [Property("Verification", "Regression")]
        [Property("Requirement", "FR-028")]
        public void Process_OverflowIsSanitizedAndHonorsFailFast(bool failFast)
        {
            var mapped = new List<string>();
            var result = Process(new[] {
                Row(1, "1", "ok"), Row(2, "bad", "ok"), Row(3, "3", "ok")
            }, values => {
                string id = values["Id"];
                mapped.Add(id);
                if (id == "bad") throw new OverflowException("private input");
                return id;
            }, failFast);

            Assert.That(result.Status, Is.EqualTo(failFast ? ImportStatus.Stopped : ImportStatus.Completed));
            Assert.That(result.Summary.ProcessedCount, Is.EqualTo(failFast ? 2 : 3));
            Assert.That(result.AcceptedRecords, Is.EqualTo(failFast
                ? new[] { "1" } : new[] { "1", "3" }));
            Assert.That(mapped, Has.Count.EqualTo(failFast ? 2 : 3));
            Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
            Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.ConversionFailed));
            Assert.That(result.Diagnostics[0].Field, Is.Null);
            Assert.That(result.Diagnostics[0].PhysicalRow, Is.EqualTo(6));
        }

        [Test]
        [Property("Verification", "Regression")]
        [Property("Requirement", "FR-031")]
        public void Process_FailFastKeepsFirstRequiredErrorAndAcceptedPrefix()
        {
            var result = Process(new[] {
                Row(1, "1", "ok"), Row(2, "", ""), Row(3, "3", "ok")
            }, values => values["Id"], true);

            Assert.That(result.Status, Is.EqualTo(ImportStatus.Stopped));
            Assert.That(result.Message, Is.EqualTo("stopped"));
            Assert.That(result.Summary.ProcessedCount, Is.EqualTo(2));
            Assert.That(result.AcceptedRecords, Is.EqualTo(new[] { "1" }));
            Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
            Assert.That(result.Diagnostics[0].Field, Is.EqualTo("Id"));
            Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.RequiredFieldMissing));
        }

        [Test]
        [Property("Verification", "Regression")]
        [Property("Requirement", "FR-032")]
        public void Process_CancellationDuringLastMappingRetainsAcceptedRecord()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                var result = Process(new[] { Row(1, "1", "ok") }, values => {
                    cancellation.Cancel();
                    return values["Id"];
                }, token: cancellation.Token);

                Assert.That(result.Status, Is.EqualTo(ImportStatus.Canceled));
                Assert.That(result.Message, Is.EqualTo("canceled"));
                Assert.That(result.Summary.ProcessedCount, Is.EqualTo(1));
                Assert.That(result.AcceptedRecords, Is.EqualTo(new[] { "1" }));
                Assert.That(result.Diagnostics, Is.Empty);
            }
        }

        [Test]
        [Property("Verification", "Regression")]
        [Property("Requirement", "FR-022")]
        public void Process_RuleExceptionsAreNotClassifiedAsMappingFailures()
        {
            var error = new FormatException("rule failure");
            var rules = new[] {
                new RecordValidationRule<string>(null, id => { throw error; })
            };

            var actual = Assert.Throws<FormatException>(() =>
                Process(new[] { Row(1, "1", "ok") }, values => values["Id"], rules: rules));
            Assert.That(actual, Is.SameAs(error));
        }
    }
}
