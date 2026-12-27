using System;

namespace Xania.ObjectMapper
{
    public enum MappingStatus
    {
        NoMatch,
        Success,
        Failure
    }

    public sealed class MappingException : Exception
    {
        public MappingException(Type? sourceType, Type targetType, Exception innerException)
            : base($"Could not map {sourceType?.ToString() ?? "null"} to {targetType}: {innerException.Message}", innerException)
        {
            SourceType = sourceType;
            TargetType = targetType;
        }

        public Type? SourceType { get; }
        public Type TargetType { get; }
    }

    public readonly struct MappingResult<T>
    {
        private readonly T? _value;

        private MappingResult(MappingStatus status, T? value, MappingException? error)
        {
            Status = status;
            _value = value;
            Error = error;
        }

        public MappingStatus Status { get; }
        public MappingException? Error { get; }
        public T Value => Status == MappingStatus.Success
            ? _value!
            : throw (Exception?)Error ?? new InvalidOperationException("No mapping matched.");

        public static MappingResult<T> Success(T value) => new(MappingStatus.Success, value, null);
        public static MappingResult<T> NoMatch() => default;
        public static MappingResult<T> Failure(MappingException error) =>
            new(MappingStatus.Failure, default, error ?? throw new ArgumentNullException(nameof(error)));

        public IOption<T> ToOption() => Status == MappingStatus.NoMatch
            ? Option<T>.None()
            : Option<T>.Some(Value);
    }

    public abstract class MappingResolver : IMappingResolver
    {
        public abstract MappingResult<IMapping> Resolve(object source, Type targetType);

        IOption<IMappable> IMappingResolver.Resolve(object obj) => new Candidate(this, obj).Some();

        private sealed class Candidate(MappingResolver resolver, object source) : IMappable
        {
            public IOption<IMapping> To(Type targetType) => resolver.Resolve(source, targetType).ToOption();
        }
    }
}
