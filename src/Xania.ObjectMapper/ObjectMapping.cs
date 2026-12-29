using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;

namespace Xania.ObjectMapper
{
    public class ObjectMapping : IMapping
    {

        public ObjectMapping(IEnumerable<KeyValuePair<string, object?>> pairs, Type targetType)
            : this(pairs, targetType, GetConstructorInfo(targetType))
        {
        }

        private static ConstructorInfo GetConstructorInfo(Type targetType)
        {
            var ctor = targetType.GetConstructors().OrderBy(e => e.GetParameters().Length)
                .FirstOrDefault();

            if (ctor == null)
                throw new InvalidOperationException($"Could not find a contructor for type {targetType}");

            return ctor;
        }

        public ObjectMapping(IEnumerable<KeyValuePair<string, object?>> pairs, Type targetType, ConstructorInfo ctor)
        {
            TargetType = targetType;
            Ctor = ctor;

            var keyValuePairs = pairs as KeyValuePair<string, object?>[] ?? pairs.ToArray();
            var parameters = ctor.GetParameters();
            var excludes = parameters.ToLookup(p => p.Name, StringComparer.InvariantCultureIgnoreCase);
            var propertyMappings = SelectProperties(keyValuePairs, targetType).Where(p => !excludes.Contains(p.Name));

            var parameterMappings =
                from sourceKvp in keyValuePairs
                from targetPar in parameters
                where string.Equals(targetPar.Name, sourceKvp.Key, StringComparison.InvariantCultureIgnoreCase)
                select new GenericDependency
                {
                    Name = targetPar.Name,
                    Value = sourceKvp.Value,
                    TargetType = targetPar.ParameterType
                };

            Dependencies = propertyMappings.Cast<IDependency>().Concat(parameterMappings).ToArray();
        }

        internal static IEnumerable<PropertyDependency> SelectProperties(
            IEnumerable<KeyValuePair<string, object?>> pairs, Type targetType)
        {
            var properties = TypeDescriptor.GetProperties(targetType);
            return from source in pairs
                   from PropertyDescriptor property in properties
                   where property.Name.Equals(source.Key, StringComparison.InvariantCultureIgnoreCase)
                   select new PropertyDependency { Value = source.Value, Property = property, SourceName = source.Key };
        }

        internal static IEnumerable<(PropertyDependency Property, object? Value)> PrepareProperties(
            IEnumerable<IDependency> dependencies, IMap<string, object?> values)
        {
            return (from property in dependencies.OfType<PropertyDependency>()
                    let value = values[property.Name]
                    where value.IsSome
                    select (property, value.Value)).ToArray();
        }

        internal static void ApplyProperties(object instance,
            IEnumerable<(PropertyDependency Property, object? Value)> updates)
        {
            foreach (var update in updates)
                update.Property.SetValue(instance, update.Value);
        }

        public Type TargetType { get; }
        public ConstructorInfo Ctor { get; }
        public IEnumerable<IDependency> Dependencies { get; }

        public IOption<object?> Create(IMap<string, object?> values)
        {
            var parameters = Ctor.GetParameters().Select(p =>
            {
                var value = values[p.Name];
                return !value.IsSome && p.HasDefaultValue && !Dependencies.Any(d => d.Name == p.Name)
                    ? Option<object?>.Some(p.DefaultValue)
                    : value;
            }).ToArray();
            if (!parameters.IsSome)
                return Option<object?>.None();

            var instance = Ctor.Invoke(parameters.Value);
            ApplyProperties(instance, PrepareProperties(Dependencies, values));

            return instance.Some();
        }
    }

    public class MappableDictionary : IMappable
    {
        private readonly IEnumerable<KeyValuePair<string, object?>> _values;

        public MappableDictionary(IEnumerable<KeyValuePair<string, object?>> values)
        {
            _values = values;
        }

        public MappableDictionary(IDictionary<string, object?> values)
        {
            _values = values;
        }

        public IOption<IMapping> To(Type targetType)
        {
            return new ObjectMapping(_values, targetType).Some();
        }
    }

    public class GenericDependency : IDependency
    {
        public string Name { get; set; } = null!;
        public object? Value { get; set; }
        public Type TargetType { get; set; } = null!;
        public object? Item1 => Value;
        public Type Item2 => TargetType;
    }

    /// <summary>
    /// Terminal dependency is kind of constant mapping with no underlying dependencies. 
    /// </summary>
    public class TerminalMapping : IMapping
    {
        public TerminalMapping(object? instance)
        {
            Instance = instance;
        }

        public object? Instance { get; }

        public IEnumerable<IDependency> Dependencies { get; } = Enumerable.Empty<IDependency>();

        public IOption<object?> Create(IMap<string, object?> values)
        {
            return Option<object?>.Some(Instance);
        }
    }

    public class GenericMapping : IMapping
    {
        public GenericMapping(Func<IMap<string, object?>, IOption<object?>> createFunc, IEnumerable<IDependency> dependencyMappings)
        {
            Dependencies = dependencyMappings;
            CreateFunc = createFunc;
        }
        public IEnumerable<IDependency> Dependencies { get; }
        public Func<IMap<string, object?>, IOption<object?>> CreateFunc { get; }

        public IOption<object?> Create(IMap<string, object?> values)
        {
            return CreateFunc(values);
        }
    }

    public interface IMappingResolver
    {
        IOption<IMappable> Resolve(object obj);
    }

    public interface IMapping
    {
        IEnumerable<IDependency> Dependencies { get; }
        IOption<object?> Create(IMap<string, object?> values);
    }

    public interface IMappable
    {
        IOption<IMapping> To(Type targetType);
    }
}
