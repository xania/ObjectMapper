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

All 20 baseline tests and both [Json.NET comparison](tests/JsonNetCompatibility.md)
cases should pass on `net472` and `net10.0`. The
[legacy baseline](tests/MappingBaseline.md) documents the original circular-reference failure.
