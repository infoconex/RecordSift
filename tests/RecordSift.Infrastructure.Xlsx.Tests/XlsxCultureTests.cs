using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using RecordSift.Application.Importing.Xlsx;
using RecordSift.Application.Mapping;
using RecordSift.Application.Ports.Xlsx;
using RecordSift.Domain.Diagnostics;
using RecordSift.Domain.Results;
using RecordSift.Domain.Schema;
using RecordSift.Infrastructure.Xlsx;

namespace RecordSift.Infrastructure.Xlsx.Tests
{
    [TestFixture]
    [Category("Integration")]
    public sealed class XlsxCultureTests : XlsxImporterTestSupport
    {
        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "NFR-004")]
        [Property("Scenario", "NFR-004-SC02")]
        public void NFR_004_SC02_XlsxExplicitMappingIgnoresAmbientCulture()
        {
            var originalCulture = CultureInfo.CurrentCulture;
            var originalUiCulture = CultureInfo.CurrentUICulture;
            try
            {
                foreach (var cultureName in new[] { "en-US", "fr-FR", "de-DE" })
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);
                    using (var stream = new MemoryStream(Convert.FromBase64String(ValidWorkbook)))
                    {
                        var result = CreateImporter().Import(stream, 4096, Schema(), "stable-xlsx");
                        Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                        Assert.That(result.Summary.ProcessedCount, Is.EqualTo(3));
                        Assert.That(result.Summary.AcceptedCount, Is.EqualTo(2));
                        Assert.That(result.Summary.RejectedCount, Is.EqualTo(1));
                        Assert.That(result.AcceptedRecords[0].Name, Is.EqualTo("Alice"));
                        Assert.That(result.AcceptedRecords[1].Name, Is.EqualTo("Bob"));
                        Assert.That(result.Diagnostics[0].Code,
                            Is.EqualTo(DiagnosticCodes.ConversionFailed));
                        Assert.That(result.Diagnostics[0].PhysicalRow, Is.EqualTo(4));
                    }
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
                CultureInfo.CurrentUICulture = originalUiCulture;
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "NFR-005")]
        [Property("Scenario", "NFR-005-SC01")]
        public void NFR_005_SC01_RealXlsxUsesExplicitFrenchDecimalAndDateConversion()
        {
            var result = ImportCultureWorkbook();
            Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
            Assert.That(result.Summary.ProcessedCount, Is.EqualTo(3));
            Assert.That(result.Summary.AcceptedCount, Is.EqualTo(2));
            Assert.That(result.Summary.RejectedCount, Is.EqualTo(1));
            Assert.That(result.AcceptedRecords[0].Id, Is.EqualTo(1));
            Assert.That(result.AcceptedRecords[0].Amount, Is.EqualTo(12.50m));
            Assert.That(result.AcceptedRecords[0].OrderDate,
                Is.EqualTo(new DateTime(2025, 12, 31)));
            Assert.That(result.AcceptedRecords[1].Id, Is.EqualTo(3));
            Assert.That(result.AcceptedRecords[1].Amount, Is.EqualTo(7.25m));
            Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.ConversionFailed));
            Assert.That(result.Diagnostics[0].Field, Is.EqualTo("Amount"));
            Assert.That(result.Diagnostics[0].Row, Is.EqualTo(2));
            Assert.That(result.Diagnostics[0].PhysicalRow, Is.EqualTo(3));
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "NFR-005")]
        [Property("Scenario", "NFR-005-SC02")]
        public void NFR_005_SC02_RealXlsxExplicitCultureRemainsStableAcrossAmbientChanges()
        {
            var originalCulture = CultureInfo.CurrentCulture;
            var originalUiCulture = CultureInfo.CurrentUICulture;
            try
            {
                foreach (var name in new[] { "en-US", "de-DE", "fr-FR" })
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);
                    var result = ImportCultureWorkbook();
                    Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                    Assert.That(result.Summary.ProcessedCount, Is.EqualTo(3));
                    Assert.That(result.Summary.AcceptedCount, Is.EqualTo(2));
                    Assert.That(result.Summary.RejectedCount, Is.EqualTo(1));
                    Assert.That(result.AcceptedRecords[0].Amount, Is.EqualTo(12.50m));
                    Assert.That(result.AcceptedRecords[0].OrderDate,
                        Is.EqualTo(new DateTime(2025, 12, 31)));
                    Assert.That(result.AcceptedRecords[1].Amount, Is.EqualTo(7.25m));
                    Assert.That(result.Diagnostics[0].Code,
                        Is.EqualTo(DiagnosticCodes.ConversionFailed));
                    Assert.That(result.Diagnostics[0].Row, Is.EqualTo(2));
                    Assert.That(result.Diagnostics[0].PhysicalRow, Is.EqualTo(3));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
                CultureInfo.CurrentUICulture = originalUiCulture;
            }
        }
    }
}
