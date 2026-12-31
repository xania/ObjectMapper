using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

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

        private readonly IReadOnlyList<Func<object, Type, IOption<IMapping>>> _customResolvers;

        public Mapper(params IMappingResolver[] resolvers)
            : this(resolvers.Select<IMappingResolver, Func<object, Type, IOption<IMapping>>>(resolver => resolver.Resolve))
        {
        }

        private Mapper(IEnumerable<Func<object, Type, IOption<IMapping>>> resolvers)
        {
            _customResolvers = Array.AsReadOnly(resolvers.ToArray());
        }

        public static Mapper FromResolvers(params Func<object, Type, IOption<IMapping>>[] resolvers)
            => new Mapper(resolvers);

        public static Mapper Default { get; } = new Mapper();

        public T MapStringTo<T>(string str)
        {
            var obj = Convert.ChangeType(str, typeof(T));
            return (T)obj;
        }

        abstract class MapResult
        {
            protected MapResult(IPair<object?, Type> key)
            {
                Key = key;
            }

            public IPair<object?, Type> Key { get; }
        }

        private class RootMapResult : MapResult
        {
            public object? Obj { get; }
            public Type Type { get; }

            public RootMapResult(object? obj, Type type)
                : base(Pair.Create(obj, type))
            {
                Obj = obj;
                Type = type;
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

            public DependencyMapResult(IPair<object?, Type> key, IMapping mapping) : base(key)
            {
                Mapping = mapping;
            }
        }

        private class ResolvedMapResult : MapResult
        {
            public IMapping Mapping { get; }
            public Action<object?>? SetBackReferences { get; set; }
            public HashSet<IDependency> DeferredDependencies { get; } = new HashSet<IDependency>();

            public ResolvedMapResult(IPair<object?, Type> key, IMapping mapping) : base(key)
            {
                Mapping = mapping;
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
                var option = Resolve(obj, targetType);
                if (!option.IsSome)
                    return MappingResult<T?>.NoMatch();

                return MappingResult<T?>.Success((T?)option.Value);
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

        /// <summary>Converts selected members before applying changes to an existing destination.</summary>
        public MappingResult<T> Populate<T>(object source, T destination) where T : class
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (destination == null)
                throw new ArgumentNullException(nameof(destination));

            var targetType = destination.GetType();
            try
            {
                var configured = FindMapping(source, targetType, _customResolvers);
                if (configured != null && configured is not ObjectMapping)
                    return MappingResult<T>.NoMatch();

                var properties = configured == null
                    ? ObjectMapping.SelectProperties(ObjectMappingResolver.GetSourceValues(source), targetType).ToArray()
                    : configured.Dependencies.OfType<PropertyDependency>().ToArray();
                var update = new GenericMapping(values =>
                {
                    var prepared = ObjectMapping.PrepareProperties(properties, values);
                    var assignments = prepared.Select(p => p.Property.PrepareAssignment(destination, p.Value)).ToArray();
                    foreach (var assignment in assignments)
                        assignment();

                    return Option<object?>.Some(destination);
                }, properties);

                Resolve(source, targetType, update);
                return MappingResult<T>.Success(destination);
            }
            catch (MappingException error)
            {
                return MappingResult<T>.Failure(error);
            }
            catch (Exception error)
            {
                return MappingResult<T>.Failure(new MappingException(source.GetType(), targetType, error.Message, error));
            }
        }

        internal static bool AcceptsNull(Type type) => !type.IsValueType || Nullable.GetUnderlyingType(type) != null;

        private static void ValidateValue(object? value, Type targetType)
        {
            if (value == null && !AcceptsNull(targetType))
                throw new InvalidCastException("The target cannot accept null.");
            if (value != null && !targetType.IsInstanceOfType(value))
                throw new InvalidCastException($"The mapping returned {value.GetType()} instead of {targetType}.");
        }

        private static string DependencyPath(string path, IMapping mapping, IDependency dependency)
        {
            if (mapping is NullableMapping)
                return path;

            var name = dependency is PropertyDependency property ? property.SourceName ?? property.Name : dependency.Name;
            return path.Length == 0 || name.StartsWith("[", StringComparison.Ordinal)
                ? path + name
                : path + "." + name;
        }

        private IOption<object?> Resolve(object? obj, Type targetType, IMapping? rootMapping = null)
        {
            var cache = new Map<IPair<object?, Type>, object?>();

            var stack = new Stack<(MapResult Frame, string Path)>();
            var rootMap = new RootMapResult(obj, targetType);
            stack.Push((rootMap, ""));

            while (stack.Count > 0)
            {
                var (curr, path) = stack.Pop();
                // Queued siblings are not active ancestors and must not suppress this mapping.
                if (cache[curr.Key].IsSome || stack.Any(e => e.Frame is ResolvedMapResult && Equals(e.Frame.Key, curr.Key)))
                    continue;

                try
                {
                    if (curr is RootMapResult root)
                    {
                        if (root.Obj == null)
                        {
                            ValidateValue(null, root.Type);
                            cache.Add(root.Key, Option<object?>.Some(null));
                        }
                        else
                        {
                            var mapping = (ReferenceEquals(root, rootMap) ? rootMapping : null)
                                ?? FindMapping(root.Obj, root.Type, _customResolvers)
                                ?? FindMapping(root.Obj, root.Type, _builtInResolvers);
                            if (mapping != null)
                                stack.Push((new DependencyMapResult(root.Key, mapping), path));
                        }
                    }
                    else if (curr is DependencyMapResult dependencyMap)
                    {
                        var pending = new ResolvedMapResult(dependencyMap.Key, dependencyMap.Mapping);
                        stack.Push((pending, path));
                        foreach (var dependency in dependencyMap.Mapping.Dependencies)
                        {
                            // A writable back-reference must wait until its ancestor has been created.
                            if ((dependencyMap.Mapping is ObjectMapping || ReferenceEquals(dependencyMap.Mapping, rootMapping))
                                && dependency is PropertyDependency property
                                && property.Value != null && !property.Property.IsReadOnly)
                            {
                                var ancestor = stack.Select(e => e.Frame).OfType<ResolvedMapResult>().FirstOrDefault(frame =>
                                    ReferenceEquals(frame.Key.Item1, property.Value) && frame.Key.Item2 == property.TargetType);
                                if (ancestor != null)
                                {
                                    pending.DeferredDependencies.Add(dependency);
                                    ancestor.SetBackReferences += target =>
                                    {
                                        var owner = cache[dependencyMap.Key];
                                        if (owner.IsSome)
                                            property.SetValue(owner.Value, target);
                                    };
                                    continue;
                                }
                            }

                            var rootMapResult = new RootMapResult(dependency.Value, dependency.TargetType);
                            stack.Push((rootMapResult, DependencyPath(path, dependencyMap.Mapping, dependency)));
                        }
                    }
                    else if (curr is ResolvedMapResult resolved)
                    {
                        var values = ResolveValues(resolved, cache, path, rootMapping);
                        var instance = resolved.Mapping.Create(values);
                        if (instance.IsSome)
                        {
                            ValidateValue(instance.Value, curr.Key.Item2);
                            cache.Add(curr.Key, instance.Value);
                            resolved.SetBackReferences?.Invoke(instance.Value);
                        }
                    }
                    else
                        throw new NotImplementedException($"Type pattern: {curr.GetType()}");
                }
                catch (MappingException error) when (path.Length != 0 && error.Path.Length == 0)
                {
                    throw new MappingException(error.SourceType, error.TargetType, error.Reason, error.InnerException, path);
                }
                catch (Exception error) when (error is not MappingException)
                {
                    throw new MappingException(curr.Key.Item1?.GetType(), curr.Key.Item2, error.Message, error, path);
                }
            }

            return cache[rootMap.Key];
        }

        private static Values ResolveValues(ResolvedMapResult resolved,
            IMap<IPair<object?, Type>, object?> cache, string path, IMapping? rootMapping)
        {
            var requiresValue = resolved.Mapping is ObjectMapping or ArrayMapping or EnumerableMapping
                || ReferenceEquals(resolved.Mapping, rootMapping);
            var values = new List<IPair<string, IOption<object?>>>();
            foreach (var dependency in resolved.Mapping.Dependencies)
            {
                var value = cache[Pair.Create(dependency.Value, dependency.TargetType)];
                if (!value.IsSome && requiresValue && !resolved.DeferredDependencies.Contains(dependency))
                {
                    throw new MappingException(dependency.Value?.GetType(), dependency.TargetType,
                        "No matching mapping was found for the selected value.", null,
                        DependencyPath(path, resolved.Mapping, dependency));
                }

                values.Add(Pair.Create(dependency.Name, value));
            }

            return new Values(values);
        }

        private static IMapping? FindMapping(object source, Type targetType,
            IEnumerable<Func<object, Type, IOption<IMapping>>> resolvers)
        {
            foreach (var resolver in resolvers)
            {
                var mapping = resolver(source, targetType);
                if (mapping.IsSome)
                    return mapping.Value;
            }

            return null;
        }
    }

    public class ObjectMappingResolver : IMappingResolver
    {
        public IOption<IMapping> Resolve(object obj, Type targetType)
        {
            return CreateObjectMapping(GetSourceValues(obj), targetType);
        }

        internal static IEnumerable<KeyValuePair<string, object?>> GetSourceValues(object obj)
        {
            return obj is IEnumerable<KeyValuePair<string, object?>> pairs
                ? pairs
                : from PropertyDescriptor sourceProp in TypeDescriptor.GetProperties(obj)
                  select new KeyValuePair<string, object?>(sourceProp.Name, sourceProp.GetValue(obj));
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

            if (Nullable.GetUnderlyingType(targetType) is Type underlyingType)
                return new NullableMapping(obj, underlyingType).Some();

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
                .Select((item, index) => new Dependency($"[{index}]", item, elementType))
                .ToList().AsReadOnly();

            return Mapping.Custom(elements, values =>
            {
                var list = (IList)Activator.CreateInstance(targetType)!;
                foreach (var element in elements)
                    list.Add(values[element.Name]);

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
            Dependencies = obj.Cast<object?>()
                .Select((item, index) => new Dependency($"[{index}]", item, elementType))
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
            for (var index = 0; index < content.Length; index++)
                arr.SetValue(content[index], index);
            return arr.Some();
        }
    }

    public class ArrayMapping : IMapping
    {
        private readonly Type _elementType;

        public ArrayMapping(IEnumerable obj, Type elementType)
        {
            _elementType = elementType;
            Dependencies = obj.Cast<object?>().Select((item, index) => new GenericDependency
            {
                Name = $"[{index}]",
                Value = item,
                TargetType = elementType
            }).ToArray();
        }

        public IEnumerable<IDependency> Dependencies { get; }

        public IOption<object?> Create(IMap<string, object?> values)
        {
            var options = Dependencies.Select(dep => values[dep.Name]).ToArray();

            if (!options.IsSome)
                return Option<object?>.None();

            var content = options.Value!;
            var arr = Array.CreateInstance(_elementType, content.Length);
            for (var index = 0; index < content.Length; index++)
                arr.SetValue(content[index], index);
            return arr.Some();
        }
    }
}
