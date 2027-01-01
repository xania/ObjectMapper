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
            : this(name, source, targetType, false)
        {
        }

        internal Dependency(string name, object? source, Type targetType, bool isNextMatch)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Source = source;
            TargetType = targetType ?? throw new ArgumentNullException(nameof(targetType));
            IsNextMatch = isNextMatch;
        }

        public string Name { get; }
        public object? Source { get; }
        public Type TargetType { get; }
        internal bool IsNextMatch { get; }
        object? IDependency.Value => Source;
    }

    public sealed class Dependency<T> : Dependency
    {
        public Dependency(string name, object? source) : base(name, source, typeof(T))
        {
        }

        private Dependency(string name, object source, bool isNextMatch)
            : base(name, source, typeof(T), isNextMatch)
        {
        }

        /// <summary>Resolves the current source and target pair starting after the accepting resolver.</summary>
        public static Dependency<T> NextMatch(string name, object source)
            => new Dependency<T>(name, source ?? throw new ArgumentNullException(nameof(source)), true);
    }
}
