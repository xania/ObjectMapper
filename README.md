# ObjectMapper

Xania.ObjectMapper copies matching properties and converts values to their
destination types. In this example, `MapTo<Person>()` converts the string
`"36"` to the integer `36`.

```csharp
using Xania.ObjectMapper;

var source = new { Name = "Ada", Age = "36" };
var person = source.MapTo<Person>();

public class Person
{
    public string? Name { get; set; }
    public int Age { get; set; }
}
```

The [local package check](#verify-the-nuget-package) runs this mapping
and verifies both properties.

## Supported runtimes

The library targets **.NET Standard 2.0** (`netstandard2.0`) only. Modern .NET
and .NET Framework 4.7.2 or later use the same DLL with no additional runtime
packages. The minimum supported .NET Framework version has moved from 4.6.1
to **4.7.2**. Retarget older applications before upgrading, in line with
[Microsoft's .NET Standard 2.0 guidance](https://github.com/dotnet/docs/blob/main/includes/net-standard-2.0.md).

The [CI workflow](.github/workflows/ci.yml) builds the test project for
both `net10.0` and `net472` on Windows and Linux. Runtime coverage is narrower.

| CI platform | Unit tests and local package consumers run on |
| --- | --- |
| Linux (Ubuntu) | .NET 10 (`net10.0`) |
| Windows | .NET 10 (`net10.0`) and the installed .NET Framework (`net472` target) |

`net472` selects the 4.7.2 reference assemblies at compile time. Windows CI
logs the installed Framework version, which may be newer. A passing run on
a newer version does not verify the exact 4.7.2 runtime.

## Build and test

### Prerequisites

- The .NET SDK specified in [global.json](global.json), currently 10.0.401.
  `latestPatch` also accepts newer patches in the 10.0.4xx feature band.
- Access to NuGet.org for restore.
- PowerShell 7 (`pwsh`) for package verification.
- On Windows, the .NET Framework 4.7.2 targeting pack for the local package
  consumer and a 4.7.2 or later runtime to execute the Framework checks.

### Run the CI checks

From the repository root on Windows or Linux, run the Release build,
quality checks and .NET 10 tests in order.

```powershell
dotnet restore Xania.ObjectMapper.sln
dotnet build Xania.ObjectMapper.sln -c Release --no-restore
dotnet format Xania.ObjectMapper.sln --no-restore --verify-no-changes
dotnet test Xania.ObjectMapper.sln -c Release --no-build -f net10.0
```

On Windows, also run the Framework suite.

```powershell
dotnet test Xania.ObjectMapper.sln -c Release --no-build -f net472
```

All applicable current suites must pass without failures or skips: `net10.0`
on Windows or Linux and `net472` on Windows. The full suite includes the
[Json.NET comparison](tests/JsonNetCompatibility.md) cases. The
[legacy baseline](tests/MappingBaseline.md) documents the original
circular-reference failure.


## Verify the NuGet package

`Xania.ObjectMapper` version `1.0.0-alpha.1` is a prerelease. To pack and
verify it locally, run the CI script from the repository root in PowerShell 7
on Windows or Linux.

```powershell
./tests/Test-Package.ps1
```

The script runs `dotnet pack` in Release and writes
`Xania.ObjectMapper.1.0.0-alpha.1.nupkg` to a fresh local feed under
`artifacts/package-test/<run>/feed/`. It checks the manifest and
[package readme](src/Xania.ObjectMapper/README.md), then restores each
[consumer](tests/PackageConsumer/Program.cs) from that feed alone into an
empty package folder. It compares the package and DLL hashes and runs the
consumer on each runtime listed above for your platform. The consumer checks
mapping results, convenience methods, resolver registration, dependency
declarations and mapping factories.

The package check also compares the packed assembly against the
[public API baseline](tests/PublicApi.txt), derived from the approved #40 audit.
CI fails on added or removed signatures. A signature change reports both the
old and new signatures. For an approved API change, generate the candidate
baseline from the packed DLL with `tests/Get-PublicApi.ps1 -AssemblyPath <path>`
and review its diff before updating the checked-in file.

CI retains the verified packages as workflow artifacts. Neither the script
nor CI publishes to NuGet.org.

If you only need the package, you can pack it separately from the repository
root. The verification script always builds its own copy.

```powershell
dotnet pack src/Xania.ObjectMapper -c Release -o artifacts/packages
```

## Code quality and nullability

Both projects use C# 14 and the .NET 10 analyzer baseline. The build treats
warnings as errors and enforces the formatting and naming rules in
`.editorconfig`. The separate `dotnet format` check reports violations
without editing files.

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


See the [public API audit and migration notes](tests/MappingBaseline.md#public-api-audit-in-40).
See the [supported API and migration guide](MIGRATION.md) for resolver setup,
breaking changes, and before-and-after examples.
