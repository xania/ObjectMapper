using System;
using System.Collections.Generic;

namespace Xania.ObjectMapper
{
    public static class ObjectMapperExtensions
    {
        public static MappingResult<T?> Map<T>(this object? obj) => Mapper.Default.Map<T>(obj);

        public static MappingResult<object?> Map(this object? obj, Type targetType) => Mapper.Default.Map(obj, targetType);

        public static T? MapTo<T>(this object? obj)
        {
            return (T?)MapTo(obj, typeof(T));
        }

        public static T? MapTo<T>(this Mapper mapper, object? value)
        {
            return (T?)MapTo(mapper, value, typeof(T));
        }

        public static object? MapTo(this object? obj, Type targetType)
        {
            return MapTo(Mapper.Default, obj, targetType);
        }

        public static object? MapTo(this Mapper mapper, object? value, Type targetType)
        {
            var result = mapper.Map(value, targetType);
            if (result.Status == MappingResultStatus.Success)
                return result.Value;
            throw result.Error ?? new MappingException(value?.GetType(), targetType, "No matching mapping was found.");
        }

        public static IMap<string, TValue> ToMap<TElement, TValue>(this IEnumerable<TElement> elements, Func<TElement, string> keySelector, Func<TElement, IOption<TValue>> valueSelector)
        {
            var map = new Map<TValue>();
            foreach (var e in elements)
            {
                var v = valueSelector(e);
                var k = keySelector(e);
                map.Add(k, v);
            }
            return map;

        }
    }
}
