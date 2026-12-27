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

[ConversionTests][pair] defines shared NUnit tests inherited by two fixtures.
JsonNetConversionTests serializes each source before deserializing it
as the target type, so a source string remains quoted in JSON.
ObjectMapperConversionTests passes the original source directly to MapTo.
[ConstructionTests][construction] compares configured paths and records
divergent outcomes explicitly. Run the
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
| JN03_01 | Map both an object and a dictionary with firstName Ada to FirstName Ada. | Supported | Checks equivalent member binding across source shapes. | [Paired inputs][pair], [mapper baseline][inputs] | — |
| JN03_02 | Round-trip a named object and an array of two such objects through JSON. Preserve names and order. | — | Checks both adapter directions. | [Guide][guide] | [#22][22] |
| JN04_01 | Bind text `"7"` to an immutable record's int constructor argument. Prefer the explicit constructor and retain the optional label `standard` when omitted. | Partially supported | Separates constructor selection from missing argument handling. | [Ticket cases][construction] agree on 7 and `priority` when supplied. Omission yields no mapped object. See audit notes below. | [#13][13], [#23][23] |
| JN04_02 | Infer the sole public constructor of a getter-only class from object and dictionary inputs. Bind label `seven` and text id `"7"` to (int 7, string seven). | Supported | Reversed input order checks binding by name and typed conversion. | [Paired immutable class][pair] | — |
| JN04_03 | With empty and int constructors available, select the empty one and set Id to 7. | Supported | The constructor marker distinguishes two paths yielding the same Id. | [Paired overloads][pair] | — |
| JN05_01 | Under camel case, set FirstName, a public field, a renamed public property and an explicitly named private property. Preserve ignored and unmarked private values. Read the private values through Summary. | Partially supported | Distinguishes case matching, visibility, aliases and exclusions. | [Profile comparison][construction] agrees on FirstName and the hidden value. See audit notes below. | [#23][23] |
| JN05_02 | With a snake-case policy, bind dictionary key `first_name` to FirstName and obtain `Ada`. | Missing | The underscore distinguishes a naming policy from case-insensitive matching. | [Profile comparison][construction] gives `Ada` with Json.NET's SnakeCaseNamingStrategy. Default Json.NET and ObjectMapper both retain `initial`. | [#23][23] |
| JN06_01 | Map nested arrays of `["2","1"]` into dictionary values typed as IList of int. Preserve the key and order `[2,1]`. | — | Tests nested element conversion and interface construction. | [Guide][guide] | [#19][19] |
| JN06_02 | Populate a getter-only list containing 0 with `[2,1,2]`. Reuse it and obtain `[0,2,1,2]`. | — | Detects replacement and duplicate loss. | [Mapper append][append], [settings][settings] | [#19][19] |
| JN07_01 | For interface and abstract targets, map approved discriminator dog to Dog and reject unknown discriminators. | — | Limits construction to explicitly selected subtypes. | [Subtype policy][21], [converter][converter] | [#21][21] |
| JN08_01 | Give a type, a member and collection items distinct conversion markers. Expect the member and item markers at their sites and the type marker elsewhere. | — | Detects precedence errors. | [Attributes][attrs], [converter][converter] | [#20][20] |
| JN09_01 | Have a wrapper request the next mapping for its own pair. Run the wrapper once, then the next match, retaining local overrides for nested arguments. A declining match adds no wrapper. | — | Separates fallback from recursion and decline. | [Composition rules][3] | [#20][20] |
| JN10_01 | Register two ordered local matches above a parent match. Select the first local match and still resolve the parent match in the parent and an unmodified sibling. | — | Checks resolver order and scope isolation. | [Resolver][resolver], [scope rules][3] | [#20][20] |
| JN11_01 | Map a root with two links to one child and a back-reference. Both links must point to the same mapped child and its parent must be the mapped root. | — | Requires identity within one operation. Configure reference preservation on the JSON side. | [Mapper cycle][cycle], [identity policy][3] | [#21][21] |
| JN11_02 | Under an explicit ignore-loop policy, omit the back-edge and keep the child. | — | Separates loop handling from identity preservation. | [Settings][settings] | [#21][21] |
| JN12_01 | Capture unknown key extra in extension data and write it back. Omit a conditionally excluded field and invoke the post-read callback once. | — | Checks data retention and callback timing. | [Attributes][attrs], [resolver][resolver] | [#22][22] |
| JN13_01 | For a new product with no public constructor, invoke a configured factory once and set Id to int 7 from text. | Supported | Counts calls separately from checking the typed result. | [DefaultCreator and GenericMapping][construction] each call the factory once. Existing instances are tracked in JN13_03. | [API review][12] |
| JN13_02 | Reject invalid integer text in child.age and identify the failing member in the diagnostic. | — | Makes nested validation failures actionable. | [Settings][settings], [mapper failures][errors] | [#23][23] |
| JN13_03 | Populate an existing person with a new first name. Keep the instance and omitted last name. Never invoke the configured factory. | — | Completes the update half of JN13_01 independently of new object creation. | [Settings][settings], [converter][converter] | [#19][19] |
| JN14_01 | Stream an array containing a string with a quote. Write valid escaping and read the original string back in order. | Adapter-specific | Token reading, escaping and writing belong to the JSON adapter. | [Guide][guide], [transport brief][22] | [#22][22] |

## Construction audit notes

[Assessment #18][18] found the following gaps for [final triage][23].

- **JN04_01** — With the default mapper, the empty constructor wins and
  assigning the getter-only Id throws `InvalidOperationException` ("read only").
  Registering an explicit `ObjectMapping` with the typed constructor matches
  `JsonConstructor` when both arguments are supplied. Without label, Json.NET
  defaults to null. The test uses `DefaultValue("standard")` with
  `DefaultValueHandling.Populate` to obtain the declared default.
  ObjectMapper returns null for the whole record. Review absent arguments
  alongside [#13][13] and the extension points alongside [#12][12].
- **JN05_01** — The [camel-case strategy][resolver] preserves explicit names.
  Json.NET sets PublicField to `field`, maps `display_name` to `Ada L.`,
  and maps `Alias_ID` to the private Code, producing `custom/secret`.
  ObjectMapper matches firstName case-insensitively but leaves the field
  and both aliases at `initial`, producing `initial/secret`. It writes
  `overwrite` to Ignored where Json.NET keeps `initial`. Track field binding,
  private opt-in, naming policies and exclusions as generic mapper capabilities.

[pair]: Xania.ObjectMapper.Tests/ConversionTests.cs
[construction]: Xania.ObjectMapper.Tests/ConstructionTests.cs
[12]: https://github.com/xania/ObjectMapper/issues/12
[13]: https://github.com/xania/ObjectMapper/issues/13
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
