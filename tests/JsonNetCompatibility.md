# Json.NET compatibility inventory

The first two digits in each ID identify the group in [#3][3]. Append new
scenario numbers within that group and keep existing IDs stable. Use the ID
as the NUnit method prefix. Each row specifies an input and observable
outcome, the reason for checking it, evidence and the next assessment.

## Final assessment

All 14 groups have 41 scenario rows: 1 adapter-specific, 5 intentionally different, 2 missing, 6 partially supported, 27 supported. Classification records actual mapped behavior and explicitly approved differences, not a claim of full Json.NET parity.

Historical evidence: the [retained matrix CI](https://github.com/xania/ObjectMapper/actions/runs/53110292498) for `bb6e078` passed 145 tests on each of net472 and net10.0, with zero failures and zero skips. The [trusted default-branch CI](https://github.com/xania/ObjectMapper/actions/runs/53197449261) for `97fde5d` passed 160 on each target with zero failures/skips, including the merged scope and selected-update regressions; build, packaging and consumers passed. The [merged #53 PR CI](https://github.com/xania/ObjectMapper/actions/runs/53197900659) for a97c409 passed 165 tests on each target with zero failures/skips, including explicit next-match and scope regressions. This integrated matrix adapts the six paired cases for JN06_07 and JN13_02 to current behavior. In a separate targeted diagnostic, the exact paired test source from the integrated revision compiled against the verified default-branch package with zero warnings/errors; all six JN06_07/JN13_02 cases passed on each of net472 and net10.0, without skips. The standard full solution restore on the local runner was blocked by NuGet vulnerability-metadata retrieval (NU1900); required full CI still must pass on this integrated revision. Neither the earlier full counts nor this targeted diagnostic is its full verification result.

Use the scenario method name to reproduce a case, e.g. `dotnet test Xania.ObjectMapper.sln -c Release --no-build --filter FullyQualifiedName~JN13_02`. The full regression suite verifies baseline cases, paired cases and current public result contracts.

## Reading the evidence

Guides and specifications establish
expectations. [Existing mapper tests][baseline] show one side only.
Every scenario below carries one of these five classifications; passing characterization tests may document a known gap.

- **Supported** — both implementations satisfy the same assertion on net472 and net10.0.
- **Partially supported** — evidence identifies both a passing subset and an unmet requirement.
- **Missing** — a reference case or reproducible specification exposes a required capability the engine lacks.
- **Intentionally different** — an approved mapping rule calls for a different result. Record the reason and both outcomes.
- **Adapter-specific** — the behavior belongs to JSON transport or representation outside generic mapping.

Use Json.NET defaults unless the row specifies a policy. Record settings
with the evidence. Link confirmed gaps to separate implementation work
during [triage][23]. The follow-ups below assess behavior only.

## Paired comparison

[ConversionTests][pair] supplies shared NUnit assertions to two fixtures.
JsonNetConversionTests serializes the source and deserializes it as the
target type. ObjectMapperConversionTests passes the source directly to
MapTo. Fixture-specific tests pin exceptions and divergent outcomes.
For JN01_04 compare the JSON string's content with the mapper's output.
Run the
[full suite](../README.md#build-and-test) and check both fixture results on
each target. Only the [test project](Xania.ObjectMapper.Tests/Xania.ObjectMapper.Tests.csproj)
references Newtonsoft.Json, [pinned to 13.0.4](../Directory.Packages.props).

## Scalar and nullability audit

[#17][17] builds on [#5][5] and its [characterization tests][baseline].
A rejection below means the operation throws. Exception types and diagnostic
quality are separate observations. For [#23][23], carry forward explicit date
formatting (JN01_04), clearing initialized members and validating required
members (JN02_01). The earlier null cast in JN02_03 and the ambiguous public
null results in JN02_02 describe behavior before issue #37. For compatible
targets in JN02_02, `Map` reports `Success(null)` for root null and `MapTo`
returns null. For the non-nullable target in JN02_03, `Map` reports `Failure`
and `MapTo` throws `MappingException`.

## JSON round trips and serialization audit

[#22][22] extends the [#16 inventory][16] and [dictionary baseline][inputs].
The [paired fixtures][round] check the JSON output and typed values independently.
Json.NET binds directly. The test adapter buffers JSON as tokens, unwraps them
to dictionaries, arrays and scalar values, then calls MapTo for construction.
On write, MapTo projects to plain wire objects or arrays before Json.NET
encodes them. This isolates source member selection from serializer hooks.
The adapter covers the listed shapes only. Parsing, escaping, token order,
stream I/O and Json.NET attributes and conventions belong outside the core.

For the [final audit][23], track unmatched-key capture and re-emission,
strict rejection, conditional member selection and post-construction hooks
separately. The tests characterize default mapping and do not prescribe
support for Json.NET attributes. Compare member selection with [#18][18]
and hook composition with [#20][20]. JN14_01 exercises transport alone,
without implying incremental construction by the buffered adapter.

## Scenarios

| ID | Group and expected outcome | Status | Rationale | Evidence or specification | Follow-up |
| --- | --- | --- | --- | --- | --- |
| JN01_01 | Scalar conversion of string `"123"` to Int32 yields `123`. | Supported | Checks numeric parsing from text. | [Paired assertion][pair] | — |
| JN01_02 | Reject 256 as byte and `"abc"` as Int32. | Supported | Separates overflow from malformed text. | [Json.NET](Xania.ObjectMapper.Tests/ConversionTests.cs#L266), [mapper](Xania.ObjectMapper.Tests/ConversionTests.cs#L376). JsonSerializationException and JsonReaderException respectively vs MappingException wrapping OverflowException and FormatException respectively. See [#5 failures][errors]. | [#37][37] (closed), root control for [#13][13] |
| JN01_03 | Parse `"Friday"` as DayOfWeek.Friday and `"00112233-4455-6677-8899-aabbccddeeff"` as the corresponding Guid. | Supported | Checks typed values from names and identifiers. | [Pair](Xania.ObjectMapper.Tests/ConversionTests.cs#L20) | — |
| JN01_04 | Parse `03/04/2026` as 3 April and format back as `03/04/2026` with fr-FR and `dd/MM/yyyy`. | Intentionally different | Approved policy: caller supplies formatting and culture; JSON spelling is adapter-specific. | [Json.NET](Xania.ObjectMapper.Tests/ConversionTests.cs#L274), [mapper](Xania.ObjectMapper.Tests/ConversionTests.cs#L386). Both parse correctly. Json.NET uses Culture and DateFormatString. MapTo uses ambient fr-FR and returns `03/04/2026 00:00:00`. | [#23][23] |
| JN01_05 | Under en-US convert `"true"` to true, `"X"` to char X and -42 to `"-42"`. | Supported | Checks text in both directions. | [Pair](Xania.ObjectMapper.Tests/ConversionTests.cs#L29) | — |
| JN01_06 | Convert 255 to byte, -42 to Int64 and double 1.25 to decimal 1.25. | Supported | Checks in-range narrowing, widening and an exact fraction. | [Pair](Xania.ObjectMapper.Tests/ConversionTests.cs#L37) | — |
| JN01_07 | Parse `"1,25"` as decimal 1.25 under fr-FR. | Supported | Distinguishes decimal and grouping separators. | [Pair](Xania.ObjectMapper.Tests/ConversionTests.cs#L46) with Json.NET Culture set to the same fr-FR as the mapper's ambient culture. | — |
| JN02_01 | For nullable Count initialized to 7, omission preserves 7, zero replaces it and null clears it. Reject missing or null Name under Required.Always. | Partially supported | Distinguishes absence, explicit default, null and requiredness. | [Pair](Xania.ObjectMapper.Tests/ConversionTests.cs#L54) for omission and zero. [Json.NET](Xania.ObjectMapper.Tests/ConversionTests.cs#L288), [mapper](Xania.ObjectMapper.Tests/ConversionTests.cs#L394) for null and requiredness. Mapper clears Count on explicit null and accepts both invalid Name inputs. See [#5 defaults][defaults]. | [#13][13], [#23][23] |
| JN02_02 | Map `"42"` to nullable Int32 42 and root null to null for nullable Int32 and string. | Supported | Checks populated and empty targets that allow null. | [Pair](Xania.ObjectMapper.Tests/ConversionTests.cs#L61), [#5 reference target][baseline] | — |
| JN02_03 | Reject root null for Int32. | Supported | Guards against silently returning zero. | [Json.NET](Xania.ObjectMapper.Tests/ConversionTests.cs#L303), [mapper](Xania.ObjectMapper.Tests/ConversionTests.cs#L407). JsonSerializationException vs MappingException (formerly NullReferenceException in [#5][baseline]). | [#13][13], [#23][23] diagnostics |
| JN03_01 | Map object and dictionary inputs with firstName Ada and numeric lastName 42 to FirstName Ada and string LastName `"42"`. | Supported | Checks equivalent member binding and conversion across source shapes. | [Paired inputs](Xania.ObjectMapper.Tests/ConversionTests.cs#L69), [mapper baseline][inputs] | — |
| JN03_02 | Read and write Ada and the ordered pair Ada, Grace. Reverse the pair and round-trip again. | Supported | Detects lost names, elements and reordering in either direction. | [Paired object and array tests][round] | [#22][22] |
| JN04_01 | Bind text `"7"` to an immutable record's int constructor argument. Prefer the explicit constructor and retain the optional label `standard` when omitted. | Partially supported | Separates constructor selection from missing argument handling. | [Ticket cases][construction] agree on 7 and `priority` when supplied. With the configured constructor the mapper uses `standard` for omission and null for explicit null. | [#13][13], [#23][23] |
| JN04_02 | Infer the sole public constructor of a getter-only class from object and dictionary inputs. Bind label `seven` and text id `"7"` to (int 7, string seven). | Supported | Reversed input order checks binding by name and typed conversion. | [Paired immutable class](Xania.ObjectMapper.Tests/ConversionTests.cs#L81) | — |
| JN04_03 | With empty and int constructors available, select the empty one and set Id to 7. | Supported | The constructor marker distinguishes two paths yielding the same Id. | [Paired overloads](Xania.ObjectMapper.Tests/ConversionTests.cs#L99) | — |
| JN05_01 | Under camel case, set FirstName, a public field, a renamed public property and an explicitly named private property. Preserve ignored and unmarked private values. Read the private values through Summary. | Partially supported | Distinguishes case matching, visibility, aliases and exclusions. | [Profile comparison][construction] agrees on FirstName and the hidden value. See audit notes below. | [#23][23] |
| JN05_02 | With a snake-case policy, bind dictionary key `first_name` to FirstName and obtain `Ada`. | Missing | The underscore distinguishes a naming policy from case-insensitive matching. | [Profile comparison][construction] gives `Ada` with Json.NET's SnakeCaseNamingStrategy. Default Json.NET and ObjectMapper both retain `initial`. | [#23][23] |
| JN06_01 | Convert dictionary entry `scores: ["2","1"]` to the sole entry `scores: [2,1]` in a Dictionary of string to IList of int. | Supported | Checks key preservation and nested conversion. | [Json.NET][jsonCollections] and [mapper][mapperCollections] pass on net472 and net10.0. Each full suite passes 135 tests with zero skips. | [#48][48] (closed) |
| JN06_02 | Append `["2","1","2"]` to a getter-only ICollection of int seeded with 0. Keep the instance and obtain `[0,2,1,2]`. | Supported | Checks identity, conversion, order and duplicates. | [Paired assertions][collections] extend the [#5][5] [append case][append]. | — |
| JN06_03 | Map nested Owner.Numbers from `["2","1","2"]` to an int array `[2,1,2]`. Replace the initialized array and leave the original `[0]` unchanged. | Supported | Checks nested construction and fixed-size replacement. | [Paired assertions][collections] | — |
| JN06_04 | Map `["2","1","2"]` to IList of int with contents `[2,1,2]`. | Supported | Checks interface assignment and order. No resizing is required. | [Paired assertions][collections] | — |
| JN06_05 | Append the same input to a writable IList of int seeded with 0. Keep the instance and obtain `[0,2,1,2]`. | Intentionally different | Approved default is writable-member replacement; optional explicit reuse remains separate. | [Json.NET][jsonCollections] appends. [Mapper][mapperCollections] replaces with `[2,1,2]` and leaves the old list at `[0]`. | [#23][23] |
| JN06_06 | Map `["2","1","2"]` to a concrete List of int containing `[2,1,2]`. | Supported | Checks assignability to `List<int>` separately from contents. JN06_04 remains the interface-target control. | [Json.NET][jsonCollections] and [Mapper][mapperCollections] pass. The full Release suite passes 135 tests each on `net472` and `net10.0`, with zero skips. | [#49][49] (closed) |
| JN06_07 | Reject the null at index 1 in `Items = ["2",null,"1","2"]` for a getter-only integer collection. | Supported | Checks the original index and conversion cause. | [Mapper result and MapTo][selectedUpdates] report `Items[1]` and retain `InvalidCastException` for null or `FormatException` for malformed text. [Paired JN06_07][pair] pins the same index in both fixtures. | [#13][13] (closed); [release evidence](#issue-13-release-results) |
| JN07_01 | For IAnimal and abstract Animal, map `dog` to Dog named Rex. Reject `unknown`, `cat` and Cat’s assembly-qualified name. | Supported | An assignable subtype still needs explicit approval. | [Paired tests][animals] use a Json.NET converter and a mapper resolver. Both allow only the literal `dog` and never resolve input as a type name. | [#21][21] |
| JN08_01 | Expect type:x on Plain, member:x on Member and item:y, item:z on Items. | Partially supported | A type rule works across sites. Only Json.NET selects the site overrides. | [Paired markers][composition], [attributes][attrs] | [Site selection](#site-selection) · [#23][23] |
| JN08_02 | With only the type resolver, map overlapping items `["x", "y"]` to `["type:x", "type:y"]`. | Supported | Preserves item order and multiplicity when an input also appears in a sibling member. | [Type resolver tests][typeResolverTests] pass on net472 and net10.0. Each full suite passes 138 tests with zero skips. | [#50][50] (closed) |
| JN09_01 | A declining Box wrapper yields the parent Box. An accepting wrapper requests the next match once for its own pair. Both retain the child Marker rule. | Supported | The engine resumes after the accepting resolver for the explicit dependency and uses the requesting scope for ordinary dependencies. | [Next-match tests](Xania.ObjectMapper.Tests/CompositionTests.cs#L152) pass on both targets. [Merged #53 PR CI](https://github.com/xania/ObjectMapper/actions/runs/53197900659) passed 165 tests on each target with zero skips. | [Explicit fallback](#explicit-fallback) · [#53][53] (closed) |
| JN10_01 | Choose the first local match before either parent match. Keep the first parent match in the parent and sibling. | Supported | Child scopes preserve registration order and fall back to the nearest accepting ancestor. Nested dependencies use the requesting scope. | [Scope ordering and isolation](Xania.ObjectMapper.Tests/CompositionTests.cs#L233) and [ancestor fallback](Xania.ObjectMapper.Tests/CompositionTests.cs#L259) pass on both targets. | [Scope lookup](#scope-lookup) and [#52][52] (closed) |
| JN11_01 | Map two links to one child in a single operation. Both must reference the same new child and its parent must be the new root. | Supported | Checks shared references and writable back-references by identity. | [Paired tests][refs] use default MapTo and Json.NET PreserveReferencesHandling.Objects. Extends the [cycle test][cycle] from [#15][15]. | [#21][21] |
| JN11_02 | On the JN11_01 graph, explicitly ignore loops. Keep both children’s values and omit each Parent edge. | Intentionally different | Approved default preserves cycle identity; optional ignore mode is outside scope. | [Json.NET test][refs] verifies absent keys with ReferenceLoopHandling.Ignore. MapTo restores Parent and offers no ignore policy. | [#23][23] |
| JN11_03 | On the same graph, explicitly reject the cycle. | Intentionally different | Approved default preserves cycle identity; optional reject mode is outside scope. | [Json.NET test][refs] expects JsonSerializationException with ReferenceLoopHandling.Error. MapTo completes JN11_01 and offers no reject policy. | [#23][23] |
| JN11_04 | Map two distinct anonymous children that compare equal (Value = 7) to the same target type in one operation. Keep them distinct. | Supported | Value equality must not create aliases. | [Paired tests][refs] verify that Default MapTo and Json.NET with PreserveReferencesHandling.Objects both preserve distinct references. | [#51][51] (closed); preserve [#15][15] cycle regression |
| JN12_01 | Capture extra = keep, emit it at the top level, omit disabled Detail (JN12_03) and invoke the post-read callback once with Name = Ada. | Missing | Checks retention and callback timing independently of ordinary binding. | [Characterization][round]. Json.NET fills JsonExtensionData and invokes OnDeserialized once. MapTo binds Ada, leaves Extras empty and makes zero calls. The wire projection emits only Name. | [#23][23] capture and hooks |
| JN12_02 | With no extension bag, ignore extra by default and reject it under a strict policy. | Partially supported | Distinguishes tolerant binding from schema validation. | [Pair and strict reference][round]. Both retain only Ada. MissingMemberHandling.Error throws JsonSerializationException for the same input. MapTo accepts it and exposes no equivalent strict setting. | [#23][23] unknown keys |
| JN12_03 | Write Detail when Enabled is true and omit it when false. | Partially supported | Checks both branches of a source predicate. | [Pair and characterization][round]. Both emit visible. Json.NET honors ShouldSerializeDetail and emits {} when disabled. MapTo copies hidden into the wire object. | [#18][18], [#23][23] selection |
| JN13_01 | Populate an existing Person named Old Lovelace with only FirstName Ada. The supplied instance must become Ada Lovelace. | Supported | Checks in-place update and retention of omitted members. | [Json.NET PopulateObject][populate] and [mapper Populate tests][selectedUpdates]. The mapper also checks that a failed conversion leaves selected values unchanged. | [#13][13] (closed); [release evidence](#issue-13-release-results) |
| JN13_02 | Reject invalid integer text in child.age and identify the failing member in the diagnostic. | Supported | Makes nested validation failures actionable. | [Mapper result and MapTo][selectedUpdates] report `child.age` and retain `FormatException`; [paired JN13_02][pair] covers the valid input and both failing paths. JN01_02 is the root control with an empty path. | [#13][13] (closed); [release evidence](#issue-13-release-results) |
| JN13_03 | Set only Child.FirstName to Ada on an initialized writable child named Old Lovelace. Keep the child and its last name. | Intentionally different | Approved default replaces writable members; explicit reuse remains separate. | [Json.NET][populate] reuses the child. [Mapper][mapperCollections] creates Ada with a null last name and leaves Old Lovelace unchanged. | [#23][23] |
| JN13_04 | For a new product with no public constructor, invoke a configured factory once and set Id to int 7 from text. | Supported | Counts calls separately from checking the typed result. | [DefaultCreator and Mapping.Custom][construction] each call the factory once. Existing instances are tracked in JN13_01 and JN13_03. | [API review][12] |
| JN14_01 | Stream a"b followed by end in an array. Escape the quote and recover both strings in order. | Adapter-specific | Token boundaries, escaping and stream reads and writes belong to transport. | [JsonTextWriter and JsonTextReader test][round] checks encoded text through end of input. | [#22][22] |

## Population and collection audit

For [#19][19], the tests use default settings. During [the final audit][23],
dictionary and concrete list construction (JN06_01, JN06_06) are covered by
the tests linked above. Writable member reuse (JN06_05, JN13_03) remains
separate engine work.

After integrating [#17][17], the full Release suite passed all 59 tests on
each of `net472` and `net10.0` with zero failures and zero skips.

## Issue 13 Release results

After integrating the later resolver changes, the configured Populate fixture
in [SelectedUpdateTests.cs][selectedUpdates] uses the current two-argument
resolver contract. The focused suite includes the #5 characterization tests,
JN01_02, JN02_01-03, JN04_01, JN06_07, JN13_01-02 and circular identity. The review regressions also cover immutable mapping plans, constructor-matched writable Populate members, concrete list failure indexes and inherited collection Add.
Historical #13 evidence: Release build, format verification and both local package consumers passed before integration of this assessment.

| Framework | Focused passed | Full suite passed | Failed | Skipped |
| --- | ---: | ---: | ---: | ---: |
| `net472` | 48 | 157 | 0 | 0 |
| `net10.0` | 48 | 157 | 0 | 0 |

```powershell
dotnet test tests/Xania.ObjectMapper.Tests/Xania.ObjectMapper.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~SelectedUpdateTests|FullyQualifiedName~MappingCharacterizationTests|FullyQualifiedName~JN01_02|FullyQualifiedName~JN02_|FullyQualifiedName~JN04_01|FullyQualifiedName~ReferenceTests|FullyQualifiedName~CircularTest|FullyQualifiedName~InferredConstructorDistinguishesOmittedOptionalArgumentFromExplicitNull'
dotnet test tests/Xania.ObjectMapper.Tests/Xania.ObjectMapper.Tests.csproj -c Release --no-build
```

## Composition assessment

For [#20][20], run the [full suite](../README.md#build-and-test) and inspect
[CompositionTests][composition] by matrix ID. Paired cases exercise the same
inputs in one test. Scope and fallback expectations come from [#3][3].
The site-selection gap remains for [final triage][23] and [resolver API review][12]; scope lookup and explicit next-match are now implemented.

### Site selection

Register a string-to-Marker rule for the type, then override Member and
each element of Items. Json.NET uses a settings converter, a property
converter and an item converter respectively. ObjectMapper's [resolver][engine]
receives the source and its candidate receives the target type. Neither
receives the member or item site. The type rule produces type:x twice
and type:y, type:z. Recheck the expected row after site selection exists.

The [type resolver tests][typeResolverTests] use a target without converter
attributes. JN08_01 maps non-overlapping items to `type:y`, `type:z`.
JN08_02 keeps the same member inputs and maps overlapping items to `type:x`,
`type:y`. A repeated item case yields `type:x` twice.

### Explicit fallback

For `"x"` to Box, the child registers a Box wrapper and the Marker rule
`local`. The parent registers BoxResolver and the Marker rule `parent`.
The wrapper declares `Dependency<Box>.NextMatch` for the original source
instance. Each child request returns one wrapper around one parent Box
whose `Child.Value` is `local:x`. When the wrapper declines, the child
request returns the unwrapped Box with the same marker. A resolver failure
during continuation is returned to the caller. An ordinary same-pair
dependency remains unresolved while the pair is active.

### Scope lookup

Json.NET settings converters and mapper resolvers both select the first
match in either registration order. With `Mapper.CreateScope`, the root
registers BoxResolver and Marker rules `parent` then `other`. The first
child registers `a` then `b`, and the sibling inherits the root rules.
Mapping `"x"` to Box in the root, first child, sibling, and root again
yields `parent:x`, `a:x`, `parent:x`, and `parent:x` in `Child.Value`.
Reversing the local rules in a new child yields `b:x` there. A decline
falls back to the nearest accepting ancestor. Reversing root order yields
`other:x` wherever lookup reaches that root.

Earlier scope assessment: the full Release suite passed 140 tests with zero skips on each of
`net472` and `net10.0`. See [final triage #23][23].

## Construction audit notes

[Assessment #18][18] found the following gaps for [final triage][23].

- **JN04_01** — With the default mapper, the empty constructor wins and
  assigning the getter-only Id throws `MappingException` wrapping `InvalidOperationException` ("read only").
  Registering an explicit `ObjectMapping` with the typed constructor matches
  `JsonConstructor` when both arguments are supplied. Without label, Json.NET
  defaults to null. The test uses `DefaultValue("standard")` with
  `DefaultValueHandling.Populate` to obtain the declared default.
  The configured mapper now uses the declared default for an omitted label and preserves explicit null; the inferred sole public constructor does likewise. The default multi-constructor selection remains different. See [#13][13] (closed) and [#12][12] for the extension points.
- **JN05_01** — The [camel-case strategy][resolver] preserves explicit names.
  Json.NET sets PublicField to `field`, maps `display_name` to `Ada L.`,
  and maps `Alias_ID` to the private Code, producing `custom/secret`.
  ObjectMapper matches firstName case-insensitively but leaves the field
  and both aliases at `initial`, producing `initial/secret`. It writes
  `overwrite` to Ignored where Json.NET keeps `initial`. Track field binding,
  private opt-in, naming policies and exclusions as generic mapper capabilities.

## Reference identity and polymorphism audit

For the [final audit][23], selectable loop handling (JN11_02–03) remains
separate engine work. The JN11_04 regression verifies reference identity
in the operation cache. The full Release suites, including JN11_01, JN11_04,
the original cycle regression from [#15][15], and deferred dependency
resolution, each passed 139 tests with zero skips on `net472` and `net10.0`.

## Follow-up reconciliation

Seven previously published follow-ups remain the sources of truth. Closed
dependencies do not block this assessment; open implementation work is tracked
separately rather than required for closing the inventory.

| Scenario | Existing issue | Disposition |
| --- | --- | --- |
| JN06_01 | [#48][48] | Closed: dictionary target test passes. |
| JN06_06 | [#49][49] | Closed: concrete list test passes. |
| JN08_02 | [#50][50] | Closed: repeated inputs test passes. |
| JN11_04 | [#51][51] | Closed: distinct reference identity test passes; retain #15 cycle regression. |
| JN10_01 | [#52][52] | Closed: hierarchical scope lookup and isolation merged; retain the scope tests. |
| JN09_01 | [#53][53] | Closed: explicit next-match fallback and failure propagation merged; retain the same-pair control, wrapper and child scope tests. #39 and #52 are closed. |
| JN13_02, JN06_07, JN01_02 control | [#13][13] | Closed: failure locations, selected updates and cause are merged; retain paired mapper and Json.NET cases. #37 is closed. |

No new duplicate issue is needed. #38 and #39 are closed; #48–#51 are
closed and no longer represent missing functionality; #52 and #53 are also closed. #40–#42 concern the
public API and migration, not the outstanding behavior gaps.

### Approved design outcomes

The owner approved these decisions in [#23][23]. They supersede older
proposed parity requirements without claiming implementation of optional policies.

- **Date formatting (JN01_04):** caller supplies explicit formatting and culture; wire formatting belongs to the adapter.
- **Optional arguments (JN04_01):** omitted values use the declared default; explicit null is distinct. Coordinate with #13.
- **Member selection (JN05_01–02):** suitable public members by default; opt in private members; explicit names/exclusions trump general naming rules.
- **Site selection (JN08_01):** explicit member or collection/item rules take precedence at that site; other dependencies resolve in the requesting scope. Scope lookup is implemented by #52, but site-specific selection remains unimplemented; JN08_02 is a separate regression.
- **Writable reuse (JN06_05, JN13_03):** default replacement; explicit reuse/append is separate. Preserve getter-only append and fixed-size collection behavior.
- **Caller-owned destination (JN13_01):** distinct explicit population operation; omitted members unchanged and selected conversions validated before applying updates. No shared mutable state or implicit mutation in Map.
- **Identity (JN11_01–04):** preserve circular/shared references and distinct source instances by default. Ignore/reject loop modes are outside required engine scope.
- **Extension data (JN12_01):** ignore unmatched input by default, optionally capture into an explicitly designated dictionary. Transport handles wire flattening.
- **Validation (JN02_01, JN12_02):** explicit required members and opt-in unknown-key rejection, tolerant binding otherwise; identify the offending member and preserve failure/decline.
- **Post-construction (JN12_01/JN13_04):** use ordinary function composition after mapping; no automatic engine lifecycle hook.

### Unresolved details outside the implementation hierarchy

Source-dependent member predicates (JN12_03), and the interaction between
strict unknown-key validation and an explicitly designated extension-data
dictionary, remain design questions. They do not block completion of the assessment.

[pair]: Xania.ObjectMapper.Tests/ConversionTests.cs#L9
[collections]: Xania.ObjectMapper.Tests/ConversionTests.cs#L129-L154
[jsonCollections]: Xania.ObjectMapper.Tests/ConversionTests.cs#L207-L231
[populate]: Xania.ObjectMapper.Tests/ConversionTests.cs#L233-L252
[mapperCollections]: Xania.ObjectMapper.Tests/ConversionTests.cs#L325-L360
[mapTo]: ../src/Xania.ObjectMapper/ObjectMapperExtensions.cs
[round]: Xania.ObjectMapper.Tests/JsonRoundTripTests.cs
[16]: https://github.com/xania/ObjectMapper/issues/16
[baseline]: Xania.ObjectMapper.Tests/MappingTests.cs
[errors]: Xania.ObjectMapper.Tests/MappingTests.cs#L197-L208
[defaults]: Xania.ObjectMapper.Tests/MappingTests.cs#L183-L195
[inputs]: Xania.ObjectMapper.Tests/MappingTests.cs#L56-L86
[append]: Xania.ObjectMapper.Tests/MappingTests.cs#L211
[cycle]: Xania.ObjectMapper.Tests/MappingTests.cs#L218
[guide]: https://www.newtonsoft.com/json/help/html/SerializationGuide.htm
[settings]: https://www.newtonsoft.com/json/help/html/SerializationSettings.htm
[attrs]: https://www.newtonsoft.com/json/help/html/SerializationAttributes.htm
[converter]: https://www.newtonsoft.com/json/help/html/CustomJsonConverter.htm
[resolver]: https://www.newtonsoft.com/json/help/html/ContractResolver.htm
[3]: https://github.com/xania/ObjectMapper/issues/3
[5]: https://github.com/xania/ObjectMapper/issues/5
[13]: https://github.com/xania/ObjectMapper/issues/13
[17]: https://github.com/xania/ObjectMapper/issues/17
[18]: https://github.com/xania/ObjectMapper/issues/18
[19]: https://github.com/xania/ObjectMapper/issues/19
[20]: https://github.com/xania/ObjectMapper/issues/20
[21]: https://github.com/xania/ObjectMapper/issues/21
[22]: https://github.com/xania/ObjectMapper/issues/22
[23]: https://github.com/xania/ObjectMapper/issues/23
[composition]: Xania.ObjectMapper.Tests/CompositionTests.cs
[typeResolverTests]: Xania.ObjectMapper.Tests/CompositionTests.cs#L68
[engine]: ../src/Xania.ObjectMapper/Mapper.cs
[12]: https://github.com/xania/ObjectMapper/issues/12
[15]: https://github.com/xania/ObjectMapper/issues/15
[construction]: Xania.ObjectMapper.Tests/ConstructionTests.cs
[animals]: Xania.ObjectMapper.Tests/PolymorphismTests.cs
[refs]: Xania.ObjectMapper.Tests/ReferenceTests.cs

[37]: https://github.com/xania/ObjectMapper/issues/37
[38]: https://github.com/xania/ObjectMapper/issues/38
[39]: https://github.com/xania/ObjectMapper/issues/39
[40]: https://github.com/xania/ObjectMapper/issues/40
[41]: https://github.com/xania/ObjectMapper/issues/41
[42]: https://github.com/xania/ObjectMapper/issues/42
[48]: https://github.com/xania/ObjectMapper/issues/48
[49]: https://github.com/xania/ObjectMapper/issues/49
[50]: https://github.com/xania/ObjectMapper/issues/50
[51]: https://github.com/xania/ObjectMapper/issues/51
[52]: https://github.com/xania/ObjectMapper/issues/52
[53]: https://github.com/xania/ObjectMapper/issues/53
[selectedUpdates]: Xania.ObjectMapper.Tests/SelectedUpdateTests.cs
