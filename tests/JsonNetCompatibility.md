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
| JN07_01 | For IAnimal and abstract Animal, map `dog` to Dog named Rex. Reject `unknown`, `cat` and Cat’s assembly-qualified name. | Supported | An assignable subtype still needs explicit approval. | [Paired tests][animals] use a Json.NET converter and a mapper resolver. Both allow only the literal `dog` and never resolve input as a type name. | [#21][21] |
| JN08_01 | Give a type, a member and collection items distinct conversion markers. Expect the member and item markers at their sites and the type marker elsewhere. | — | Detects precedence errors. | [Attributes][attrs], [converter][converter] | [#20][20] |
| JN09_01 | Have a wrapper request the next mapping for its own pair. Run the wrapper once, then the next match, retaining local overrides for nested arguments. A declining match adds no wrapper. | — | Separates fallback from recursion and decline. | [Composition rules][3] | [#20][20] |
| JN10_01 | Register two ordered local matches above a parent match. Select the first local match and still resolve the parent match in the parent and an unmodified sibling. | — | Checks resolver order and scope isolation. | [Resolver][resolver], [scope rules][3] | [#20][20] |
| JN11_01 | Map two links to one child in a single operation. Both must reference the same new child and its parent must be the new root. | Supported | Checks shared references and writable back-references by identity. | [Paired tests][refs] use default MapTo and Json.NET PreserveReferencesHandling.Objects. Extends the [cycle test][cycle] from [#15][15]. | [#21][21] |
| JN11_02 | On the JN11_01 graph, explicitly ignore loops. Keep both children’s values and omit each Parent edge. | Missing | A caller may need an acyclic result. | [Json.NET test][refs] verifies absent keys with ReferenceLoopHandling.Ignore. MapTo restores Parent and offers no ignore policy. | [#23][23] |
| JN11_03 | On the same graph, explicitly reject the cycle. | Missing | Callers need to detect a loop without silently dropping an edge. | [Json.NET test][refs] expects JsonSerializationException with ReferenceLoopHandling.Error. MapTo completes JN11_01 and offers no reject policy. | [#23][23] |
| JN11_04 | Map two distinct anonymous children that compare equal (Value = 7) to the same target type in one operation. Keep them distinct. | Missing | Value equality must not create aliases. | [Tests][refs] show Json.NET with PreserveReferencesHandling.Objects keeps two objects. Default MapTo merges them because [cache keys][keys] compare source values with Equals. | [#23][23] |
| JN12_01 | Capture unknown key extra in extension data and write it back. Omit a conditionally excluded field and invoke the post-read callback once. | — | Checks data retention and callback timing. | [Attributes][attrs], [resolver][resolver] | [#22][22] |
| JN13_01 | Populate an existing person with a new first name. Keep the instance and omitted last name. For new objects only, invoke a configured factory once. | — | Distinguishes update from construction. | [Settings][settings], [converter][converter] | [#19][19], [#18][18] |
| JN13_02 | Reject invalid integer text in child.age and identify the failing member in the diagnostic. | — | Makes nested validation failures actionable. | [Settings][settings], [mapper failures][errors] | [#23][23] |
| JN14_01 | Stream an array containing a string with a quote. Write valid escaping and read the original string back in order. | Adapter-specific | Token reading, escaping and writing belong to the JSON adapter. | [Guide][guide], [transport brief][22] | [#22][22] |

For the [final audit][23], track selectable loop handling (JN11_02–03)
and source identity in the operation cache (JN11_04) as separate engine
work. The passing mapper characterization for JN11_04 records the defect.

[animals]: Xania.ObjectMapper.Tests/PolymorphismTests.cs
[refs]: Xania.ObjectMapper.Tests/ReferenceTests.cs
[keys]: ../src/Xania.ObjectMapper/Pair.cs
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
