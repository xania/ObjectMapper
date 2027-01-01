# Supported API and migration guide

Use `source.Map<T>()` or `source.Map(typeof(T))` with the default mapper.
For custom configuration, create a `Mapper` and call `mapper.Map<T>(source)`
or `mapper.Map(source, typeof(T))`. `Mapper.Default` provides the built-in
configuration. All four entry points return a `MappingResult<T>` or
`MappingResult<object?>`.

## Configure resolution

Pass `IMappingResolver` instances to `new Mapper(...)` or pass delegates with
the same `Resolve(object source, Type targetType)` signature to
`Mapper.FromResolvers(...)`. The mapper snapshots the registrations. Keep
resolver configuration immutable and create a new mapper to change it.

For a non-null source, custom resolvers run in registration order, followed
by the built-in primitive, dictionary, enumerable, and object resolvers in
that order. The same sequence handles non-null dependencies. Return
`MappingResult<IMapping>.NoMatch()` to let the next resolver try, or
`Success(mapping)` to select a plan. Selection ends the search even if the
plan's `Create` later returns `NoMatch()`. A resolver's `Failure(error)` or
exception ends the mapping operation.

## Declare dependencies and construct values

An `IMapping` exposes `IEnumerable<IDependency> Dependencies` and builds its
result in `Create(ResolvedValues values)`, which returns
`MappingResult<object?>`. `Dependency<T>(name, source)` declares a typed
target. `Dependency(name, source, targetType)` declares a runtime target.
`IDependency` exposes `Name`, `TargetType`, and `Value`. The concrete
declarations expose the input as `Source`.

Names should be unique ignoring case. Use `values.Get(declaration)` with
the same typed declaration, `values[name]` for a known runtime name, or
`values.TryGetValue(name, out value)` when a dependency can be missing.
A resolved null is present. A raw null dependency source is skipped by the
current engine. To supply an explicit null to construction, resolve a
non-null source with `Mapping.Constant(null)` for a compatible target.

| Factory | Use |
| --- | --- |
| `Mapping.Object(members, targetType)` or `Mapping.Object<T>(members)` | Bind named source values to constructor parameters and properties. |
| `Mapping.Collection(items, elementType)` or `Mapping.Collection<T>(items)` | Resolve non-null items and build an array in source order, preserving duplicates. For a concrete `List<T>` target, use the built-in `Map<List<T>>()` path or explicitly construct the list with `Mapping.Custom`. |
| `Mapping.Constant(value)` | Return an already constructed value, including a compatible null. |
| `Mapping.Custom(dependencies, construct)` | Run a construction callback once every declared dependency has resolved. A missing dependency yields `NoMatch`. |

Implement `IMapping` directly when construction must handle missing values
or explicitly return a failure. The engine supplies `ResolvedValues`.

## Interpret results and diagnostics

| Status | Meaning |
| --- | --- |
| `Success` | Read `Value`. A null root source succeeds for reference and nullable targets without invoking a resolver. A selected plan can also produce a successful null for those targets. |
| `NoMatch` | No resolver accepted the source and target, or the selected plan produced no value. A resolver returning this status declines and lets the search continue. |
| `Failure` | Read `Error` for the `MappingException`. Causes include conversion and construction errors, resolver exceptions, incompatible results, and null for a non-nullable value target. |

Reading `Value` on `NoMatch` or `Failure` throws `InvalidOperationException`.
`Error` is null on `Success` and `NoMatch`. Generic and runtime `MapTo`
extensions work with both the default and configured mapper. They return the
successful value, including null, and throw `MappingException` on either
non-success outcome. For `NoMatch`, the convenience call creates the
exception. For `Failure`, it throws the result's error. Inspect `SourceType`,
`TargetType`, `Message`, and `InnerException` when the mapper wraps a cause.

## Replace removed contracts

