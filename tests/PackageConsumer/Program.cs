using System;
using System.Collections.Generic;
using System.Linq;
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
        var result = source.Map<Person>();
        Require(result.Status == MappingResultStatus.Success && result.Error is null &&
            result.Value is { Name: "Ada", Age: 36 }, "typed mapping result");
        Require(source.MapTo<Person>() is { Name: "Ada", Age: 36 }, "typed convenience method");
        Require(source.MapTo(typeof(Person)) is Person { Name: "Ada", Age: 36 }, "runtime convenience method");
        var failure = ((object?)null).Map(typeof(int));
        Require(failure is { Status: MappingResultStatus.Failure, Error: MappingException }, "failed mapping result");

        var mapper = new Mapper(new ConsumerResolver());
        var name = new Dependency<string>("name", new Plan(typeof(string), Mapping.Constant("Ada")));
        var age = new Dependency("age", "36", typeof(int));
        var custom = Mapping.Custom([name, age], values =>
            new Person { Name = values.Get(name), Age = (int)values["AGE"]! });
        Require(mapper.MapTo<Person>(new Plan(typeof(Person), custom)) is { Name: "Ada", Age: 36 },
            "custom factory with typed and runtime dependencies");

        var objectPlan = Mapping.Object<Person>(new Dictionary<string, object?> { ["Name"] = "Ada", ["Age"] = "36" });
        var delegateMapper = Mapper.FromResolvers(Resolve);
        var resolved = delegateMapper.Map(new Plan(typeof(Person), objectPlan), typeof(Person));
        Require(resolved is { Status: MappingResultStatus.Success, Value: Person { Name: "Ada", Age: 36 } },
            "object factory through a delegate resolver");
        var wrappedMapper = Mapper.FromResolvers((value, targetType) =>
        {
            if (targetType != typeof(Person))
                return MappingResult<IMapping>.NoMatch();
            var inner = Dependency<Person>.NextMatch("inner", value);
            return MappingResult<IMapping>.Success(Mapping.Custom([inner], values =>
            {
                var person = values.Get(inner);
                return new Person { Name = "Wrapped " + person.Name, Age = person.Age };
            }));
        });
        Require(wrappedMapper.MapTo<Person>(source) is { Name: "Wrapped Ada", Age: 36 },
            "explicit next-match dependency resolved through the package");

        var collection = Mapping.Collection<int>(new[] { "2", "1", "2" });
        var numbers = mapper.MapTo<int[]>(new Plan(typeof(int[]), collection));
        Require(numbers is not null && numbers.SequenceEqual(new[] { 2, 1, 2 }), "collection factory");

        var nullableCollection = Mapping.Collection<string?>(new string?[] { "first", null });
        var nullableItems = mapper.MapTo<string?[]>(new Plan(typeof(string[]), nullableCollection));
        Require(nullableItems is not null && nullableItems.SequenceEqual(new string?[] { "first", null }), "nullable collection factory");

        Console.WriteLine("Package consumer verified mapping results, convenience methods, resolvers, dependencies and factories.");
    }

    private static void Require(bool condition, string scenario)
    {
        if (!condition)
            throw new InvalidOperationException($"Package consumer failed: {scenario}.");
    }

    private static MappingResult<IMapping> Resolve(object obj, Type targetType) =>
        obj is Plan plan && plan.Target == targetType
            ? MappingResult<IMapping>.Success(plan.Mapping)
            : MappingResult<IMapping>.NoMatch();

    private sealed class Plan(Type target, IMapping mapping)
    {
        public Type Target { get; } = target;
        public IMapping Mapping { get; } = mapping;
    }

    private sealed class ConsumerResolver : IMappingResolver
    {
        public MappingResult<IMapping> Resolve(object obj, Type targetType) => Program.Resolve(obj, targetType);
    }
}
