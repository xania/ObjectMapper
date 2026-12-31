using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Xania.ObjectMapper
{
    public static class Mapping
    {
        public static IMapping Constant(object? value) => new TerminalMapping(value);

        public static IMapping Object(IEnumerable<KeyValuePair<string, object?>> members, Type targetType)
            => new ObjectMapping(members.ToArray(), targetType);

        public static IMapping Object<T>(IEnumerable<KeyValuePair<string, object?>> members)
            => Object(members, typeof(T));

        /// <summary>Constructs an array of the requested element type in source order.</summary>
        public static IMapping Collection(IEnumerable items, Type elementType)
            => new EnumerableMapping(items, elementType);

        public static IMapping Collection<T>(IEnumerable items) => Collection(items, typeof(T));

        /// <summary>Runs construction only when the engine has resolved every declared dependency.</summary>
        public static IMapping Custom<T>(IEnumerable<Dependency> dependencies, Func<ResolvedValues, T> construct)
        {
            if (construct == null)
                throw new ArgumentNullException(nameof(construct));

            var declarations = dependencies.ToList().AsReadOnly();
            var names = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
            foreach (var dependency in declarations)
            {
                if (!names.Add(dependency.Name))
                    throw new ArgumentException($"Duplicate dependency '{dependency.Name}'.", nameof(dependencies));
            }

            return new GenericMapping(values =>
            {
                if (declarations.Any(dependency => !values.TryGetValue(dependency.Name, out _)))
                    return MappingResult<object?>.NoMatch();

                return MappingResult<object?>.Success(construct(values));
            }, declarations);
        }
    }

    public sealed class ResolvedValues
    {
        private readonly IReadOnlyDictionary<string, (IDependency Declaration, object? Value)> _values;

        internal ResolvedValues(IReadOnlyDictionary<string, (IDependency, object?)> values)
        {
            _values = values;
        }

        public object? this[string name] => _values[name].Value;

        public bool TryGetValue(string name, out object? value)
        {
            var found = _values.TryGetValue(name, out var entry);
            value = entry.Value;
            return found;
        }

        internal object?[]? GetArguments(IEnumerable<string> names)
        {
            var arguments = new List<object?>();
            foreach (var name in names)
            {
                if (!TryGetValue(name, out var value))
                    return null;

                arguments.Add(value);
            }

            return arguments.ToArray();
        }

        public T Get<T>(Dependency<T> dependency)
        {
            var entry = _values[dependency.Name];
            if (entry.Declaration != dependency)
                throw new ArgumentException("The dependency was not declared for this mapping.", nameof(dependency));

            return (T)entry.Value!;
        }
    }
}
