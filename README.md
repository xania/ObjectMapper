# ObjectMapper
Object Mapper, an implementation inspired by FP's Algebraic Data Types to help reduce dependencies and thus increase reusabliliy.

## Supported runtimes

Xania.ObjectMapper ships one .NET Standard 2.0 library for modern .NET and
.NET Framework 4.7.2 or later. It requires no additional runtime packages.

## Build and test

For local and CI checks, use Windows with .NET Framework 4.7.2 or later
and the .NET SDK specified in `global.json`.

```powershell
dotnet restore Xania.ObjectMapper.sln
dotnet build Xania.ObjectMapper.sln -c Release --no-restore
dotnet format Xania.ObjectMapper.sln --no-restore --verify-no-changes
dotnet test Xania.ObjectMapper.sln -c Release --no-build
```

All 20 baseline tests and both [Json.NET comparison](tests/JsonNetCompatibility.md)
cases should pass on `net472` and `net10.0`. The
[legacy baseline](tests/MappingBaseline.md) documents the original circular-reference failure.

## Verify the NuGet package

On Windows with the .NET Framework 4.7.2 targeting pack and the SDK above,
run this from the repository root in PowerShell.

```powershell
.\tests\Test-Package.ps1
```

The script packs Release, checks the manifest and [package readme](src/Xania.ObjectMapper/README.md),
then builds and runs the mapping example on each runtime. Each run creates a
local feed under `artifacts/package-test` and uses separate, empty package
folders for the two consumers. It verifies the package and DLL hashes.
Nothing is published and no publishing credentials are needed.

## Code quality and nullability

Both projects use C# 14 and the .NET 10 analyzer baseline. The build treats
warnings as errors and enforces the formatting and naming rules in
`.editorconfig`. Run each command above as a separate CI step.

`MapTo<T>` can return null for reference and nullable types. Casting a missing
result to a non-nullable value type still throws `NullReferenceException`.
Three cases use the null-forgiving operator.

- Object initializers supply `PropertyDependency.Property` and
  `GenericDependency.Name` and `TargetType` before the mapper uses them.
- After an `IsSome` check, the payload has the declared generic type, which
  can itself allow null. The option array helper always supplies an array
  on success.
- The `Some()` extension preserves its existing null dereference for null
  inputs. The separate `Option<object?>.Some(null)` factory can represent
  a present null.
