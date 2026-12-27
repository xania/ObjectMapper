# Json.NET compatibility inventory

The first two digits in each ID identify the group in [#3][3]. Append new
scenario numbers within that group and keep existing IDs stable. Use the ID
as the NUnit method prefix. Each row specifies an input and observable
outcome, the reason for checking it, evidence and the next assessment.

## Reading the evidence

A dash means classification is pending. Guides and specifications establish
expectations. [Existing mapper tests][baseline] show one side only.
Assign one of these five statuses once evidence is available.

- **Supported** — both implementations satisfy the same assertion on net472 and net10.0.
- **Partially supported** — evidence identifies both a passing subset and an unmet requirement.
- **Missing** — a reference case or reproducible specification exposes a required capability the engine lacks.
- **Intentionally different** — an approved mapping rule calls for a different result. Record the reason and both outcomes.
- **Adapter-specific** — the behavior belongs to JSON transport or representation outside generic mapping.

Use Json.NET defaults unless the row specifies a policy. Record settings
with the evidence. Link confirmed gaps to separate implementation work
during [triage][23]. The follow-ups below assess behavior only.

## Paired comparison

[ConversionTests][pair] defines one NUnit test inherited by two fixtures.
JsonNetConversionTests serializes the source string before deserializing it
as an integer, so the JSON input is a quoted string. ObjectMapperConversionTests
passes the original string directly to MapTo. Both use the same expected
integer. Add common conversion cases to the base fixture. Run the
[full suite](../README.md#build-and-test) and check both fixture results on
each target. Only the [test project](Xania.ObjectMapper.Tests/Xania.ObjectMapper.Tests.csproj)
references Newtonsoft.Json, [pinned to 13.0.4](../Directory.Packages.props).

## Scenarios

| ID | Group and expected outcome | Status | Rationale | Evidence or specification | Follow-up |
| --- | --- | --- | --- | --- | --- |
| JN01_01 | Scalar conversion of string `"123"` to Int32 yields `123`. | Supported | Checks numeric parsing from text. | [Paired assertion][pair] | — |
| JN01_02 | Convert `256` to byte and `"abc"` to int. Reject both. | — | Distinguishes overflow from malformed input. | [Mapper failures][errors], [guide][guide] | [#17][17] |
| JN01_03 | Parse enum name `Friday` and a canonical GUID into the corresponding typed values. | — | Detects unintended string retention. | [Guide][guide] | [#17][17] |
| JN01_04 | With fr-FR and format `dd/MM/yyyy`, parse `03/04/2026` as 3 April and format it back identically. | — | Makes date order explicit. | [Settings][settings] | [#17][17] |
| JN02_01 | For a nullable integer initialized to 7, omission preserves 7 and explicit null clears it. Reject omission of a required member. | — | Separates defaults, nullability and validation. | [Mapper defaults][defaults], [attributes][attrs] | [#17][17] |
| JN03_01 | Map both an object and a dictionary with firstName Ada to FirstName Ada. | — | Checks equivalent member binding across source shapes. | [Mapper inputs][inputs], [guide][guide] | [#18][18] |
| JN03_02 | Round-trip a named object and an array of two such objects through JSON. Preserve names and order. | — | Checks both adapter directions. | [Guide][guide] | [#22][22] |
| JN04_01 | Bind text `"7"` to an immutable record's int constructor argument. With an explicit constructor choice, use it over the inferred one and retain the declared optional label when omitted. | — | Checks typed construction without setters. | [Attributes][attrs], [construction brief][18] | [#18][18] |
| JN05_01 | Under camel case, bind a public field and an explicitly included private member with a custom name. Leave an ignored property untouched and expose the result via a read-only getter. | — | Tests visibility and explicit naming precedence. | [Attributes][attrs], [resolver][resolver] | [#18][18] |
| JN06_01 | Map nested arrays of `["2","1"]` into dictionary values typed as IList of int. Preserve the key and order `[2,1]`. | — | Tests nested element conversion and interface construction. | [Guide][guide] | [#19][19] |
| JN06_02 | Populate a getter-only list containing 0 with `[2,1,2]`. Reuse it and obtain `[0,2,1,2]`. | — | Detects replacement and duplicate loss. | [Mapper append][append], [settings][settings] | [#19][19] |
| JN07_01 | For interface and abstract targets, map approved discriminator dog to Dog and reject unknown discriminators. | — | Limits construction to explicitly selected subtypes. | [Subtype policy][21], [converter][converter] | [#21][21] |
| JN08_01 | Expect type:x on Plain, member:x on Member and item:y, item:z on Items. | Partially supported | A type rule works across sites. Only Json.NET selects the site overrides. | [Paired markers][composition], [attributes][attrs] | [Site selection](#site-selection) · [#23][23] |
| JN09_01 | A decline yields base:x. A wrapper requests the next mapping once for its own pair and retains local overrides for nested arguments. | Partially supported | Decline and typed dependencies work. An ordinary same-pair dependency yields no value. | [Paired decline and mapper probes][composition], [rules][3] | [Explicit fallback](#explicit-fallback) · [#23][23] |
| JN10_01 | Choose the first local match before either parent match. Keep the first parent match in the parent and sibling. | Partially supported | Flat order and independent lists work. The engine has no scope hierarchy. | [Paired order and isolation probe][composition], [rules][3] | [Scope lookup](#scope-lookup) · [#23][23] |
| JN11_01 | Map a root with two links to one child and a back-reference. Both links must point to the same mapped child and its parent must be the mapped root. | — | Requires identity within one operation. Configure reference preservation on the JSON side. | [Mapper cycle][cycle], [identity policy][3] | [#21][21] |
| JN11_02 | Under an explicit ignore-loop policy, omit the back-edge and keep the child. | — | Separates loop handling from identity preservation. | [Settings][settings] | [#21][21] |
| JN12_01 | Capture unknown key extra in extension data and write it back. Omit a conditionally excluded field and invoke the post-read callback once. | — | Checks data retention and callback timing. | [Attributes][attrs], [resolver][resolver] | [#22][22] |
| JN13_01 | Populate an existing person with a new first name. Keep the instance and omitted last name. For new objects only, invoke a configured factory once. | — | Distinguishes update from construction. | [Settings][settings], [converter][converter] | [#19][19], [#18][18] |
| JN13_02 | Reject invalid integer text in child.age and identify the failing member in the diagnostic. | — | Makes nested validation failures actionable. | [Settings][settings], [mapper failures][errors] | [#23][23] |
| JN14_01 | Stream an array containing a string with a quote. Write valid escaping and read the original string back in order. | Adapter-specific | Token reading, escaping and writing belong to the JSON adapter. | [Guide][guide], [transport brief][22] | [#22][22] |

## Composition assessment

For [#20][20], run the [full suite](../README.md#build-and-test) and inspect
[CompositionTests][composition] by matrix ID. Paired cases exercise the same
inputs in one test. Scope and fallback expectations come from [#3][3].
The following gaps remain for [final triage][23] and [resolver API review][12].

### Site selection

Register a string-to-Marker rule for the type, then override Member and
each element of Items. Json.NET uses a settings converter, a property
converter and an item converter respectively. ObjectMapper's [resolver][engine]
receives the source and its candidate receives the target type. Neither
receives the member or item site. The type rule produces type:x twice
and type:y, type:z. Recheck the expected row after site selection exists.

For a separate [identity check][21], change Items in JN08_01 to
`["x", "y"]` with the other properties unchanged. On both targets the
mapped array was empty even with only the type rule, where type:x and
type:y were expected. Review with [#13][13] and [#15][15].

### Explicit fallback

In the paired decline case the first candidate rejects the input
(`CanConvert` returns false or `Resolve` returns None). No wrapper runs.
In the mapper probe the wrapper accepts, declares the original string
and Marker type as an ordinary dependency, and runs Create once with
no inner result. [Map][engine] skips a pair already pending on its stack.
There is no dependency instruction to resume after the current candidate.

To test that missing operation, map "x" to Box in a child scope. Register
a child Box wrapper and a child string-to-Marker rule labeled local.
In the parent register BoxResolver and a Marker rule labeled parent.
Have the wrapper declare a next-match dependency for the same "x" and
Box pair. Only that request skips the wrapper. Expect one wrapper creation
around one parent Box whose Child.Value is local:x. A fresh child request
must wrap once again. A declining wrapper must yield the unwrapped Box
with local:x. All construction consumes engine-supplied values.

### Scope lookup

Json.NET settings converters and mapper resolvers both select the first
match in either registration order. The isolation probe manually supplies
three lists sharing resolver instances. BoxResolver declares a Marker
dependency, so the nested result also checks the active list.

Repeat with actual scopes when available. Register BoxResolver and ordered
Marker rules parent, other in the root. Create two children and register
a, b only in the first. Map "x" to Box in root, first child, sibling and
root again. Expect parent:x, a:x, parent:x, parent:x. Reverse the child
order to get b:x only there. Decline both local rules to get parent:x,
then reverse the root order to get other:x wherever lookup reaches root.

[composition]: Xania.ObjectMapper.Tests/CompositionTests.cs
[engine]: ../src/Xania.ObjectMapper/Mapper.cs
[12]: https://github.com/xania/ObjectMapper/issues/12
[13]: https://github.com/xania/ObjectMapper/issues/13
[15]: https://github.com/xania/ObjectMapper/issues/15
[pair]: Xania.ObjectMapper.Tests/ConversionTests.cs#L11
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
[17]: https://github.com/xania/ObjectMapper/issues/17
[18]: https://github.com/xania/ObjectMapper/issues/18
[19]: https://github.com/xania/ObjectMapper/issues/19
[20]: https://github.com/xania/ObjectMapper/issues/20
[21]: https://github.com/xania/ObjectMapper/issues/21
[22]: https://github.com/xania/ObjectMapper/issues/22
[23]: https://github.com/xania/ObjectMapper/issues/23
