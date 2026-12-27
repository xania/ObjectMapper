# ObjectMapper
Object Mapper, an implementation inspired by FP's Algebraic Data Types to help reduce dependencies and thus increase reusabliliy.

## Supported runtimes

Xania.ObjectMapper ships one .NET Standard 2.0 library for modern .NET and
.NET Framework 4.7.2 or later. It requires no additional runtime packages.

## Build and test

To run both test targets, use Windows with .NET Framework 4.7.2 or later
and the .NET SDK specified in `global.json`.

```powershell
dotnet restore Xania.ObjectMapper.sln
dotnet build Xania.ObjectMapper.sln -c Release --no-restore
dotnet test Xania.ObjectMapper.sln -c Release --no-build
```

Both `net472` and `net10.0` reproduce the [legacy baseline](tests/MappingBaseline.md).
Each run passes 19 tests and fails only `MappingTests.CircularTest` (issue #13).
The test command returns a nonzero exit code while that defect remains.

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
