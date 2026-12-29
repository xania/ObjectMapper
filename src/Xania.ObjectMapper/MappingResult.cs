using System;

namespace Xania.ObjectMapper
{
    public enum MappingResultStatus
    {
        Success,
        NoMatch,
        Failure
    }

    public sealed class MappingException : Exception
    {
        public MappingException(Type? sourceType, Type targetType, string message, Exception? innerException = null)
            : this(sourceType, targetType, message, innerException, "")
        {
        }

        internal MappingException(Type? sourceType, Type targetType, string reason, Exception? cause, string path)
            : base($"Could not map {sourceType?.ToString() ?? "null"} to {targetType}{(path.Length == 0 ? "" : $" at {path}")}: {reason}", cause)
        {
            SourceType = sourceType;
            TargetType = targetType ?? throw new ArgumentNullException(nameof(targetType));
            Path = path;
            Reason = reason;
        }

        public Type? SourceType { get; }
        public Type TargetType { get; }
        public string Path { get; }
        public string Reason { get; }
    }

    public sealed class MappingResult<T>
    {
        private readonly T? _value;

        private MappingResult(MappingResultStatus status, T? value, MappingException? error)
        {
            Status = status;
            _value = value;
            Error = error;
        }

        public MappingResultStatus Status { get; }
        public MappingException? Error { get; }

        public T Value => Status == MappingResultStatus.Success
            ? _value!
            : throw new InvalidOperationException($"A mapping result with status {Status} has no value.");

        public static MappingResult<T> Success(T value) => new(MappingResultStatus.Success, value, null);
        public static MappingResult<T> NoMatch() => new(MappingResultStatus.NoMatch, default, null);
        public static MappingResult<T> Failure(MappingException error) =>
            new(MappingResultStatus.Failure, default, error ?? throw new ArgumentNullException(nameof(error)));
    }
}
