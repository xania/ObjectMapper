using System;

namespace Xania.ObjectMapper
{
    public interface IDependency
    {
        string Name { get; }
        object? Value { get; }
        Type TargetType { get; }
    }

    public class Dependency : IDependency
    {
        public Dependency(string name, object? source, Type targetType)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Source = source;
            TargetType = targetType ?? throw new ArgumentNullException(nameof(targetType));
        }

        public string Name { get; }
        public object? Source { get; }
        public Type TargetType { get; }
        object? IDependency.Value => Source;
    }

    public sealed class Dependency<T>(string name, object? source) : Dependency(name, source, typeof(T))
    {
    }
}
