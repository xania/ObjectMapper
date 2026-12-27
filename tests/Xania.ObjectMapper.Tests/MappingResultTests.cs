using System;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public class MappingResultTests
    {
        private sealed class Resolver(Func<object, Type, MappingResult<IMapping>> resolve) : MappingResolver
        {
            public override MappingResult<IMapping> Resolve(object source, Type targetType) => resolve(source, targetType);
        }

        private sealed class Target
        {
            public string? Name { get; set; } = "initial";
            public int Count { get; set; }
        }

        [Test]
        public void SuccessfulNullStopsResolutionAndSurvivesDependencyLookup()
        {
            var mapper = new Mapper(new Resolver((_, type) => type == typeof(string)
                ? MappingResult<IMapping>.Success(new TerminalMapping(null))
                : MappingResult<IMapping>.NoMatch()));

            var result = mapper.TryMap<string?>("input");
            Assert.That(result.Status, Is.EqualTo(MappingStatus.Success));
            Assert.That(result.Value, Is.Null);
            Assert.That(mapper.TryMap<Target>(new { Name = "input" }).Value.Name, Is.Null);
        }

        [Test]
        public void DeclinesContinueToSuccessfulDefault()
        {
            var declined = new GenericMapping(_ => Option<object?>.None(), Array.Empty<IDependency>());
            var mapper = new Mapper(
                new Resolver((_, _) => MappingResult<IMapping>.NoMatch()),
                new Resolver((_, _) => MappingResult<IMapping>.Success(declined)));

            var result = mapper.TryMap<int>("0");
            Assert.That(result.Status, Is.EqualTo(MappingStatus.Success));
            Assert.That(result.Value, Is.Zero);
            Assert.That(result.Error, Is.Null);
        }

        [Test]
        public void UnsupportedTargetHasNeitherValueNorError()
        {
            var result = Mapper.Default.TryMap<IDisposable>(new object());
            Assert.That(result.Status, Is.EqualTo(MappingStatus.NoMatch));
            Assert.That(result.Error, Is.Null);
            Assert.Throws<InvalidOperationException>(() => _ = result.Value);
        }

        [Test]
        public void NestedFailureIdentifiesTheFailingConversion()
        {
            var result = Mapper.Default.TryMap(new { Count = "invalid" }, typeof(Target));
            Assert.That(result.Status, Is.EqualTo(MappingStatus.Failure));
            Assert.That(result.Error?.SourceType, Is.EqualTo(typeof(string)));
            Assert.That(result.Error?.TargetType, Is.EqualTo(typeof(int)));
            Assert.That(result.Error?.Message, Does.Contain("System.String").And.Contain("System.Int32"));
            Assert.That(result.Error?.InnerException, Is.TypeOf<FormatException>());
            Assert.That(Assert.Throws<MappingException>(() => _ = result.Value), Is.SameAs(result.Error));
        }

        [Test]
        public void ExplicitFailureStopsBeforeAnotherResolverCanSucceed()
        {
            var cause = new InvalidOperationException("Rejected");
            var error = new MappingException(typeof(string), typeof(int), cause);
            var calls = 0;
            var mapper = new Mapper(
                new Resolver((_, _) => MappingResult<IMapping>.Failure(error)),
                new Resolver((_, _) =>
                {
                    calls++;
                    return MappingResult<IMapping>.Success(new TerminalMapping(1));
                }));

            var result = mapper.TryMap<int>("42");
            Assert.That(result.Status, Is.EqualTo(MappingStatus.Failure));
            Assert.That(result.Error, Is.SameAs(error));
            Assert.That(result.Error?.InnerException, Is.SameAs(cause));
            Assert.That(Assert.Throws<MappingException>(() => mapper.MapTo<int>("42")), Is.SameAs(error));
            Assert.That(calls, Is.Zero);
        }
    }
}
