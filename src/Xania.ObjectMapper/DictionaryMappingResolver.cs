using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Xania.ObjectMapper
{
    internal sealed class DictionaryMappingResolver : IMappingResolver
    {
        public MappingResult<IMapping> Resolve(object source, Type targetType)
        {
            if (!(source is IDictionary dictionary) || !targetType.IsGenericType
                || targetType.GetGenericTypeDefinition() != typeof(Dictionary<,>))
                return MappingResult<IMapping>.NoMatch();

            var types = targetType.GetGenericArguments();
            var entries = GetEntryDependencies(dictionary, types[0], types[1]).ToList().AsReadOnly();
            var dependencies = entries.Select(entry => entry.Key)
                .Concat(entries.Select(entry => entry.Value).OfType<Dependency>());

            return MappingResult<IMapping>.Success(Mapping.Custom(dependencies, values => CreateDictionary(targetType, entries, values)));
        }

        private static IEnumerable<(Dependency Key, Dependency? Value)> GetEntryDependencies(
            IDictionary source, Type keyType, Type valueType)
        {
            var index = 0;
            foreach (DictionaryEntry entry in source)
            {
                var name = (index++).ToString(CultureInfo.InvariantCulture);
                yield return (new Dependency(name + ".key", entry.Key, keyType),
                    entry.Value == null ? null : new Dependency(name + ".value", entry.Value, valueType));
            }
        }

        private static IDictionary CreateDictionary(Type targetType,
            IReadOnlyList<(Dependency Key, Dependency? Value)> entries, ResolvedValues values)
        {
            var dictionary = (IDictionary)Activator.CreateInstance(targetType)!;
            foreach (var (key, value) in entries)
                dictionary.Add(values[key.Name]!, value == null ? null : values[value.Name]);

            return dictionary;
        }
    }
}
