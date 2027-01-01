# Legacy mapping baseline

On 2026-12-27 both the unmodified solution exported from `93d4edf` and the saved
work at `69619bd` built successfully in Debug. The original fixture passed 11 of
12 tests at both commits. The table shows the three runs at `69619bd`.

| Run | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| Original MappingTests | 11 | 1 | 0 |
| MappingCharacterizationTests | 8 | 0 | 0 |
| Full suite | 19 | 1 | 0 |

## Unexpected behavior

Issue #13 tracks the circular-reference defect. Only this baseline accepts the failure.

- `MappingTests.CircularTest` is the only failure. It expects the mapped child's parent to be the mapped root. The mapper creates distinct new parent and child objects and leaves `result.Child.Parent` null. The original assertion remains active. The new cycle test records the observed behavior.
- A null source maps to null for `Person`, but `MapTo<int>()` throws `NullReferenceException`. An explicit null property preserves the destination initializer just like an absent property.
- Mapping `["2", null, "1", "2"]` into a getter-only integer collection initially containing `0` yields `[0, 2, 1, 2]`. The mapper skips nulls and appends converted values in order, including duplicates.

## Entry point changes in #37

- `Mapper.Map(source, type)` now returns an explicit result. Replace
  `IsSome` checks with `Status == MappingResultStatus.Success`. The same
  contract applies to `Mapper.Map<T>(source)`.
- A compatible null succeeds. A null source for a non-nullable value type
  yields `Failure` and `MapTo` throws `MappingException` in place of the
  former null dereference. #13 extends this behavior to selected members and elements.
- A missing mapping yields `NoMatch`. Both `MapTo` forms now throw
  `MappingException` even for reference types that previously returned null.
  A nullable target also preserves `NoMatch` from its underlying type.
- A configured mapping that accepts the input takes precedence over built-in
  conversion, including when the configured mapping returns null.
- Conversion, construction, resolver and incompatible result errors yield
  `Failure`. `MapTo` throws the mapping error with the original exception
  available as `InnerException` when wrapped.

## Compatibility changes in #13

- `MappingResult.Success(null)` remains distinct from `NoMatch()`.
- An omitted or unselected property retains its initializer or existing value.
  A selected null clears a reference or nullable member and fails for a
  non-nullable value. An omitted optional argument uses its declared default.
- Collection conversions keep nulls at their original indexes for compatible
  element types. Non-nullable elements reject null with a path such as `Items[1]`.
- A selected value with no matching conversion reports a failure at its
  member or element. A missing mapping at the root still yields `NoMatch`.
- Populate prepares selected updates before applying them. The destination
  stays unchanged on conversion or preparation failure. Setters and collection
  operations can have side effects once application begins.
- The original circular identity assertions now pass. The compatibility
  matrix tracks dictionary and concrete list construction, value-equality
  aliasing, and writable child reuse as separate work.

## Public API audit in #40

| Supported contract | Exported members and purpose |
| --- | --- |
| `Mapper` | Constructor and `FromResolvers` register ordered interface and delegate resolvers. `Default`, generic `Map` and runtime `Map` expose the immutable mapper and result-based entry points. |
| `ObjectMapperExtensions` | Generic and runtime `Map` use the default mapper. Generic and runtime `MapTo` accept either the default or a configured mapper and throw on non-success. |
| `IMappingResolver`, `IMapping` | `Resolve` chooses a plan for a source and target. `Dependencies` declares inputs, and `Create` builds the output from resolved inputs. |
| `Mapping` | Static factories `Constant`, `Object`, `Collection` and `Custom`, including the typed object and collection overloads. |
| `IDependency`, `Dependency`, `Dependency<T>` | Named declarations with target types and source values (`Value` on the interface, `Source` on the concrete declaration). Constructors support runtime and typed targets. |
| `ResolvedValues` | Case-insensitive indexer and `TryGetValue` for runtime names, and `Get<T>` for typed declarations. |
| `MappingResult<T>`, `MappingResultStatus`, `MappingException` | `Success`, `NoMatch` and `Failure` factories and statuses. `Status`, `Value` and `Error` expose the outcome. The exception constructor, `SourceType`, `TargetType` and inherited `InnerException` carry diagnostics. |

