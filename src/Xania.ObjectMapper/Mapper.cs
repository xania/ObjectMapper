using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Xania.ObjectMapper
{
    public class Mapper
    {
        public Map<IPair<object?, Type>, object?> Cache { get; } = new Map<IPair<object?, Type>, object?>();

        public IMappingResolver[] CustomMappingResolvers { get; }

        public static IMappingResolver[] BuildInMappingResolvers = {
            new PrimitiveMappingResolver(),
            new EnumerableMappingResolver(),
            new ObjectMappingResolver()
        };

        public Mapper(params IMappingResolver[] customMappingResolvers)
        {
            CustomMappingResolvers = customMappingResolvers;
        }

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

        private class AnyMapResult2 : MapResult
        {
            private IEnumerator<IMapping> Mappings { get; }

            public AnyMapResult2(IPair<object?, Type> key, IEnumerable<IMapping> mappings)
                : base(key)
            {
                Mappings = mappings.GetEnumerator();
            }

            public IOption<IMapping> Next()
            {
                if (Mappings.MoveNext())
                    return Mappings.Current.Some();
                return Option<IMapping>.None();
            }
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
                var configured = FindMappings(source, targetType, CustomMappingResolvers).FirstOrDefault();
                if (configured != null && configured is not ObjectMapping)
                    return MappingResult<T>.NoMatch();

                var properties = configured == null
                    ? ObjectMapping.SelectProperties(MappableObject.GetSourceValues(source), targetType).ToArray()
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
                                ?? FindMappings(root.Obj, root.Type, CustomMappingResolvers).FirstOrDefault()
                                ?? FindMappings(root.Obj, root.Type, BuildInMappingResolvers).FirstOrDefault();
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


            //var depResults =
            //    from mapping in result.Mappings
            //    let ddd =
            //        from dep in mapping.Dependencies
            //        select new DepMapResult()
            //    select mapping;

            //foreach(var m in result.Mappings)
            //{

            //}

            //throw new NotSupportedException();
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

        private static IEnumerable<IMapping> FindMappings(object source, Type targetType, IEnumerable<IMappingResolver> resolvers)
        {
            return from resolver in resolvers
                   from mappable in resolver.Resolve(source)
                   from mapping in mappable.To(targetType)
                   select mapping;
        }

        //public IOption<object> Map2(object obj, Type targetType)
        //{
        //    var key = Pair.Create(obj, targetType);

        //    var existing = Cache[key];
        //    if (existing.IsSome)
        //        return existing;

        //    var mappings =
        //            from r in CustomMappingResolvers.Concat(BuildInMappingResolvers)
        //            from mappable in r.Resolve(obj)
        //            select mappable.To(targetType)
        //        ;

        //    var results =
        //        from option in mappings
        //        from mapping in option
        //        let deps =
        //            from dep in mapping.Dependencies
        //            let m = Map(dep.Item1, dep.Item2)
        //            select new KeyValuePair<string, IOption<object>>(dep.Name, m)
        //        select mapping.Create(new Values(deps));

        //    var result = results.FirstOrDefault();
        //    Cache.Add(key, result);

        //    return result ?? Option.None();
        //}
    }

    public class ObjectMappingResolver : IMappingResolver
    {
        public IOption<IMappable> Resolve(object obj)
        {
            return new MappableObject(obj).Some();
        }
    }

    public class MappableObject : IMappable
    {
        private readonly object _value;

        public MappableObject(object value)
        {
            _value = value;
        }

        public IOption<IMapping> To(Type targetType)
        {
            return CreateObjectMapping(_value, targetType);
        }

        private IOption<IMapping> CreateObjectMapping(object obj, Type targetType)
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
        public IOption<IMappable> Resolve(object obj)
        {
            return new MappablePrimitive(obj).Some();
        }
    }

    public class MappablePrimitive : IMappable
    {
        private readonly object _value;

        public MappablePrimitive(object value)
        {
            _value = value;
        }

        private TerminalMapping Term(object? obj)
        {
            return new TerminalMapping(obj);
        }

        public IOption<IMapping> To(Type targetType)
        {
            if (targetType == typeof(float))
                return Term(Convert.ToSingle(_value)).Some();

            if (targetType == typeof(decimal))
                return Term(Convert.ToDecimal(_value)).Some();

            if (targetType == typeof(string))
                return Term(Convert.ToString(_value)).Some();

            if (targetType == typeof(bool))
                return Term(Convert.ToBoolean(_value)).Some();

            if (targetType == typeof(byte))
                return Term(Convert.ToByte(_value)).Some();

            if (targetType == typeof(char))
                return Term(Convert.ToChar(_value)).Some();

            if (targetType == typeof(double))
                return Term(Convert.ToDouble(_value)).Some();

            if (targetType == typeof(Int16))
                return Term(Convert.ToInt16(_value)).Some();

            if (targetType == typeof(Int32))
                return Term(Convert.ToInt32(_value)).Some();

            if (targetType == typeof(Int64))
                return Term(Convert.ToInt64(_value)).Some();

            if (targetType == typeof(SByte))
                return Term(Convert.ToSByte(_value)).Some();

            var converter = TypeDescriptor.GetConverter(targetType);
            if (converter.CanConvertFrom(_value.GetType()))
                return Term(converter.ConvertFrom(_value)).Some();

            if (Nullable.GetUnderlyingType(targetType) is Type underlyingType)
                return new NullableMapping(_value, underlyingType).Some();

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
        public IOption<IMappable> Resolve(object obj)
        {
            return new MappableEnumerable(obj is IEnumerable enumerable ? enumerable : new[] { obj }).Some();
        }
    }

    public class MappableEnumerable : IMappable
    {
        private readonly IEnumerable _enumerable;

        public MappableEnumerable(IEnumerable enumerable)
        {
            _enumerable = enumerable;
        }

        public IOption<IMapping> To(Type targetType)
        {
            if (targetType.IsArray)
            {
                var elementType = targetType.GetElementType();
                return new ArrayMapping(_enumerable, elementType).Some();
            }

            var enumerableType = GetInterfaces(targetType).Where(IsEnumerableType).FirstOrDefault();
            if (enumerableType != null)
            {
                var elementType = enumerableType.GenericTypeArguments[0];
                return new EnumerableMapping(_enumerable, elementType).Some();
            }

            return Option<IMapping>.None();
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
