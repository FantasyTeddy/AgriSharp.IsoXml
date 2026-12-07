# Contributing

Thank you for helping. Bug reports, questions and fixes are welcome.

## Issues and pull requests

- **Bugs:** open an issue with what you did, what you expected and what happened. If a task data set shows the
  problem, reduce it to the smallest `TASKDATA.XML` that still does, and remove anything confidential. Do not attach
  data you may not share.
- **Small fixes** (a bug, a wrong message, documentation): a pull request is welcome directly.
- **Features and API changes:** open an issue first, so that we can agree on the approach before you spend time on
  it. The library is at 0.x, and its API is kept consistent across the whole model.

## Building and testing

Requires the .NET 10 SDK.

```shell
dotnet build
dotnet test
```

- The tests run on .NET 10 and, on Windows, also on .NET Framework 4.7.2. CI runs them on Linux and Windows.
- Some tests use public ISOXML sample data from other repositories, downloaded at pinned commits into `.testfiles/`
  on the first run. Without a network they are skipped; set `AGRISHARP_REQUIRE_TEST_FILES=1` to make them fail
  instead.
- The build treats warnings as errors, including the analyzers' code style rules.

## What a change includes

- **A test** for every fix and every new behaviour.
- **Public API:** a change to the public API shows up as a build error until `src/AgriSharp.IsoXml/PublicAPI.Unshipped.txt`
  lists it. Your IDE's code fix for RS0016 adds the line. Public members need XML documentation.
- **Diagnostics:** a new or changed diagnostic is described in `IsoXmlDiagnostics`, with its arguments. The test
  `DiagnosticCatalogTests` then rewrites `docs/diagnostics.md`; commit the result.
- **Docs and samples:** update the page under `docs/` or the sample that describes the behaviour you change.

## Conventions

- **Sources for ISOXML rules.** ISOXML behaviour is not invented. State where a rule comes from: ISO 11783-10 or
  its schemas, other implementations (name them in the pull request), or an assumption, and say which.
- **No third-party data in the repository.** Task data sets from elsewhere and DDI data are not committed; tests
  build their own data, and real-world sets are referenced by the manifest in
  `tests/AgriSharp.IsoXml.Tests/RealWorld/`.
- **Async I/O** throughout, with `ConfigureAwait(false)` in the library.
- **Problems in the data are diagnostics, not exceptions.** Exceptions are for invalid arguments, invalid calls and
  failures of the storage.
- Text files use LF line endings and UTF-8; `.gitattributes` and `.editorconfig` set this up.

## Licence

The project is licensed under the Apache License 2.0. By contributing, you agree that your contribution is
licensed under the same terms (section 5 of the licence).
