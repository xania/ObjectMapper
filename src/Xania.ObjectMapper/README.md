# Xania.ObjectMapper

Use `MapTo<T>()` to copy matching properties and convert values to the destination types.

```csharp
using Xania.ObjectMapper;

var source = new { Name = "Ada", Age = "36" };
var person = source.MapTo<Person>();
// person.Name is "Ada" and person.Age is the integer 36.

public class Person
{
    public string? Name { get; set; }
    public int Age { get; set; }
}
```

Use `source.Map<Person>()` or `source.Map(typeof(Person))` to inspect
`Status` before reading `Value`. A `Success` can contain null for reference
or nullable targets. `NoMatch` means no mapping produced a value. A
`Failure` carries a `MappingException` in `Error`.

`source.MapTo<Person>()` and `source.MapTo(typeof(Person))` return the
successful value or throw `MappingException`. For a configured mapper,
use `mapper.Map<Person>(source)`, `mapper.Map(source, typeof(Person))`
or the corresponding `MapTo` calls.

## Declare construction in a resolver

Implement `IMappingResolver.Resolve(source, targetType)` and pass your resolvers
to `new Mapper(...)`, or pass resolver delegates to `Mapper.FromResolvers(...)`.
The mapper snapshots the registrations and invokes them in registration order,
then tries the built-ins. Return `Option<IMapping>.None()` to let the next
resolver try. The first accepted mapping owns that source and target pair.
An exception ends the operation with `Failure`. Resolver implementations and
delegates should use immutable configuration so they can be reused safely.

Use `mapper.CreateScope(localResolver, ...)` to create a child mapper.
It tries its local registrations in order, then each ancestor's registrations
from nearest to farthest, then the built-ins. Each child snapshots its
registrations and can have children of its own.

The engine resolves dependencies from the original requesting scope before
calling your construction function, even when an ancestor supplied the
mapping. For example, this mapping builds the `Person` above.

```csharp
var age = new Dependency<int>("age", "36");
var name = new Dependency("name", "Ada", typeof(string));
IMapping personMapping = Mapping.Custom([age, name], values => new Person
{
    Age = values.Get(age),
    Name = (string?)values["name"]
});
```

Use the same typed declaration for `Get`, or look up a runtime-typed value
by name. Names must be unique ignoring case. A missing dependency skips
construction. A resolved null is present.

- `Mapping.Constant(value)` returns an already constructed value.
- `Mapping.Object(members, targetType)` binds named source values to constructor
  parameters and properties. Use `Mapping.Object<Person>(members)` for a known type.
- `Mapping.Collection(items, elementType)` or `Mapping.Collection<Person>(items)`
  resolves non-null source items in order and builds an array.

`IDependency` no longer inherits `IPair`. Use `Value` and `TargetType` in
place of `Item1` and `Item2`.

The package targets .NET Standard 2.0 and supports modern .NET and .NET Framework 4.7.2 or later.
