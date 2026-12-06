# AgriSharp.IsoXml

A .NET library for reading, writing, converting and validating ISOXML task data (ISO 11783-10).

> **Status:** early prototype. The API is not stable and no package is published yet.

## Goals

- A hand-written, idiomatic object model (`IsoTask`, `IsoCustomer`, …) with typed references, enums and nullability.
- Lossless round trips: proprietary content, original formatting and element order are preserved (XML comments and processing instructions are not, as they carry no data).
- Diagnostics instead of exceptions for problems in the data.
- Async I/O over any storage (folders, zip files, memory).
- Support for ISOXML versions 3 and 4, and conversion between them.
- Targets .NET 10 and .NET Standard 2.0 (.NET Framework 4.7.2 and later).

## Building

Requires the .NET 10 SDK.

```shell
dotnet build
dotnet test
```

## Repository layout

| Folder | Contents |
|---|---|
| `src/AgriSharp.IsoXml` | The library |
| `src/AgriSharp.IsoXml.Generators` | Build-time source generator that produces the XML serializer from the model's mapping attributes (not published) |
| `tests/AgriSharp.IsoXml.Tests` | Tests (xUnit v3), run on .NET 10 and .NET Framework |
| `samples/AgriSharp.IsoXml.Samples` | Usage examples, also run by the tests |

## Licence

Apache License 2.0, see [LICENSE](LICENSE).
