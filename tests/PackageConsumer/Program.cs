using System;
using Xania.ObjectMapper;

public class Person
{
    public string? Name { get; set; }
    public int Age { get; set; }
}

public static class Program
{
    public static void Main()
    {
        var source = new { Name = "Ada", Age = "36" };
        var person = source.MapTo<Person>();
        if (person?.Name != "Ada" || person.Age != 36)
            throw new InvalidOperationException("Expected Ada with integer age 36.");

        Console.WriteLine("Mapped {0}, age {1}.", person.Name, person.Age);
    }
}