- Replace `Option<T>`, `IOption<T>` and option helpers in resolvers and
  construction with `MappingResult<T>`. Return `NoMatch()` to decline,
  `Success(mapping)` to accept, and `Failure(error)` to stop resolution.
  In `IMapping.Create`, `Success(null)` remains distinct from `NoMatch()`.
- Replace `Pair<T1,T2>` and `IPair<T1,T2>` dependencies with named
  `Dependency` or `Dependency<T>` declarations. Replace `IMap`, both `Map`
  collections, `ToMap`, and `Values` with construction through `ResolvedValues`.
- Use `Mapping.Object` for named member binding, `Mapping.Collection`
  for enumerable and array construction, `Mapping.Constant` for terminal
  values, and `Mapping.Custom` for explicit constructors and custom factories.
  Use `IMapping` directly when construction needs to handle missing values
  itself. Concrete mappings, built-in resolvers, and mutable dependency
  implementations are internal or removed.
- Replace `IMappable` with a resolver that selects a factory for the source
  and target together. The GraphSON resolver combines properties and edges
  for `Mapping.Object`. The polymorphic resolver supplies the approved
  concrete type to that factory. The custom string resolver returns the
  formatted value through `Mapping.Constant`.
- Replace `MapStringTo<T>` with `MapTo<T>` for the standard conversion
  pipeline and `MappingException` diagnostics, or `Map<T>` for result-based
  handling. `Mapping` is a static factory class and its former instance
  `Source` and `Target` properties have been removed.
- `Mapper` is sealed. Register replacements at construction time.
  Registration arrays are snapshotted, and the cache and traversal state are
  confined to each mapping operation. The old `Cache`, mutable resolver
  configuration, and `DepMapResult` have no public replacements.

The migrated scenarios retain resolver precedence, null and missing-value
behavior, collection ordering, and reference handling. Explicit constructor
selection is now expressed by a typed construction callback. The omitted
constructor argument still produces no match in the compatibility scenario.

## Reproduction

Run from the repository root in Windows PowerShell. The baseline used Windows NT 10.0.26300,
Visual Studio Community MSBuild 18.10.1 for .NET Framework, and CLR 4.0.30319.42000
(framework release 534296). Both projects target .NET Framework 4.6.1.
The solution restores NUnit 3.9.0, FluentAssertions 4.19.4 and System.ValueTuple 4.4.0.
The local targeting pack lacked reference DLLs, so the commands use Microsoft's 4.6.1
reference package and a separate NUnit console runner under the ignored packages directory.

```powershell
$msbuild = 'C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe'
& $msbuild Xania.ObjectMapper.sln -t:Restore -p:RestorePackagesConfig=true -p:RestoreSources=https://api.nuget.org/v3/index.json

$feed = 'https://api.nuget.org/v3-flatcontainer'
$refs = 'microsoft.netframework.referenceassemblies.net461'
Invoke-WebRequest -UseBasicParsing "$feed/$refs/1.0.3/$refs.1.0.3.nupkg" -OutFile packages\refs.zip
Expand-Archive packages\refs.zip packages\refs -Force
Invoke-WebRequest -UseBasicParsing "$feed/nunit.consolerunner/3.17.0/nunit.consolerunner.3.17.0.nupkg" -OutFile packages\runner.zip
Expand-Archive packages\runner.zip packages\runner -Force

& $msbuild Xania.ObjectMapper.sln "-p:TargetFrameworkRootPath=$PWD\packages\refs\build" -t:Rebuild -p:Configuration=Debug
$runner = '.\packages\runner\tools\nunit3-console.exe'
$tests = 'test\Xania.ObjectMapper.Tests\bin\Debug\Xania.ObjectMapper.Tests.dll'
& $runner $tests --noresult --test=Xania.ObjectMapper.Tests.MappingTests
& $runner $tests --noresult --test=Xania.ObjectMapper.Tests.MappingCharacterizationTests
& $runner $tests --noresult --labels=Before
```

The original and full runs return exit code 1 because of `CircularTest`.
At the original commit only the first fixture exists.
