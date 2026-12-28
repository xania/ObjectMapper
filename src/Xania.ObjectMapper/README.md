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

The package targets .NET Standard 2.0 and supports modern .NET and .NET Framework 4.7.2 or later.
