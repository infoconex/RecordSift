using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using RecordSift.Application.Importing;
using RecordSift.Application.Importing.Csv;
using RecordSift.Application.Importing.Xlsx;
using RecordSift.Application.Mapping;
using RecordSift.Domain.Diagnostics;
using RecordSift.Domain.Results;
using RecordSift.Domain.Schema;
using RecordSift.Infrastructure.Csv;
using RecordSift.Infrastructure.Reporting;
using RecordSift.Infrastructure.Xlsx;

namespace RecordSift.Benchmarks
{
    internal sealed class BenchmarkRun
    {
        private const int MaxWorkbookBytes = 64 * 1024 * 1024;
        private readonly string _mode;
        private readonly string _format;
        private readonly BenchmarkDataset _data;
        private readonly ImportSchema _schema;
        private readonly PrimitivePropertyMapper<BenchmarkCustomer> _mapper;
        private readonly IReadOnlyList<SourceColumnBinding> _bindings;
        private readonly RecordValidationRule<BenchmarkCustomer> _rule;
        private readonly DuplicateIdentifierRule<BenchmarkCustomer> _duplicateRule;
        private readonly TypedImportResult<BenchmarkCustomer> _report;

        internal BenchmarkRun(string mode, string format, BenchmarkDataset data)
        {
            _mode = mode;
            _format = format;
            _data = data;
            _schema = new ImportSchema(new[]
            {
                new ExpectedColumn("Name", true, true),
                new ExpectedColumn("Id", true, true)
            });
            _bindings = _schema.BindHeaders(new[] { "Name", "Id" }).Bindings;
            _mapper = new PrimitivePropertyMapper<BenchmarkCustomer>(
                new PropertyMappingSchema(_schema, new[]
                {
                    new SourcePropertyMapping("Name", "Name"),
                    new SourcePropertyMapping("Id", "Id")
                }), CultureInfo.InvariantCulture);
            _rule = new RecordValidationRule<BenchmarkCustomer>("Name",
                customer => !string.IsNullOrEmpty(customer.Name));
            _duplicateRule = DuplicateIdentifierRule<BenchmarkCustomer>.ForKey("Id", c => c.Id);
            if (mode == "json" || mode == "csv-report")
            {
                var accepted = new List<BenchmarkCustomer>();
                var errors = new List<ImportDiagnostic>();
                for (var i = 0; i < data.Count; i++)
                {
                    if (BenchmarkDataset.IsInvalid(i, data.InvalidPercent))
                        errors.Add(ImportDiagnostic.ForRecord(i + 1, "Name", DiagnosticCodes.RequiredFieldMissing));
                    else
                        accepted.Add(new BenchmarkCustomer { Name = "Customer", Id = i + 1 });
                }
                _report = new TypedImportResult<BenchmarkCustomer>("benchmark",
                    ImportResult.Completed(data.Count, errors), accepted, "benchmark");
            }
        }

        internal long CancellationTimestamp { get; private set; }

        internal object Execute()
        {
            CancellationTimestamp = 0;
            switch (_mode)
            {
                case "import":
                case "cancel-read":
                case "cancel-record":
                    return Import();
                case "pipeline":
                    return RecordValidationPipeline.Process(_data.Rows, _bindings, _schema,
                        "benchmark", _mapper.Map, null, null, null, "empty", "completed", "rejected");
                case "validate":
                    var errors = 0;
                    for (var i = 0; i < _data.Count; i++)
                        errors += _schema.ValidateRequiredValues(_data.Values[i], i + 1).Count;
                    return errors;
                case "mapping":
                    var mapped = 0;
                    foreach (var values in _data.Values)
                    {
                        try
                        {
                            _mapper.Map(values);
                            mapped++;
                        }
                        catch (FieldConversionException)
                        {
                        }
                    }
                    return mapped;
                case "rules":
                    var rejected = 0;
                    for (var i = 0; i < _data.Customers.Count; i++)
                        if (_rule.Validate(_data.Customers[i], i + 1) != null) rejected++;
                    return rejected;
                case "duplicates":
                    var check = _duplicateRule.CreateValidator();
                    var duplicates = 0;
                    for (var i = 0; i < _data.Customers.Count; i++)
                        if (check(_data.Customers[i], i + 1, null) != null) duplicates++;
                    return duplicates;
                case "diagnostics":
                    var diagnostics = new List<ImportDiagnostic>();
                    for (var i = 0; i < _data.Count; i++)
                        if (BenchmarkDataset.IsInvalid(i, _data.InvalidPercent))
                            diagnostics.Add(ImportDiagnostic.ForRecord(i + 1, "Name",
                                DiagnosticCodes.RequiredFieldMissing));
                    return ImportResult.Completed(_data.Count, diagnostics);
                case "json":
                    return new JsonImportResultSerializerAdapter().Serialize(_report);
                case "csv-report":
                    return new CsvImportResultSerializerAdapter().Serialize(_report);
                default:
                    throw new InvalidOperationException("Unknown benchmark mode.");
            }
        }

