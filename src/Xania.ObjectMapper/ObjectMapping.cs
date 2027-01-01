using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;

namespace Xania.ObjectMapper
{
    internal sealed class ObjectMapping : IMapping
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
            Ctor = ctor;

            var keyValuePairs = pairs as KeyValuePair<string, object?>[] ?? pairs.ToArray();
            var parameters = ctor.GetParameters();
            var excludes = parameters.ToLookup(p => p.Name, StringComparer.InvariantCultureIgnoreCase);
            var selected = SelectProperties(keyValuePairs, targetType).ToArray();
            var propertyMappings = selected.Where(p => !excludes.Contains(p.Name));
            PopulateProperties = Array.AsReadOnly(selected.Where(p => !excludes.Contains(p.Name) || !p.Property.IsReadOnly).ToArray());

            var parameterMappings =
                from sourceKvp in keyValuePairs
                from targetPar in parameters
                where string.Equals(targetPar.Name, sourceKvp.Key, StringComparison.InvariantCultureIgnoreCase)
                select new Dependency(targetPar.Name, sourceKvp.Value, targetPar.ParameterType);

            Dependencies = Array.AsReadOnly(propertyMappings.Cast<IDependency>().Concat(parameterMappings).ToArray());
        }

        internal static IEnumerable<PropertyDependency> SelectProperties(
            IEnumerable<KeyValuePair<string, object?>> pairs, Type targetType)
        {
            var properties = TypeDescriptor.GetProperties(targetType);
            return from source in pairs
                   from PropertyDescriptor property in properties
                   where property.Name.Equals(source.Key, StringComparison.InvariantCultureIgnoreCase)
                   select new PropertyDependency(source.Value, property, source.Key);
        }

        internal static IEnumerable<(PropertyDependency Property, object? Value)> PrepareProperties(
            IEnumerable<IDependency> dependencies, ResolvedValues values)
        {
            return dependencies.OfType<PropertyDependency>().Where(p => values.TryGetValue(p.Name, out _))
                .Select(p => (p, values[p.Name])).ToArray();
        }

        internal static void ApplyProperties(object instance,
            IEnumerable<(PropertyDependency Property, object? Value)> updates)
        {
            foreach (var update in updates)
                update.Property.SetValue(instance, update.Value);
        }

        internal IReadOnlyList<PropertyDependency> PopulateProperties { get; }
        private ConstructorInfo Ctor { get; }
        public IEnumerable<IDependency> Dependencies { get; }

        public MappingResult<object?> Create(ResolvedValues values)
        {
            var parameters = new List<object?>();
            foreach (var parameter in Ctor.GetParameters())
            {
                if (values.TryGetValue(parameter.Name, out var value))
                    parameters.Add(value);
                else if (parameter.HasDefaultValue && !Dependencies.Any(d => d.Name.Equals(parameter.Name, StringComparison.InvariantCultureIgnoreCase)))
                    parameters.Add(parameter.DefaultValue);
                else
                    return MappingResult<object?>.NoMatch();
            }

            var instance = Ctor.Invoke(parameters.ToArray());
            ApplyProperties(instance, PrepareProperties(Dependencies, values));
            return MappingResult<object?>.Success(instance);
        }
    }

    /// <summary>
    /// Terminal dependency is kind of constant mapping with no underlying dependencies. 
    /// </summary>
    internal sealed class TerminalMapping : IMapping
    {
        public TerminalMapping(object? instance)
        {
            Instance = instance;
        }

        public object? Instance { get; }

        public IEnumerable<IDependency> Dependencies { get; } = Enumerable.Empty<IDependency>();

        public MappingResult<object?> Create(ResolvedValues values)
        {
            return MappingResult<object?>.Success(Instance);
        }
    }

    internal sealed class GenericMapping : IMapping
    {
        public GenericMapping(Func<ResolvedValues, MappingResult<object?>> createFunc, IEnumerable<IDependency> dependencyMappings)
        {
            Dependencies = dependencyMappings;
            CreateFunc = createFunc;
        }
        public IEnumerable<IDependency> Dependencies { get; }
        private Func<ResolvedValues, MappingResult<object?>> CreateFunc { get; }

        public MappingResult<object?> Create(ResolvedValues values)
        {
            return CreateFunc(values);
        }
    }

    public interface IMappingResolver
    {
        MappingResult<IMapping> Resolve(object obj, Type targetType);
    }

    public interface IMapping
    {
        IEnumerable<IDependency> Dependencies { get; }
        MappingResult<object?> Create(ResolvedValues values);
    }
}
