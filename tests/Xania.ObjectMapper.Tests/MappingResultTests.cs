using System;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public class MappingResultTests
    {
        [Test]
        public void SuccessfulNullIsDistinctFromNoMatch()
        {
            var result = MappingResult<string?>.Success(null);
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Success));
            Assert.That(result.Value, Is.Null);
            Assert.That(result.Error, Is.Null);
        }

        [Test]
        public void SuccessfulDefaultValueIsDistinctFromNoMatch()
        {
            var result = MappingResult<int>.Success(default);
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Success));
            Assert.That(result.Value, Is.Zero);
            Assert.That(result.Error, Is.Null);
        }

        [Test]
        public void NoMatchHasNeitherValueNorError()
        {
            var result = MappingResult<int>.NoMatch();
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.NoMatch));
            Assert.That(result.Error, Is.Null);
            Assert.Throws<InvalidOperationException>(() => _ = result.Value);
        }

        [Test]
        public void FailurePreservesDiagnosticsAndCause()
        {
            var cause = new FormatException("Invalid integer.");
            var error = new MappingException(typeof(string), typeof(int), "Invalid integer.", cause);
            var result = MappingResult<int>.Failure(error);

            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(result.Error, Is.SameAs(error));
            Assert.That(error.SourceType, Is.EqualTo(typeof(string)));
            Assert.That(error.TargetType, Is.EqualTo(typeof(int)));
            Assert.That(error.Message, Does.Contain("System.String").And.Contain("System.Int32").And.Contain("Invalid integer."));
            Assert.That(error.InnerException, Is.SameAs(cause));
            Assert.Throws<InvalidOperationException>(() => _ = result.Value);
        }

        [Test]
        public void FailureMayHaveNoUnderlyingException()
        {
            var error = new MappingException(null, typeof(int), "Null is not an integer.");
            var result = MappingResult<int>.Failure(error);

            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(result.Error, Is.SameAs(error));
            Assert.That(error.SourceType, Is.Null);
            Assert.That(error.TargetType, Is.EqualTo(typeof(int)));
            Assert.That(error.Message, Does.Contain("null").And.Contain("System.Int32"));
            Assert.That(error.InnerException, Is.Null);
        }

        [Test]
        public void FailureRejectsNullError()
        {
            Assert.Throws<ArgumentNullException>(() => MappingResult<int>.Failure(null!));
        }

        // The resolver traversal itself is migrated in subsequent issues. This
        // focused sequence demonstrates the distinction the new contract enables.
        private static MappingResult<T> FirstMatch<T>(MappingResult<T> first, Func<MappingResult<T>> fallback) =>
            first.Status == MappingResultStatus.NoMatch ? fallback() : first;

        [Test]
        public void NoMatchAloneContinuesToFallback()
        {
            var fallbackCalls = 0;
            var success = MappingResult<string?>.Success(null);
            var error = new MappingException(typeof(string), typeof(string), "Rejected.");
            var failure = MappingResult<string?>.Failure(error);

            MappingResult<string?> Fallback()
            {
                fallbackCalls++;
                return MappingResult<string?>.Success("fallback");
            }

            Assert.That(FirstMatch(success, Fallback), Is.SameAs(success));
            Assert.That(FirstMatch(failure, Fallback), Is.SameAs(failure));
            Assert.That(fallbackCalls, Is.Zero);
            Assert.That(FirstMatch(MappingResult<string?>.NoMatch(), Fallback).Value, Is.EqualTo("fallback"));
            Assert.That(fallbackCalls, Is.EqualTo(1));
        }
    }
}
