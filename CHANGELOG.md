# Changelog

All notable changes to **Tamp.AzureFunctionsCoreTools** are documented in this file.

## [Unreleased]

## [0.2.1] - 2026-12-28 - SetDotnetCliParams reaches func

### Fixed

- **`Func.Publish` with `SetDotnetCliParams("--configuration Release")` published nothing and the target went green** ([#19](https://github.com/tamp-build/tamp-azure-functions-core-tools/issues/19)). func reads any argument that starts with a dash as an option of its own, so `--dotnet-cli-params` was left without a value. func then prints the help text of `publish` and exits with code 0, with no error message. A value that starts with a dash is now sent with a leading space, which is func's own documented way to pass it. `SetAdditionalPackages` had the same defect and has the same fix.

  **If you set either of these to a value that starts with a dash, your earlier deploys did not happen.** Check what is running before you upgrade: the next run will really publish.

### Changed

- **Values that func would answer with its help text now fail when the command is built**, with a message that names the option: a `--slot`, `--subscription`, `--dotnet-version` or `--management-url` that starts with a dash (every `azure functionapp` verb), and a `--dotnet-cli-params` or `--additional-packages` value with a space inside double quotes, such as `-p:Foo="a b"`. func documents no form that carries the last one; set the property in the project file, or build first and publish with `FuncBuildMode.NoBuild`.

### Documentation

- `DotnetCliParams` replaces func's default `--configuration release`, so other arguments alone give a Debug build. The XML docs and the README now say so.

## [0.2.0] - 2026-11-20 - .NET 11 in, .NET 8 and .NET 9 out

### Changed

- **Multi-targets `net10.0;net11.0`** instead of `net8.0;net9.0;net10.0` ([ADR 0015](https://github.com/tamp-build/tamp/blob/main/docs/adr/0015-target-framework-strategy.md)). .NET 11 shipped 2026-11-10 and .NET 8 and .NET 9 reached end of support the same day; the rule is to add a TFM the day a release ships and drop one the day Microsoft ends its support. `global.json` pins SDK 11.0.100.

  **If you target `net8.0` or `net9.0`, stay on the previous version** — this one carries no assets your project can resolve.

- **`Tamp.*` pinned to 1.21.0**, which carries a SARIF fix worth knowing about if this project's output is read as evidence: before 1.21.0, a SARIF result whose scanner omitted `level` was read as `none` — the least severe value — instead of the declared `warning`, on every runtime before net11 ([tamp#166](https://github.com/tamp-build/tamp/issues/166)).

- **Publishing moved to nuget.org trusted publishing (OIDC).** The `tamp_nuget_api_key` org secret expired 2026-11-01 along with every other pre-2026-08-17 nuget.org key. The publish job now mints a short-lived key from its own OIDC token, so there is no long-lived credential to rotate or leak.

## [0.1.2] — 2026-09-27

### Added

- Package now ships XML documentation files (`.xml`) alongside the assembly, so consumers get IntelliSense and API docs. (Mirrors [tamp-build/tamp#3](https://github.com/tamp-build/tamp/pull/50).)


## 0.1.1

- Object-init overloads on every Azure Functions Core Tools wrapper (TAM-161 satellite fanout).

## 0.1.0

- Initial release.
