using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Xania.ObjectMapper
{
    public class Mapper
    {
        private static readonly IReadOnlyList<Func<object, Type, IOption<IMapping>>> _builtInResolvers =
            Array.AsReadOnly(new Func<object, Type, IOption<IMapping>>[]
            {
                new PrimitiveMappingResolver().Resolve,
                new DictionaryMappingResolver().Resolve,
                new EnumerableMappingResolver().Resolve,
                new ObjectMappingResolver().Resolve
            });

        private readonly IReadOnlyList<Func<object, Type, IOption<IMapping>>> _resolvers;

        public Mapper(params IMappingResolver[] resolvers)
            : this(resolvers.Select<IMappingResolver, Func<object, Type, IOption<IMapping>>>(resolver => resolver.Resolve))
        {
        }

        private Mapper(IEnumerable<Func<object, Type, IOption<IMapping>>> resolvers)
        {
            _resolvers = Array.AsReadOnly(resolvers.Concat(_builtInResolvers).ToArray());
        }

        public static Mapper FromResolvers(params Func<object, Type, IOption<IMapping>>[] resolvers)
            => new Mapper(resolvers);

        public static Mapper Default { get; } = new Mapper();

        public T MapStringTo<T>(string str)
        {
            var obj = Convert.ChangeType(str, typeof(T));
            return (T)obj;
        }

        private sealed class MappingKey
        {
            public MappingKey(object? source, Type targetType)
            {
                Source = source;
                TargetType = targetType;
            }

            public object? Source { get; }
            public Type TargetType { get; }

            public override bool Equals(object? obj) =>
                obj is MappingKey other && ReferenceEquals(Source, other.Source) && TargetType == other.TargetType;

            public override int GetHashCode() =>
                (Source == null ? 0 : RuntimeHelpers.GetHashCode(Source)) ^ TargetType.GetHashCode();
        }

        abstract class MapResult
        {
            protected MapResult(MappingKey key)
            {
                Key = key;
            }

            public MappingKey Key { get; }
        }

        private class RootMapResult : MapResult
        {
            public RootMapResult(MappingKey key) : base(key)
            {
            }
        }

        public class DepMapResult
        {
            public DepMapResult()
            {

            }
        }

        private class DependencyMapResult : MapResult
        {
            public IMapping Mapping { get; }

            public DependencyMapResult(MappingKey key, IMapping mapping) : base(key)
            {
                Mapping = mapping;
            }
        }

        private class ResolvedMapResult : MapResult
        {
            public IMapping Mapping { get; }
            public IReadOnlyList<(string Name, MappingKey Key, PropertyDependency? Property)> Dependencies { get; }
            public Action<object?>? SetBackReferences { get; set; }

            public ResolvedMapResult(MappingKey key, IMapping mapping,
                IReadOnlyList<(string Name, MappingKey Key, PropertyDependency? Property)> dependencies) : base(key)
            {
                Mapping = mapping;
                Dependencies = dependencies;
            }
        }

        public MappingResult<T?> Map<T>(object? obj) => MapCore<T>(obj, typeof(T));

        public MappingResult<object?> Map(object? obj, Type targetType) => MapCore<object>(obj, targetType);

        private MappingResult<T?> MapCore<T>(object? obj, Type targetType)
        {
            if (targetType == null)
                throw new ArgumentNullException(nameof(targetType));

            try
            {
                var option = obj == null ? Option<object?>.Some(null) : Resolve(obj, targetType);
                if (!option.IsSome)
                    return MappingResult<T?>.NoMatch();

                var value = option.Value;
                if (value == null)
                {
                    if (targetType.IsValueType && Nullable.GetUnderlyingType(targetType) == null)
                        return MappingResult<T?>.Failure(new MappingException(obj?.GetType(), targetType, "The target cannot accept null."));
                }
                else if (!targetType.IsInstanceOfType(value))
                    throw new InvalidCastException($"The mapping returned {value.GetType()} instead of {targetType}.");

                return MappingResult<T?>.Success((T?)value);
            }
            catch (MappingException error)
            {
                return MappingResult<T?>.Failure(error);
            }
            catch (Exception error)
            {
                return MappingResult<T?>.Failure(new MappingException(obj?.GetType(), targetType, error.Message, error));
            }
        }

        private IOption<object?> Resolve(object obj, Type targetType)
        {
            var cache = new Map<MappingKey, object?>();

            var stack = new Stack<MapResult>();
            var rootMap = new RootMapResult(new MappingKey(obj, targetType));
            stack.Push(rootMap);

            while (stack.Count > 0)
            {
                var curr = stack.Pop();
                if (cache[curr.Key].IsSome || stack.Any(e => Equals(e.Key, curr.Key)))
                    continue;

                if (curr is RootMapResult root)
                {
                    if (root.Key.Source != null)
                    {
                        var mapping = FindMapping(root.Key.Source, root.Key.TargetType);
                        if (mapping.IsSome)
                            stack.Push(new DependencyMapResult(root.Key, mapping.Value!));
                    }
                }
                else if (curr is DependencyMapResult dependencyMap)
                {
                    var dependencies = dependencyMap.Mapping.Dependencies
                        .Select(dep => (dep.Name, Key: new MappingKey(dep.Value, dep.TargetType),
                            Property: dep as PropertyDependency))
                        .ToArray();
                    stack.Push(new ResolvedMapResult(dependencyMap.Key, dependencyMap.Mapping, dependencies));
                    foreach (var dependency in dependencies)
                    {
                        // A writable back-reference must wait until its ancestor has been created.
                        if (dependencyMap.Mapping is ObjectMapping && dependency.Property is { } property
                            && dependency.Key.Source != null && !property.Property.IsReadOnly)
                        {
                            var ancestor = stack.OfType<ResolvedMapResult>().FirstOrDefault(pending =>
                                pending.Key.Equals(dependency.Key));
                            if (ancestor != null)
                            {
                                ancestor.SetBackReferences += target =>
                                {
                                    var owner = cache[dependencyMap.Key];
                                    if (owner.IsSome)
                                        property.SetValue(owner.Value, target);
                                };
                                continue;
                            }
                        }

                        stack.Push(new RootMapResult(dependency.Key));
                    }
                }
                else if (curr is ResolvedMapResult resolved)
                {
                    var deps = resolved.Dependencies.Select(dep => Pair.Create(dep.Name, cache[dep.Key]));

                    var instance = resolved.Mapping.Create(new Values(deps));
                    if (instance.IsSome)
                    {
                        cache.Add(curr.Key, instance.Value);
                        resolved.SetBackReferences?.Invoke(instance.Value);
                    }
                }
                else
                    throw new NotImplementedException($"Type pattern: {curr.GetType()}");
            }

            return cache[rootMap.Key];
        }

        private IOption<IMapping> FindMapping(object source, Type targetType)
        {
            foreach (var resolver in _resolvers)
            {
                var mapping = resolver(source, targetType);
                if (mapping.IsSome)
                    return mapping;
            }

            return Option<IMapping>.None();
        }
    }

    public class ObjectMappingResolver : IMappingResolver
    {
        public IOption<IMapping> Resolve(object obj, Type targetType)
        {
            if (obj is IEnumerable<KeyValuePair<string, object?>> pairs)
                return CreateObjectMapping(pairs, targetType);

            return CreateObjectMapping(
                from PropertyDescriptor sourceProp in TypeDescriptor.GetProperties(obj)
                select new KeyValuePair<string, object?>(sourceProp.Name, sourceProp.GetValue(obj)),
                targetType
            );
        }

        private IOption<ObjectMapping> CreateObjectMapping(IEnumerable<KeyValuePair<string, object?>> pairs, Type targetType)
        {
            var ctor =
                targetType
                    .GetConstructors()
                    .OrderBy(e => e.GetParameters().Length)
                    .FirstOrDefault();

            if (ctor == null)
                return Option<ObjectMapping>.None();

            return new ObjectMapping(pairs, targetType, ctor).Some();
        }
    }

    public class PrimitiveMappingResolver : IMappingResolver
    {
        private static TerminalMapping Term(object? obj)
        {
            return new TerminalMapping(obj);
        }

        public IOption<IMapping> Resolve(object obj, Type targetType)
        {
            if (targetType == typeof(float))
                return Term(Convert.ToSingle(obj)).Some();

            if (targetType == typeof(decimal))
                return Term(Convert.ToDecimal(obj)).Some();

            if (targetType == typeof(string))
                return Term(Convert.ToString(obj)).Some();

            if (targetType == typeof(bool))
                return Term(Convert.ToBoolean(obj)).Some();

            if (targetType == typeof(byte))
                return Term(Convert.ToByte(obj)).Some();

            if (targetType == typeof(char))
                return Term(Convert.ToChar(obj)).Some();

            if (targetType == typeof(double))
                return Term(Convert.ToDouble(obj)).Some();

            if (targetType == typeof(Int16))
                return Term(Convert.ToInt16(obj)).Some();

            if (targetType == typeof(Int32))
                return Term(Convert.ToInt32(obj)).Some();

            if (targetType == typeof(Int64))
                return Term(Convert.ToInt64(obj)).Some();

            if (targetType == typeof(SByte))
                return Term(Convert.ToSByte(obj)).Some();

            var converter = TypeDescriptor.GetConverter(targetType);
            if (converter.CanConvertFrom(obj.GetType()))
                return Term(converter.ConvertFrom(obj)).Some();

            if (targetType.IsGenericType && targetType.GetGenericTypeDefinition() == typeof(Nullable<>))
                return new NullableMapping(obj, Nullable.GetUnderlyingType(targetType)).Some();

            return Option<IMapping>.None();
        }
    }

    public class NullableMapping : IMapping
    {
        public NullableMapping(object value, Type underlyingType)
        {
            Dependencies = new[]
                {new GenericDependency {Name = "obj", Value = value, TargetType = underlyingType}};
        }

        public IEnumerable<IDependency> Dependencies { get; }

        public IOption<object?> Create(IMap<string, object?> values)
        {
            return values["obj"];
        }
    }

    public class EnumerableMappingResolver : IMappingResolver
    {
        public IOption<IMapping> Resolve(object obj, Type targetType)
        {
            var items = obj is IEnumerable enumerable ? enumerable : new[] { obj };
            if (targetType.IsArray)
            {
                var elementType = targetType.GetElementType();
                return new ArrayMapping(items, elementType).Some();
            }

            if (targetType.IsGenericType && targetType.GetGenericTypeDefinition() == typeof(List<>))
                return CreateListMapping(items, targetType).Some();

            var enumerableType = GetInterfaces(targetType).Where(IsEnumerableType).FirstOrDefault();
            if (enumerableType != null)
            {
                var elementType = enumerableType.GenericTypeArguments[0];
                return new EnumerableMapping(items, elementType).Some();
            }

            return Option<IMapping>.None();
        }

        private static IMapping CreateListMapping(IEnumerable items, Type targetType)
        {
            var elementType = targetType.GetGenericArguments()[0];
            var elements = items.Cast<object?>()
                .Select((item, index) => item == null ? null : new Dependency(
                    index.ToString(System.Globalization.CultureInfo.InvariantCulture), item, elementType))
                .ToList().AsReadOnly();

            return Mapping.Custom(elements.OfType<Dependency>(), values =>
            {
                var list = (IList)Activator.CreateInstance(targetType)!;
                foreach (var element in elements)
                    list.Add(element == null ? null : values[element.Name]);

                return list;
            });
        }

        private IEnumerable<Type> GetInterfaces(Type targetType)
        {
            if (targetType.IsInterface)
                yield return targetType;

            foreach (var type in targetType.GetInterfaces())
                yield return type;
        }

        private bool IsEnumerableType(Type type)
        {
            return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>);
        }
    }

    public class EnumerableMapping : IMapping
    {
        private readonly Type _elementType;

        public EnumerableMapping(IEnumerable obj, Type elementType)
        {
            _elementType = elementType;
            Dependencies = obj.OfType<object>()
                .Select((item, index) => new Dependency(index.ToString(System.Globalization.CultureInfo.InvariantCulture), item, elementType))
                .ToList().AsReadOnly();
        }

        public IEnumerable<IDependency> Dependencies { get; }

        public IOption<object?> Create(IMap<string, object?> values)
        {
            var options = Dependencies.Select(dep => values[dep.Name]).ToArray();

            if (!options.IsSome)
                return Option<object?>.None();

            var content = options.Value!;

            var arr = Array.CreateInstance(_elementType, content.Length);
            Array.Copy(content, arr, content.Length);
            return arr.Some();
        }
    }

    public class ArrayMapping : IMapping
    {
        private readonly Type _elementType;

        public ArrayMapping(IEnumerable obj, Type elementType)
        {
            _elementType = elementType;
            Dependencies = (
                from item in obj.OfType<object>()
                select new GenericDependency
                {
                    Name = Guid.NewGuid().ToString(),
                    Value = item,
                    TargetType = elementType
                }
            ).ToArray();
        }

        public IEnumerable<IDependency> Dependencies { get; }

        public IOption<object?> Create(IMap<string, object?> values)
        {
            var options = Dependencies.Select(dep => values[dep.Name]).ToArray();

            if (!options.IsSome)
                return Option<object?>.None();

            var content = options.Value!;
            var arr = Array.CreateInstance(_elementType, content.Length);
            Array.Copy(content, arr, content.Length);
            return arr.Some();
        }
    }
}
