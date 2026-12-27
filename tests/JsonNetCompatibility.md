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

[ConversionTests][pair] defines common NUnit tests inherited by two fixtures.
JsonNetConversionTests serializes the source string before deserializing it
as an integer, so the JSON input is a quoted string. ObjectMapperConversionTests
passes the original string directly to MapTo. Both use the same expected
integer. Both fixtures require non-null results for these conversions.
Add shared expectations to the base fixture and characterize differences
in each concrete fixture under the same scenario ID. Run the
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
| JN06_01 | Convert dictionary entry `scores: ["2","1"]` to the sole entry `scores: [2,1]` in a Dictionary of string to IList of int. | Missing | Checks key preservation and nested conversion. | [Json.NET][jsonCollections] succeeds. [Mapper][mapperCollections] produces a key-value pair array and the dictionary cast throws InvalidCastException. | [#23][23] |
| JN06_02 | Append `["2","1","2"]` to a getter-only ICollection of int seeded with 0. Keep the instance and obtain `[0,2,1,2]`. | Supported | Checks identity, conversion, order and duplicates. | [Paired assertions][collections] extend the [#5][5] [append case][append]. | — |
| JN06_03 | Map nested Owner.Numbers from `["2","1","2"]` to an int array `[2,1,2]`. Replace the initialized array and leave the original `[0]` unchanged. | Supported | Checks nested construction and fixed-size replacement. | [Paired assertions][collections] | — |
| JN06_04 | Map `["2","1","2"]` to IList of int with contents `[2,1,2]`. | Supported | Checks interface assignment and order. No resizing is required. | [Paired assertions][collections] | — |
| JN06_05 | Append the same input to a writable IList of int seeded with 0. Keep the instance and obtain `[0,2,1,2]`. | Partially supported | Isolates the effect of a setter compared with JN06_02. | [Json.NET][jsonCollections] appends. [Mapper][mapperCollections] replaces with `[2,1,2]` and leaves the old list at `[0]`. | [#23][23] |
| JN06_06 | Map `["2","1","2"]` to a concrete List of int containing `[2,1,2]`. | Missing | Separates concrete construction from JN06_04. | [Json.NET][jsonCollections] succeeds. [Mapper][mapperCollections] throws InvalidCastException casting the array to List. | [#23][23] |
| JN07_01 | For interface and abstract targets, map approved discriminator dog to Dog and reject unknown discriminators. | — | Limits construction to explicitly selected subtypes. | [Subtype policy][21], [converter][converter] | [#21][21] |
| JN08_01 | Give a type, a member and collection items distinct conversion markers. Expect the member and item markers at their sites and the type marker elsewhere. | — | Detects precedence errors. | [Attributes][attrs], [converter][converter] | [#20][20] |
| JN09_01 | Have a wrapper request the next mapping for its own pair. Run the wrapper once, then the next match, retaining local overrides for nested arguments. A declining match adds no wrapper. | — | Separates fallback from recursion and decline. | [Composition rules][3] | [#20][20] |
| JN10_01 | Register two ordered local matches above a parent match. Select the first local match and still resolve the parent match in the parent and an unmodified sibling. | — | Checks resolver order and scope isolation. | [Resolver][resolver], [scope rules][3] | [#20][20] |
| JN11_01 | Map a root with two links to one child and a back-reference. Both links must point to the same mapped child and its parent must be the mapped root. | — | Requires identity within one operation. Configure reference preservation on the JSON side. | [Mapper cycle][cycle], [identity policy][3] | [#21][21] |
| JN11_02 | Under an explicit ignore-loop policy, omit the back-edge and keep the child. | — | Separates loop handling from identity preservation. | [Settings][settings] | [#21][21] |
| JN12_01 | Capture unknown key extra in extension data and write it back. Omit a conditionally excluded field and invoke the post-read callback once. | — | Checks data retention and callback timing. | [Attributes][attrs], [resolver][resolver] | [#22][22] |
| JN13_01 | Populate an existing Person named Old Lovelace with only FirstName Ada. The supplied instance must become Ada Lovelace. | Missing | Checks in-place update and retention of omitted members. | [Json.NET PopulateObject][populate] changes the supplied person. [MapTo][mapTo] accepts a source and target type only. There is no destination argument for this operation. | [#23][23] |
| JN13_02 | Reject invalid integer text in child.age and identify the failing member in the diagnostic. | — | Makes nested validation failures actionable. | [Settings][settings], [mapper failures][errors] | [#23][23] |
| JN13_03 | Set only Child.FirstName to Ada on an initialized writable child named Old Lovelace. Keep the child and its last name. | Partially supported | Distinguishes nested reuse from creating a new child. | [Json.NET][populate] reuses the child. [Mapper][mapperCollections] creates Ada with a null last name and leaves Old Lovelace unchanged. | [#23][23] |
| JN13_04 | Invoke a configured factory once for a new person and never for an existing person. | — | Separates the construction part of JN13_01 for independent assessment. | [Settings][settings], [converter][converter] | [#18][18] |
| JN14_01 | Stream an array containing a string with a quote. Write valid escaping and read the original string back in order. | Adapter-specific | Token reading, escaping and writing belong to the JSON adapter. | [Guide][guide], [transport brief][22] | [#22][22] |

## Population and collection audit

For [#19][19], the tests use default settings. During [the final audit][23],
track dictionary and concrete list construction (JN06_01, JN06_06),
writable member reuse (JN06_05, JN13_03) and caller-supplied destinations
(JN13_01) as separate engine work. The exception assertions record current
behavior. Replace them with the shared expectations when support lands.

[pair]: Xania.ObjectMapper.Tests/ConversionTests.cs#L13
[collections]: Xania.ObjectMapper.Tests/ConversionTests.cs#L19-L43
[jsonCollections]: Xania.ObjectMapper.Tests/ConversionTests.cs#L77-L100
[populate]: Xania.ObjectMapper.Tests/ConversionTests.cs#L103-L121
[mapperCollections]: Xania.ObjectMapper.Tests/ConversionTests.cs#L132-L166
[mapTo]: ../src/Xania.ObjectMapper/ObjectMapperExtensions.cs
[5]: https://github.com/xania/ObjectMapper/issues/5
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
