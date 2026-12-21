using System.IO;
using System.Threading;
using NUnit.Framework;
using RecordSift.Application.Importing.Csv;
using RecordSift.Domain.Results;
using RecordSift.Domain.Schema;
using RecordSift.Infrastructure.Csv;

namespace RecordSift.Infrastructure.Csv.Tests
{
    [TestFixture]
    [Category("Integration")]
    public sealed class CsvCancellationTests
    {
        private sealed class Customer
        {
            public string Name { get; set; }
        }

        private sealed class CancelingReader : TextReader
        {
            private readonly StringReader _reader;
            private readonly CancellationTokenSource _cancellation;

            internal CancelingReader(string text, CancellationTokenSource cancellation)
            {
                _reader = new StringReader(text);
                _cancellation = cancellation;
            }

            internal int ReadCalls { get; private set; }
            internal bool Disposed { get; private set; }

            public override int Read(char[] buffer, int index, int count)
            {
                ReadCalls++;
                _cancellation.Cancel();
                return _reader.Read(buffer, index, count);
            }

            public override int Read()
            {
                ReadCalls++;
                _cancellation.Cancel();
                return _reader.Read();
            }

            public override int Peek()
            {
                return _reader.Peek();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    Disposed = true;
                    _reader.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "FR-032")]
        [Property("Scenario", "FR-032-SC01")]
        public void FR_032_SC01_CancellationDuringCsvReadReturnsWithoutMappingAndLeavesReaderOpen()
        {
            using (var cancellation = new CancellationTokenSource())
            using (var source = new CancelingReader("Name\r\nAlice\r\nBob", cancellation))
            {
                var mapped = 0;
                var importer = new CsvImporter<Customer>(new CsvRecordReaderAdapter(), values =>
                {
                    mapped++;
                    return new Customer { Name = values["Name"] };
                });
                var schema = new ImportSchema(new[] { new ExpectedColumn("Name", true, true) });
                var result = importer.Import(source, 4096, schema, CsvHeaderPolicy.WithHeader,
                    "cancel-during-read", null, null, false, cancellation.Token);

                Assert.That(source.ReadCalls, Is.GreaterThan(0));
                Assert.That(source.Disposed, Is.False);
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Canceled));
                Assert.That(result.Summary.ProcessedCount, Is.Zero);
                Assert.That(result.AcceptedRecords, Is.Empty);
                Assert.That(result.Diagnostics, Is.Empty);
                Assert.That(mapped, Is.Zero);
            }
        }
    }
}