        private TypedImportResult<BenchmarkCustomer> Import()
        {
            using (var probe = new CancellationProbe())
            {
                var mapped = 0;
                Func<IReadOnlyDictionary<string, string>, BenchmarkCustomer> map = _mapper.Map;
                if (_mode == "cancel-record")
                    map = values =>
                    {
                        if (++mapped == Math.Max(1, _data.Count / 4)) probe.Signal();
                        return _mapper.Map(values);
                    };

                var token = _mode == "import" ? CancellationToken.None : probe.Token;
                TypedImportResult<BenchmarkCustomer> result;
                if (_format == "csv")
                {
                    var importer = new CsvImporter<BenchmarkCustomer>(new CsvRecordReaderAdapter(), map);
                    using (TextReader reader = _mode == "cancel-read"
                        ? (TextReader)new CancelingTextReader(_data.Csv, probe)
                        : new StringReader(_data.Csv))
                        result = importer.Import(reader, _data.Csv.Length, _schema,
                            CsvHeaderPolicy.WithHeader, "benchmark", null, null, false, token);
                }
                else
                {
                    var importer = new XlsxImporter<BenchmarkCustomer>(new XlsxWorksheetReaderAdapter(), map);
                    using (Stream stream = _mode == "cancel-read"
                        ? (Stream)new CancelingStream(_data.Workbook, probe)
                        : new MemoryStream(_data.Workbook, false))
                        result = importer.Import(stream, MaxWorkbookBytes, _schema, "benchmark",
                            null, null, false, token);
                }
                CancellationTimestamp = probe.Timestamp;
                return result;
            }
        }

        internal void Verify(object result)
        {
            if (_mode == "cancel-read" || _mode == "cancel-record")
            {
                var canceled = (TypedImportResult<BenchmarkCustomer>)result;
                if (canceled.Status != ImportStatus.Canceled || CancellationTimestamp == 0)
                    throw new InvalidOperationException("Cancellation was not observed.");
            }
            else if (_mode == "import" || _mode == "pipeline")
            {
                var completed = (TypedImportResult<BenchmarkCustomer>)result;
                if (completed.Status != ImportStatus.Completed ||
                    completed.Summary.ProcessedCount != _data.Count ||
                    completed.Summary.RejectedCount != _data.InvalidCount)
                    throw new InvalidOperationException("Unexpected import result.");
            }
            else if (_mode == "validate" || _mode == "rules")
            {
                if ((int)result != _data.InvalidCount)
                    throw new InvalidOperationException("Unexpected validation count.");
            }
            else if (_mode == "mapping")
            {
                if ((int)result != _data.Count - _data.InvalidCount)
                    throw new InvalidOperationException("Unexpected mapping count.");
            }
            else if (_mode == "duplicates")
            {
                if ((int)result != _data.DuplicateCount)
                    throw new InvalidOperationException("Unexpected duplicate count.");
            }
            else if (_mode == "diagnostics")
            {
                if (((ImportResult)result).Summary.RejectedCount != _data.InvalidCount)
                    throw new InvalidOperationException("Unexpected diagnostic count.");
            }
            else if (string.IsNullOrEmpty((string)result))
                throw new InvalidOperationException("Empty report.");
        }
    }
}
