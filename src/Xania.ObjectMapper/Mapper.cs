using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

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

        private readonly IReadOnlyList<Func<object, Type, MappingResult<IMapping>>> _customResolvers;

        public Mapper(params IMappingResolver[] resolvers)
            : this(resolvers.Select<IMappingResolver, Func<object, Type, MappingResult<IMapping>>>(resolver => resolver.Resolve))
        {
        }

        private Mapper(IEnumerable<Func<object, Type, MappingResult<IMapping>>> resolvers)
        {
            _customResolvers = Array.AsReadOnly(resolvers.ToArray());
        }

        public static Mapper FromResolvers(params Func<object, Type, MappingResult<IMapping>>[] resolvers)
            => new Mapper(resolvers);

        public static Mapper Default { get; } = new Mapper();

        abstract class MapResult
        {
            protected MapResult((object? Source, Type TargetType) key)
            {
                Key = key;
            }

            public (object? Source, Type TargetType) Key { get; }
        }

        private class RootMapResult : MapResult
        {
            public object? Obj { get; }
            public Type Type { get; }

            public RootMapResult(object? obj, Type type)
                : base((obj, type))
            {
                Obj = obj;
                Type = type;
            }
        }

        private class DependencyMapResult : MapResult
        {
            public IMapping Mapping { get; }

            public DependencyMapResult((object? Source, Type TargetType) key, IMapping mapping) : base(key)
            {
                Mapping = mapping;
            }
        }

        private class ResolvedMapResult : MapResult
        {
            public IMapping Mapping { get; }
            public Action<object?>? SetBackReferences { get; set; }
            public HashSet<IDependency> DeferredDependencies { get; } = new HashSet<IDependency>();

            public ResolvedMapResult((object? Source, Type TargetType) key, IMapping mapping) : base(key)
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
                var result = Resolve(obj, targetType);
                if (result.Status == MappingResultStatus.NoMatch)
                    return MappingResult<T?>.NoMatch();

                if (result.Error is { } failure)
                    return MappingResult<T?>.Failure(failure);
                return MappingResult<T?>.Success((T?)result.Value);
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
                var selection = FindMapping(source, targetType, _customResolvers);
                if (selection.Error is { } failure)
                    return MappingResult<T>.Failure(failure);
                var configured = selection.Status == MappingResultStatus.Success ? selection.Value : null;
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

                    return MappingResult<object?>.Success(destination);
                }, properties);

                var result = Resolve(source, targetType, update);
                if (result.Error is { } failureResult)
                    return MappingResult<T>.Failure(failureResult);
                if (result.Status == MappingResultStatus.NoMatch)
                    return MappingResult<T>.NoMatch();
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

        private MappingResult<object?> Resolve(object? obj, Type targetType, IMapping? rootMapping = null)
        {
            var cache = new Dictionary<(object? Source, Type TargetType), object?>();

            var stack = new Stack<(MapResult Frame, string Path)>();
            var rootMap = new RootMapResult(obj, targetType);
            stack.Push((rootMap, ""));

            while (stack.Count > 0)
            {
                var (curr, path) = stack.Pop();
                // Queued siblings are not active ancestors and must not suppress this mapping.
                if (cache.ContainsKey(curr.Key) || stack.Any(e => e.Frame is ResolvedMapResult && Equals(e.Frame.Key, curr.Key)))
                    continue;

                try
                {
                    if (curr is RootMapResult root)
                    {
                        if (root.Obj == null)
                        {
                            ValidateValue(null, root.Type);
                            cache.Add(root.Key, null);
                        }
                        else
                        {
                            var selected = ReferenceEquals(root, rootMap) && rootMapping != null
                                ? MappingResult<IMapping>.Success(rootMapping)
                                : FindMapping(root.Obj, root.Type, _customResolvers);
                            if (selected.Status == MappingResultStatus.NoMatch)
                                selected = FindMapping(root.Obj, root.Type, _builtInResolvers);
                            if (selected.Error is { } failure)
                                throw failure;
                            if (selected.Status == MappingResultStatus.Success)
                                stack.Push((new DependencyMapResult(root.Key, selected.Value), path));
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
                                    ReferenceEquals(frame.Key.Source, property.Value) && frame.Key.TargetType == property.TargetType);
                                if (ancestor != null)
                                {
                                    pending.DeferredDependencies.Add(dependency);
                                    ancestor.SetBackReferences += target =>
                                    {
                                        if (cache.TryGetValue(dependencyMap.Key, out var owner))
                                            property.SetValue(owner, target);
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
                        if (instance.Error is { } failure)
                            throw failure;
                        if (instance.Status == MappingResultStatus.Success)
                        {
                            ValidateValue(instance.Value, curr.Key.TargetType);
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
                    throw new MappingException(curr.Key.Source?.GetType(), curr.Key.TargetType, error.Message, error, path);
                }
            }

            return cache.TryGetValue(rootMap.Key, out var mapped)
                ? MappingResult<object?>.Success(mapped) : MappingResult<object?>.NoMatch();
        }

        private static ResolvedValues ResolveValues(ResolvedMapResult resolved,
            Dictionary<(object? Source, Type TargetType), object?> cache, string path, IMapping? rootMapping)
        {
            var requiresValue = resolved.Mapping is ObjectMapping or EnumerableMapping
                || ReferenceEquals(resolved.Mapping, rootMapping);
            var values = new Dictionary<string, (IDependency Declaration, object? Value)>(StringComparer.InvariantCultureIgnoreCase);
            foreach (var dependency in resolved.Mapping.Dependencies)
            {
                var found = cache.TryGetValue((dependency.Value, dependency.TargetType), out var value);
                if (!found && requiresValue && !resolved.DeferredDependencies.Contains(dependency))
                {
                    throw new MappingException(dependency.Value?.GetType(), dependency.TargetType,
                        "No matching mapping was found for the selected value.", null,
                        DependencyPath(path, resolved.Mapping, dependency));
                }

                if (found)
                    values.Add(dependency.Name, (dependency, value));
            }

            return new ResolvedValues(values);
        }

        private static MappingResult<IMapping> FindMapping(object source, Type targetType,
            IEnumerable<Func<object, Type, MappingResult<IMapping>>> resolvers)
        {
            foreach (var resolver in resolvers)
            {
                var mapping = resolver(source, targetType);
                if (mapping.Status != MappingResultStatus.NoMatch)
                    return mapping;
            }

            return MappingResult<IMapping>.NoMatch();
        }
    }

    internal sealed class ObjectMappingResolver : IMappingResolver
    {
        public MappingResult<IMapping> Resolve(object obj, Type targetType)
        {
            return CreateObjectMapping(GetSourceValues(obj), targetType);
        }

        internal static IEnumerable<KeyValuePair<string, object?>> GetSourceValues(object obj)
        {
            return obj is IEnumerable<KeyValuePair<string, object?>> pairs ? pairs :
                from PropertyDescriptor sourceProp in TypeDescriptor.GetProperties(obj)
                select new KeyValuePair<string, object?>(sourceProp.Name, sourceProp.GetValue(obj));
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

            if (Nullable.GetUnderlyingType(targetType) is Type underlyingType)
                return MappingResult<IMapping>.Success(new NullableMapping(obj, underlyingType));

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

    internal sealed class EnumerableMapping : IMapping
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

        public MappingResult<object?> Create(ResolvedValues values)
        {
            var content = values.GetArguments(Dependencies.Select(dependency => dependency.Name));
            if (content == null)
                return MappingResult<object?>.NoMatch();

            var arr = Array.CreateInstance(_elementType, content.Length);
            for (var index = 0; index < content.Length; index++)
                arr.SetValue(content[index], index);
            return MappingResult<object?>.Success(arr);
        }
    }

}
