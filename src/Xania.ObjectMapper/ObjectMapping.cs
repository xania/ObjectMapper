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
            var propertyMappings =
                from sourceKvp in keyValuePairs
                from PropertyDescriptor targetProp in TypeDescriptor.GetProperties(targetType)
                let excludes = ctor.GetParameters().ToLookup(e => e.Name, StringComparer.InvariantCultureIgnoreCase)
                where targetProp.Name.Equals(sourceKvp.Key, StringComparison.InvariantCultureIgnoreCase)
                    && !excludes.Contains(targetProp.Name)
                select new PropertyDependency(sourceKvp.Value, targetProp);

            var parameterMappings =
                from sourceKvp in keyValuePairs
                from targetPar in ctor.GetParameters()
                where targetPar.Name.Equals(sourceKvp.Key, StringComparison.InvariantCultureIgnoreCase)
                select new Dependency(targetPar.Name, sourceKvp.Value, targetPar.ParameterType);

            Dependencies = propertyMappings.Cast<IDependency>().Concat(parameterMappings).ToList().AsReadOnly();
        }

        private ConstructorInfo Ctor { get; }
        public IEnumerable<IDependency> Dependencies { get; }

        public MappingResult<object?> Create(ResolvedValues values)
        {
            var parameters = values.GetArguments(Ctor.GetParameters().Select(parameter => parameter.Name));
            if (parameters == null)
                return MappingResult<object?>.NoMatch();

            var instance = Ctor.Invoke(parameters);
            foreach (var p in Dependencies.OfType<PropertyDependency>())
            {
                if (values.TryGetValue(p.Name, out var value))
                    p.SetValue(instance, value);
            }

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
