# Spreadsheet-oriented diagnostic reporting review

[EQ-009 / issue #318](https://github.com/infoconex/RecordSift/issues/318) evaluates an optional reporting capability. [FR-038](../scenarios/functional/FR-038.md) specifies lossless diagnostic CSV. [Issue #200](https://github.com/infoconex/RecordSift/issues/200) records the owner’s acceptance of its residual spreadsheet interpretation risk for release 0.1.

## Current behavior

The [CSV serializer](https://github.com/infoconex/RecordSift/blob/885c77f39cb304a314d08741c91ac5510f6ecd23/src/RecordSift.Infrastructure.Reporting/CsvImportResultSerializerAdapter.cs#L46-L110) emits diagnostic metadata in a fixed order, with delimiter, quote and newline escaping. It does not inspect accepted records or caller status messages. Caller-controlled source, field and worksheet identifiers can contain formula-like text. Source identifiers receive [path redaction](https://github.com/infoconex/RecordSift/blob/885c77f39cb304a314d08741c91ac5510f6ecd23/src/RecordSift.Infrastructure.Reporting/SafeReportingSourceIdentifier.cs), which does not generally neutralize formulas. CSV quoting preserves data for a CSV parser and does not establish spreadsheet safety.

The risk arises when a consumer opens untrusted output in software that interprets cells. This review establishes the data path through source inspection and the existing round-trip contract. It does not claim an Excel or LibreOffice execution test.

## Options

| Option | Value | Cost or limitation |
|---|---|---|
| Retain the machine-interchange contract and document text-only import | Preserves exact metadata and existing integrations | Consumers must configure their spreadsheet import safely or use another representation |
| Add a separately selected spreadsheet-oriented export | Could help users who routinely open diagnostic reports in spreadsheets | Changes field values or output format, needs a defined threat model and client verification, and may create a false sense of universal safety |
| Change the existing CSV output | May reduce interpretation in some clients | Breaks lossless round trips and existing integrations, so it is outside the accepted contract |

## Recommendation

Defer a new mode until a consumer need and supported spreadsheet applications are identified. Keep the existing warning and lossless behavior. If users need a spreadsheet view, propose a separate functional requirement and obtain owner approval for its name, API, output semantics and supported clients. A prefix such as an apostrophe is not a universal guarantee across import paths or locales.

A future acceptance plan should cover all caller-controlled columns, leading formula characters, whitespace and control characters, embedded quotes, delimiters, CR/LF, Unicode, alternate delimiters and empty values. Verify the selected behavior in each supported spreadsheet application and import path. Independently re-read the machine-interchange output to confirm unchanged values and retain JSON/API compatibility checks. Document any transformations and the remaining limitations. No reporting API or serialized value changes are included in this review.
