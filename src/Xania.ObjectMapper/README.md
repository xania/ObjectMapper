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

The package targets .NET Standard 2.0 and supports modern .NET and .NET Framework 4.7.2 or later.