| Legacy contract | Migration |
| --- | --- |
| `Option`, `Option<T>`, `IOption<T>` and `Some`, `None`, `IsSome`, option enumeration, `Select`, and `ToArray` | Use `MappingResult<T>` and branch on `Status`. Use `Success`, `NoMatch`, and `Failure` to express outcomes. Apply transformations or collection operations explicitly to successful values. |
| `IMappable`, `MappableObject`, `MappableDictionary`, `MappablePrimitive`, and `MappableEnumerable` | Move target selection from `To(Type)` into `IMappingResolver.Resolve(source, targetType)` and return the selected factory plan. For polymorphism, choose an approved concrete type and pass it to `Mapping.Object`. |
| `Pair`, `Pair<T1,T2>`, `IPair<T1,T2>`, and dependency `Item1`/`Item2` | Declare named `Dependency` or `Dependency<T>` values. Read `IDependency.Value` and `TargetType` when inspecting declarations. Use application tuples for unrelated pair data. |
| `PropertyDependency`, `GenericDependency` | Use `Mapping.Object` for member binding and immutable `Dependency` declarations for custom construction. |
| `IMap`, `Map<TValue>`, `Map<TKey,TValue>`, `ToMap`, and `Values` (including `Values.Empty`) | Read engine-supplied `ResolvedValues` in `Create` or a custom factory. Declare zero dependencies for construction that needs no inputs. Use ordinary dictionaries for application-owned data. |
| `ObjectMapping` and its `Ctor` and `TargetType` properties | Use `Mapping.Object` for automatic binding or `Mapping.Custom` with a typed construction callback for explicit constructor selection. |
| `ArrayMapping`, `EnumerableMapping`, `TerminalMapping`, `GenericMapping` and its `CreateFunc` | Use `Mapping.Collection`, `Mapping.Constant`, and `Mapping.Custom`, or implement `IMapping` when the callback needs explicit outcome control. |
| `NullableMapping` and `MapStringTo<T>` | Use `Map<T>` or `MapTo<T>` with the standard conversion pipeline. |
| Instance `Mapping.Source` and `Mapping.Target` | Pass the source to the mapper and specify the target as a type argument or `Type`. `Mapping` now contains static factories. |
| Subclassing `Mapper`, `CustomMappingResolvers`, `BuildInMappingResolvers`, `Cache`, and `Mapper.DepMapResult` | Compose resolvers at construction time. The mapper is sealed. Cache and traversal state belong to each operation, with no public configuration or state access. |
| `PrimitiveMappingResolver`, `DictionaryMappingResolver`, `EnumerableMappingResolver`, and `ObjectMappingResolver` | Return `NoMatch` to let the built-in pipeline run. Return `Mapping.Constant` for a value your resolver has already produced. |

