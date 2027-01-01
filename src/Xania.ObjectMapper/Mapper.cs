using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Xania.ObjectMapper
{
    public sealed class Mapper
    {
        private static readonly IReadOnlyList<Func<object, Type, MappingResult<IMapping>>> _builtInResolvers =
            Array.AsReadOnly(new Func<object, Type, MappingResult<IMapping>>[]
            {
                new PrimitiveMappingResolver().Resolve,
                new DictionaryMappingResolver().Resolve,
                new EnumerableMappingResolver().Resolve,
                new ObjectMappingResolver().Resolve
            });

        private readonly IReadOnlyList<Func<object, Type, MappingResult<IMapping>>> _resolvers;

        public Mapper(params IMappingResolver[] resolvers)
            : this(AsDelegates(resolvers))
        {
        }

        private Mapper(IEnumerable<Func<object, Type, MappingResult<IMapping>>> resolvers, Mapper? parent = null)
        {
            _resolvers = Array.AsReadOnly(resolvers.Concat(parent?._resolvers ?? _builtInResolvers).ToArray());
        }

        private static IEnumerable<Func<object, Type, MappingResult<IMapping>>> AsDelegates(IMappingResolver[] resolvers)
            => resolvers.Select<IMappingResolver, Func<object, Type, MappingResult<IMapping>>>(resolver => resolver.Resolve);

        public static Mapper FromResolvers(params Func<object, Type, MappingResult<IMapping>>[] resolvers)
            => new Mapper(resolvers);

        public Mapper CreateScope(params IMappingResolver[] resolvers)
            => new Mapper(AsDelegates(resolvers), this);

        public static Mapper Default { get; } = new Mapper();

        private sealed class MappingKey
        {
            public MappingKey(object? source, Type targetType, int startIndex = 0)
            {
                Source = source;
                TargetType = targetType;
                StartIndex = startIndex;
            }

            public object? Source { get; }
            public Type TargetType { get; }
            // Continuations have their own cache and cycle identity within the operation.
            public int StartIndex { get; }

            public override bool Equals(object? obj) =>
                obj is MappingKey other && ReferenceEquals(Source, other.Source) && TargetType == other.TargetType
                && StartIndex == other.StartIndex;

            public override int GetHashCode() =>
                (Source == null ? 0 : RuntimeHelpers.GetHashCode(Source)) ^ TargetType.GetHashCode() ^ StartIndex;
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

        private class DependencyMapResult : MapResult
        {
            public IMapping Mapping { get; }
            public int ResolverIndex { get; }

            public DependencyMapResult(MappingKey key, IMapping mapping, int resolverIndex) : base(key)
            {
                Mapping = mapping;
                ResolverIndex = resolverIndex;
            }

            public MappingKey GetDependencyKey(IDependency dependency)
            {
                var source = dependency.Value;
                var targetType = dependency.TargetType;
                if (dependency is not Dependency { IsNextMatch: true })
                    return new MappingKey(source, targetType);

                if (!ReferenceEquals(source, Key.Source) || targetType != Key.TargetType)
                    throw new MappingException(Key.Source?.GetType(), Key.TargetType,
                        "A next-match dependency must use the current source instance and target type.");

                return new MappingKey(source, targetType, ResolverIndex + 1);
            }
        }

        private class ResolvedMapResult : MapResult
        {
            public IMapping Mapping { get; }
            public IReadOnlyList<(IDependency Declaration, MappingKey Key)> Dependencies { get; }
            public Action<object?>? SetBackReferences { get; set; }

            public ResolvedMapResult(MappingKey key, IMapping mapping,
                IReadOnlyList<(IDependency Declaration, MappingKey Key)> dependencies) : base(key)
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
                var result = obj == null ? MappingResult<object?>.Success(null) : Resolve(obj, targetType);
                if (result.Status == MappingResultStatus.NoMatch)
                    return MappingResult<T?>.NoMatch();

                if (result.Error is { } error)
                    return MappingResult<T?>.Failure(error);

                var value = result.Value;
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

        private MappingResult<object?> Resolve(object obj, Type targetType)
        {
            var cache = new Dictionary<MappingKey, object?>();

            var stack = new Stack<MapResult>();
            var rootMap = new RootMapResult(new MappingKey(obj, targetType));
            stack.Push(rootMap);

            while (stack.Count > 0)
            {
                var curr = stack.Pop();
                // Queued siblings are not active ancestors and must not suppress this mapping.
                if (cache.ContainsKey(curr.Key) || stack.OfType<ResolvedMapResult>().Any(e => Equals(e.Key, curr.Key)))
                    continue;

                if (curr is RootMapResult root)
                {
                    if (root.Key.Source != null)
                    {
                        var mapping = FindMapping(root.Key.Source, root.Key.TargetType, root.Key.StartIndex);
                        if (mapping.Error is { } error)
                            return MappingResult<object?>.Failure(error);
                        if (mapping.Status == MappingResultStatus.Success)
                            stack.Push(new DependencyMapResult(root.Key, mapping.Value.Mapping, mapping.Value.Index));
                    }
                }
                else if (curr is DependencyMapResult dependencyMap)
                {
                    var dependencies = dependencyMap.Mapping.Dependencies
                        .Select(dep => (Declaration: dep, Key: dependencyMap.GetDependencyKey(dep)))
                        .ToArray();
                    stack.Push(new ResolvedMapResult(dependencyMap.Key, dependencyMap.Mapping, dependencies));
                    foreach (var dependency in dependencies)
                    {
                        // A writable back-reference must wait until its ancestor has been created.
                        if (dependencyMap.Mapping is ObjectMapping && dependency.Declaration is PropertyDependency property
                            && dependency.Key.Source != null && !property.Property.IsReadOnly)
                        {
                            var ancestor = stack.OfType<ResolvedMapResult>().FirstOrDefault(pending =>
                                pending.Key.Equals(dependency.Key));
                            if (ancestor != null)
                            {
                                ancestor.SetBackReferences += target =>
                                {
                                    if (cache.TryGetValue(dependencyMap.Key, out var owner))
                                        property.SetValue(owner, target);
                                };
                                continue;
                            }
                        }

                        stack.Push(new RootMapResult(dependency.Key));
                    }
                }
                else if (curr is ResolvedMapResult resolved)
                {
                    var values = new Dictionary<string, (IDependency Declaration, object? Value)>(StringComparer.InvariantCultureIgnoreCase);
                    foreach (var dependency in resolved.Dependencies)
                    {
                        if (cache.TryGetValue(dependency.Key, out var value))
                            values.Add(dependency.Declaration.Name, (dependency.Declaration, value));
                    }

                    var instance = resolved.Mapping.Create(new ResolvedValues(values));
                    if (instance.Error is { } error)
                        return MappingResult<object?>.Failure(error);
                    if (instance.Status == MappingResultStatus.Success)
                    {
                        cache.Add(curr.Key, instance.Value);
                        resolved.SetBackReferences?.Invoke(instance.Value);
                    }
                }
                else
                    throw new NotImplementedException($"Type pattern: {curr.GetType()}");
            }

            return cache.TryGetValue(rootMap.Key, out var mapped)
                ? MappingResult<object?>.Success(mapped)
                : MappingResult<object?>.NoMatch();
        }

        private MappingResult<(IMapping Mapping, int Index)> FindMapping(object source, Type targetType, int startIndex)
        {
            for (var index = startIndex; index < _resolvers.Count; index++)
            {
                var mapping = _resolvers[index](source, targetType);
                if (mapping.Error is { } error)
                    return MappingResult<(IMapping, int)>.Failure(error);
                if (mapping.Status == MappingResultStatus.Success)
                    return MappingResult<(IMapping, int)>.Success((mapping.Value, index));
            }

            return MappingResult<(IMapping, int)>.NoMatch();
        }
    }

    internal sealed class ObjectMappingResolver : IMappingResolver
    {
        public MappingResult<IMapping> Resolve(object obj, Type targetType)
        {
            if (obj is IEnumerable<KeyValuePair<string, object?>> pairs)
                return CreateObjectMapping(pairs, targetType);

            return CreateObjectMapping(
                from PropertyDescriptor sourceProp in TypeDescriptor.GetProperties(obj)
                select new KeyValuePair<string, object?>(sourceProp.Name, sourceProp.GetValue(obj)),
                targetType
            );
        }

        private MappingResult<IMapping> CreateObjectMapping(IEnumerable<KeyValuePair<string, object?>> pairs, Type targetType)
        {
            var ctor =
                targetType
                    .GetConstructors()
                    .OrderBy(e => e.GetParameters().Length)
                    .FirstOrDefault();

            if (ctor == null)
                return MappingResult<IMapping>.NoMatch();

            return MappingResult<IMapping>.Success(new ObjectMapping(pairs, targetType, ctor));
        }
    }

    internal sealed class PrimitiveMappingResolver : IMappingResolver
    {
        private static TerminalMapping Term(object? obj)
        {
            return new TerminalMapping(obj);
        }

        public MappingResult<IMapping> Resolve(object obj, Type targetType)
        {
            if (targetType == typeof(float))
                return MappingResult<IMapping>.Success(Term(Convert.ToSingle(obj)));

            if (targetType == typeof(decimal))
                return MappingResult<IMapping>.Success(Term(Convert.ToDecimal(obj)));

            if (targetType == typeof(string))
                return MappingResult<IMapping>.Success(Term(Convert.ToString(obj)));

            if (targetType == typeof(bool))
                return MappingResult<IMapping>.Success(Term(Convert.ToBoolean(obj)));

            if (targetType == typeof(byte))
                return MappingResult<IMapping>.Success(Term(Convert.ToByte(obj)));

            if (targetType == typeof(char))
                return MappingResult<IMapping>.Success(Term(Convert.ToChar(obj)));

            if (targetType == typeof(double))
                return MappingResult<IMapping>.Success(Term(Convert.ToDouble(obj)));

            if (targetType == typeof(Int16))
                return MappingResult<IMapping>.Success(Term(Convert.ToInt16(obj)));

            if (targetType == typeof(Int32))
                return MappingResult<IMapping>.Success(Term(Convert.ToInt32(obj)));

            if (targetType == typeof(Int64))
                return MappingResult<IMapping>.Success(Term(Convert.ToInt64(obj)));

            if (targetType == typeof(SByte))
                return MappingResult<IMapping>.Success(Term(Convert.ToSByte(obj)));

            var converter = TypeDescriptor.GetConverter(targetType);
            if (converter.CanConvertFrom(obj.GetType()))
                return MappingResult<IMapping>.Success(Term(converter.ConvertFrom(obj)));

            if (targetType.IsGenericType && targetType.GetGenericTypeDefinition() == typeof(Nullable<>))
                return MappingResult<IMapping>.Success(new NullableMapping(obj, Nullable.GetUnderlyingType(targetType)));

            return MappingResult<IMapping>.NoMatch();
        }
    }

    internal sealed class NullableMapping : IMapping
    {
        public NullableMapping(object value, Type underlyingType)
        {
            Dependencies = Array.AsReadOnly(new[]
                {new Dependency("obj", value, underlyingType)});
        }

        public IEnumerable<IDependency> Dependencies { get; }

        public MappingResult<object?> Create(ResolvedValues values)
        {
            return values.TryGetValue("obj", out var value) ? MappingResult<object?>.Success(value) : MappingResult<object?>.NoMatch();
        }
    }

    internal sealed class EnumerableMappingResolver : IMappingResolver
    {
        public MappingResult<IMapping> Resolve(object obj, Type targetType)
        {
            var items = obj is IEnumerable enumerable ? enumerable : new[] { obj };
            if (targetType.IsArray)
            {
                var elementType = targetType.GetElementType();
                return MappingResult<IMapping>.Success(new EnumerableMapping(items, elementType));
            }

            if (targetType.IsGenericType && targetType.GetGenericTypeDefinition() == typeof(List<>))
                return MappingResult<IMapping>.Success(CreateListMapping(items, targetType));

            var enumerableType = GetInterfaces(targetType).Where(IsEnumerableType).FirstOrDefault();
            if (enumerableType != null)
            {
                var elementType = enumerableType.GenericTypeArguments[0];
                return MappingResult<IMapping>.Success(new EnumerableMapping(items, elementType));
            }

            return MappingResult<IMapping>.NoMatch();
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

    internal sealed class EnumerableMapping : IMapping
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

        public MappingResult<object?> Create(ResolvedValues values)
        {
            var content = values.GetArguments(Dependencies.Select(dependency => dependency.Name));
            if (content == null)
                return MappingResult<object?>.NoMatch();

            var arr = Array.CreateInstance(_elementType, content.Length);
            Array.Copy(content, arr, content.Length);
            return MappingResult<object?>.Success(arr);
        }
    }

}
