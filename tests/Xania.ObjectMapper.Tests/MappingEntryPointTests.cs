using System;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public class MappingEntryPointTests
    {
        private interface ITarget { }

        private sealed class Resolver(IMapping? nullableMapping = null) : IMappingResolver, IMappable
        {
            public IOption<IMappable> Resolve(object obj) => this.Some();

            public IOption<IMapping> To(Type targetType) => targetType == typeof(string)
                ? new TerminalMapping("configured").Some()
                : targetType == typeof(int?)
                    ? (nullableMapping ?? new TerminalMapping(null)).Some()
                    : Option<IMapping>.None();
        }

        [Test]
        public void DefaultCallsReturnTheConvertedValue()
        {
            Assert.That("42".Map<int?>().Value, Is.EqualTo(42));
            Assert.That("42".Map(typeof(int?)).Value, Is.EqualTo(42));
            Assert.That("42".MapTo<int?>(), Is.EqualTo(42));
            Assert.That("42".MapTo(typeof(int?)), Is.EqualTo(42));
        }

        [Test]
        public void ConfiguredCallsUseTheSelectedResolver()
        {
            var mapper = new Mapper(new Resolver());
            Assert.That(mapper.Map<string>("42").Value, Is.EqualTo("configured"));
            Assert.That(mapper.Map("42", typeof(string)).Value, Is.EqualTo("configured"));
            Assert.That(mapper.MapTo<string>("42"), Is.EqualTo("configured"));
            Assert.That(mapper.MapTo("42", typeof(string)), Is.EqualTo("configured"));
        }

        [Test]
        public void CompatibleNullSourcesAreSuccesses()
        {
            object? source = null;
            Assert.That(source.Map<string>().Value, Is.Null);
            Assert.That(source.Map(typeof(string)).Value, Is.Null);
            Assert.That(source.MapTo<string>(), Is.Null);
            Assert.That(source.MapTo(typeof(string)), Is.Null);
        }

        [TestCase("42")]
        [TestCase("abc")]
        public void ConfiguredNullTakesPrecedenceOverBuiltInConversion(string source)
        {
            var mapper = new Mapper(new Resolver());
            var generic = mapper.Map<int?>(source);
            var runtime = mapper.Map(source, typeof(int?));
            Assert.That(generic.Status, Is.EqualTo(MappingResultStatus.Success));
            Assert.That(runtime.Status, Is.EqualTo(MappingResultStatus.Success));
            Assert.That(generic.Value, Is.Null);
            Assert.That(runtime.Value, Is.Null);
            Assert.That(mapper.MapTo<int?>(source), Is.Null);
            Assert.That(mapper.MapTo(source, typeof(int?)), Is.Null);
        }

        [Test]
        public void NullableTargetPreservesUnderlyingNoMatch()
        {
            var source = new object();
            Assert.That(source.Map<DayOfWeek?>().Status, Is.EqualTo(MappingResultStatus.NoMatch));
            Assert.That(source.Map(typeof(DayOfWeek?)).Status, Is.EqualTo(MappingResultStatus.NoMatch));
            Assert.Throws<MappingException>(() => source.MapTo<DayOfWeek?>());
            Assert.Throws<MappingException>(() => source.MapTo(typeof(DayOfWeek?)));
        }

        [Test]
        public void ConfiguredMappingFailureStopsFallback()
        {
            var cause = new InvalidOperationException("Configured mapping failed.");
            var failing = new GenericMapping(_ => throw cause, []);
            var mapper = new Mapper(new Resolver(failing));
            var result = mapper.Map<int?>("42");
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(result.Error?.InnerException, Is.SameAs(cause));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MissingMappingHasNoErrorUntilMapTo(bool configured)
        {
            var mapper = configured ? new Mapper(new Resolver()) : Mapper.Default;
            Assert.That(mapper.Map<ITarget>("42").Status, Is.EqualTo(MappingResultStatus.NoMatch));
            var result = mapper.Map("42", typeof(ITarget));
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.NoMatch));
            Assert.That(result.Error, Is.Null);
            CheckError(Assert.Throws<MappingException>(() => mapper.MapTo<ITarget>("42")), typeof(ITarget), null);
            CheckError(Assert.Throws<MappingException>(() => mapper.MapTo("42", typeof(ITarget))), typeof(ITarget), null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ConversionFailuresRetainTheirCause(bool configured)
        {
            var mapper = configured ? new Mapper(new Resolver()) : Mapper.Default;
            var generic = mapper.Map<int>("abc");
            var runtime = mapper.Map("abc", typeof(int));
            Assert.That(generic.Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(runtime.Status, Is.EqualTo(MappingResultStatus.Failure));
            CheckError(generic.Error, typeof(int), typeof(FormatException));
            CheckError(runtime.Error, typeof(int), typeof(FormatException));
            CheckError(Assert.Throws<MappingException>(() => mapper.MapTo<int>("abc")), typeof(int), typeof(FormatException));
            CheckError(Assert.Throws<MappingException>(() => mapper.MapTo("abc", typeof(int))), typeof(int), typeof(FormatException));
        }

        private static void CheckError(MappingException? error, Type target, Type? cause)
        {
            Assert.That(error?.SourceType, Is.EqualTo(typeof(string)));
            Assert.That(error?.TargetType, Is.EqualTo(target));
            Assert.That(error?.InnerException?.GetType(), Is.EqualTo(cause));
        }

        [Test]
        public void IncompatibleNullIsAFailure()
        {
            object? source = null;
            Assert.That(source.Map<int>().Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(source.Map(typeof(int)).Status, Is.EqualTo(MappingResultStatus.Failure));
            var error = Assert.Throws<MappingException>(() => source.MapTo(typeof(int)));
            Assert.That(error?.SourceType, Is.Null);
            Assert.That(error?.TargetType, Is.EqualTo(typeof(int)));
        }
    }
}
