# ObjectMapper
Object Mapper, an implementation inspired by FP's Algebraic Data Types to help reduce dependencies and thus increase reusabliliy.

## Supported runtimes

Xania.ObjectMapper ships one .NET Standard 2.0 library for modern .NET and
.NET Framework 4.7.2 or later. It requires no additional runtime packages.

## Build and test

On pushes and pull requests, CI builds and checks the solution on Windows
and Linux using the SDK in `global.json`. Both run the `net10.0` suite.
Windows also runs the `net472` suite and logs the installed .NET Framework
runtime (4.7.2 or later) separately from the compile target.

To run the full set locally on Windows, use the commands below. On Linux,
append `-f net10.0` to the test command.

```powershell
dotnet restore Xania.ObjectMapper.sln
dotnet build Xania.ObjectMapper.sln -c Release --no-restore
dotnet format Xania.ObjectMapper.sln --no-restore --verify-no-changes
dotnet test Xania.ObjectMapper.sln -c Release --no-build
```

All 20 baseline tests and all [Json.NET comparison](tests/JsonNetCompatibility.md)
cases should pass without skips on `net472` and `net10.0`. The
[legacy baseline](tests/MappingBaseline.md) documents the original circular-reference failure.

## Verify the NuGet package

Run this from the repository root in PowerShell on Windows or Linux.
Windows also needs the .NET Framework 4.7.2 targeting pack.

```powershell
./tests/Test-Package.ps1
```

The script packs Release, checks the manifest and [package readme](src/Xania.ObjectMapper/README.md),
then builds and runs the mapping example for the same targets tested on
that platform. Each run creates a
local feed under `artifacts/package-test` and uses separate, empty package
folders for each consumer. It verifies the package and DLL hashes.
CI retains each platform's verified package as a workflow artifact.
Nothing is published to NuGet.

## Code quality and nullability

Both projects use C# 14 and the .NET 10 analyzer baseline. The build treats
warnings as errors and enforces the formatting and naming rules in
`.editorconfig`. Run each command above as a separate CI step.

`Map<T>()` and `Map(typeof(T))` return a `MappingResult` with a status of
`Success`, `NoMatch` or `Failure`. Read `Value` on success and `Error` on
failure. A null source succeeds for reference and nullable targets and
fails for non-nullable value types. Both `MapTo` forms return the successful
value or throw `MappingException`. See the [migration notes](tests/MappingBaseline.md#entry-point-changes-in-37).

Use `Mapper.Default.Populate(source, destination)` to update an existing
object and receive a `MappingResult` for that instance. Only selected members
are updated. A configured `ObjectMapping` supplies the member selection.
A selected custom mapping without an `ObjectMapping` member plan yields
`NoMatch` for Populate. A selected null clears a nullable or reference member, and a
conversion failure leaves the existing destination untouched. Exceptions
from property setters can still occur after earlier assignments.
`MappingException.Path` identifies the failing input member or collection
element. It is empty for a failure at the root.

The following cases use the null-forgiving operator.

- Object initializers supply `PropertyDependency.Property` and
  `GenericDependency.Name` and `TargetType` before the mapper uses them.
- After an `IsSome` check, the payload has the declared generic type, which
  can itself allow null. The option array helper always supplies an array
  on success.