Concrete plans, built-in resolver types, mutable dependency implementations,
reflection metadata, cache keys, and traversal mechanics are implementation
details. The [#40 public export audit](tests/MappingBaseline.md#public-api-audit-in-40)
lists the supported types and members.

## GraphSON resolver

Before #40, an application-owned GraphSON adapter combined properties and
edges and returned an option from its resolver.

```csharp
IOption<IMapping> Resolve(object source, Type targetType) =>
    source is GraphVertex vertex
        ? Mapping.Object(vertex.Properties.Concat(vertex.Edges), targetType).Some()
        : Option<IMapping>.None();
```

After upgrading, the application still supplies the GraphSON data and the
resolver returns an explicit result. This example combines scalar properties,
a single edge, and a collection of edges. Member names are distinct across
the two inputs.

<!-- verify-package-example: graphson -->
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Xania.ObjectMapper;

var vertex = new GraphVertex(
    new Dictionary<string, object?> { ["Id"] = "7" },
    new Dictionary<string, object?>
    {
        ["Parent"] = new { Id = "2" },
        ["Friends"] = new[] { new { Id = "5" }, new { Id = "3" }, new { Id = "5" } }
    });
var mapper = new Mapper(new GraphSonResolver());
var node = mapper.MapTo<Node>(vertex);
if (node?.Id != 7 || node.Parent?.Id != 2 ||
    node.Friends?.Select(friend => friend.Id).SequenceEqual(new[] { 5, 3, 5 }) != true)
{
    throw new InvalidOperationException("Unexpected GraphSON mapping.");
}

public sealed class GraphVertex(
    IReadOnlyDictionary<string, object?> properties,
    IReadOnlyDictionary<string, object?> edges)
{
    public IReadOnlyDictionary<string, object?> Properties { get; } = properties;
    public IReadOnlyDictionary<string, object?> Edges { get; } = edges;
}

public sealed class Node
{
    public int Id { get; set; }
    public Node? Parent { get; set; }
    public Node[]? Friends { get; set; }
}

public sealed class GraphSonResolver : IMappingResolver
{
    public MappingResult<IMapping> Resolve(object source, Type targetType) =>
        source is GraphVertex vertex && targetType == typeof(Node)
            ? MappingResult<IMapping>.Success(
                Mapping.Object<Node>(vertex.Properties.Concat(vertex.Edges)))
            : MappingResult<IMapping>.NoMatch();
}
```

## Historical Xania.Graphs-style object and collection adapters

This example uses local stand-ins for graph objects and groups of related
objects. In the historical two-stage style, a resolver first selected an
`IMappable` based on the source. Its `To(Type)` method then chose the target
plan, often by delegating to `MappableDictionary` or `MappableEnumerable`.

```csharp
IOption<IMappable> Resolve(object source) => source switch
{
    GraphObject vertex => new MappableDictionary(vertex.Members).Some<IMappable>(),
    GraphGroup group => new MappableEnumerable(group.Items).Some<IMappable>(),
    _ => Option<IMappable>.None()
};
```

After upgrading, select the plan in a single resolver. The object factory
binds the vertex members and the collection factory builds an `int[]`.
The integer conversion and custom object construction use the same mapper.

<!-- verify-package-example: graphs -->
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Xania.ObjectMapper;

var mapper = Mapper.FromResolvers(ResolveGraph, ResolveLabel);
var scores = new GraphGroup(Array.AsReadOnly(new[] { "2", "1", "2" }));
var vertex = new GraphObject(new Dictionary<string, object?> { ["Scores"] = scores });
var profile = mapper.MapTo<Profile>(vertex);
var label = mapper.MapTo<Label>(new GraphLabel("Ada", "7"));
if (profile?.Scores?.SequenceEqual(new[] { 2, 1, 2 }) != true ||
    label?.Text != "Ada" || label.Number != 7)
{
    throw new InvalidOperationException("Unexpected graph mapping.");
}

static MappingResult<IMapping> ResolveGraph(object source, Type targetType) =>
    (source, targetType) switch
    {
        (GraphObject vertex, _) when targetType == typeof(Profile) =>
            MappingResult<IMapping>.Success(Mapping.Object(vertex.Members, targetType)),
        (GraphGroup group, _) when targetType == typeof(int[]) =>
            MappingResult<IMapping>.Success(Mapping.Collection<int>(group.Items)),
        _ => MappingResult<IMapping>.NoMatch()
    };

static MappingResult<IMapping> ResolveLabel(object source, Type targetType)
{
    if (source is not GraphLabel label || targetType != typeof(Label))
        return MappingResult<IMapping>.NoMatch();

    var text = new Dependency("text", label.Text, typeof(string));
    var number = new Dependency<int>("number", label.Number);
    var mapping = Mapping.Custom([text, number], values =>
        new Label((string)values["text"]!, values.Get(number)));
    return MappingResult<IMapping>.Success(mapping);
}

public sealed class GraphObject(IReadOnlyDictionary<string, object?> members)
{
    public IReadOnlyDictionary<string, object?> Members { get; } = members;
}

public sealed class GraphGroup(IReadOnlyList<string> items)
{
    public IReadOnlyList<string> Items { get; } = items;
}

public sealed class GraphLabel(string text, string number)
{
    public string Text { get; } = text;
    public string Number { get; } = number;
}

public sealed class Profile
{
    public int[]? Scores { get; set; }
}

public sealed class Label(string text, int number)
{
    public string Text { get; } = text;
    public int Number { get; } = number;
}
```
