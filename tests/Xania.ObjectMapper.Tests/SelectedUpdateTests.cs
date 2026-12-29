using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public class SelectedUpdateTests
    {
        private sealed class Target
        {
            public string? Name { get; set; } = "initial";
            public string Kept { get; set; } = "kept";
            public int? Count { get; set; } = 7;
            public int Age { get; set; } = 23;
            public Target? Child { get; set; }
            public ICollection<int> Items { get; } = new List<int> { 0 };
        }

        private sealed class Selection(object source, Dictionary<string, object?> values) : IMappingResolver, IMappable
        {
            public IOption<IMappable> Resolve(object value) =>
                ReferenceEquals(value, source) ? this.Some() : Option<IMappable>.None();

            public IOption<IMapping> To(Type type) =>
                type == typeof(Target) ? new ObjectMapping(values, type).Some() : Option<IMapping>.None();
        }

        [Test]
        public void OptionProjectionPreservesPresentNullAndAbsence()
        {
            var present = ((string?)null).Some();
            Assert.That(present.IsSome, Is.True);
            Assert.That("value".Some().Select(_ => (string?)null).IsSome, Is.True);
            Assert.That(Option<string>.None().Select(_ => (string?)null).IsSome, Is.False);
            Assert.That(present.Value, Is.Null);
        }

        [Test]
        public void JN13_02_NestedFailureKeepsPathAndCause()
        {
            var source = new { child = new { age = "abc" } };
            var result = source.Map<Target>();
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            AssertFailure(result.Error, "child.age", typeof(FormatException));
            AssertFailure(Assert.Throws<MappingException>(() => source.MapTo<Target>()), "child.age", typeof(FormatException));
        }

        [TestCase(null, typeof(InvalidCastException))]
        [TestCase("abc", typeof(FormatException))]
        public void JN06_07_RejectedElementKeepsSourceIndex(string? invalid, Type cause)
        {
            var source = new { Items = new[] { "2", invalid, "1", "2" } };
            var result = source.Map<Target>();
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            AssertFailure(result.Error, "Items[1]", cause);
            AssertFailure(Assert.Throws<MappingException>(() => source.MapTo<Target>()), "Items[1]", cause);
        }

        [Test]
        public void NullableAndReferenceElementsKeepExplicitNulls()
        {
            var source = new[] { "2", null, "1" };
            Assert.That(source.MapTo<int?[]>(), Is.EqualTo(new int?[] { 2, null, 1 }));
            Assert.That(source.MapTo<string?[]>(), Is.EqualTo(source));
        }

        [Test]
        public void SelectedNullCannotResetNonNullableMember()
        {
            var result = new { Age = (string?)null }.Map<Target>();
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            AssertFailure(result.Error, "Age", typeof(InvalidCastException));
        }

        [Test]
        public void InvalidNullableConversionReportsTheSelectedMember()
        {
            var result = new { Count = "abc" }.Map<Target>();
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(result.Error?.Path, Is.EqualTo("Count"));
            Assert.That(result.Error?.InnerException, Is.Not.Null);
        }

        [Test]
        public void JN13_01_UpdatesExistingPersonAndKeepsOmittedName()
        {
            var person = new Person { FirstName = "Old", LastName = "Lovelace" };
            var result = Mapper.Default.Populate(new { FirstName = "Ada" }, person);
            Assert.That(result.Value, Is.SameAs(person));
            Assert.That(person.FirstName, Is.EqualTo("Ada"));
            Assert.That(person.LastName, Is.EqualTo("Lovelace"));
        }

        [Test]
        public void PopulateKeepsCollectionAndOtherPropertiesWhenAnElementFails()
        {
            var destination = new Target();
            var result = Mapper.Default.Populate(new { Name = "new", Items = new[] { "2", null } }, destination);
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            AssertFailure(result.Error, "Items[1]", typeof(InvalidCastException));
            Assert.That(destination.Name, Is.EqualTo("initial"));
            Assert.That(destination.Items, Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void ConfiguredCreationKeepsUnselectedInitializers()
        {
            var source = new { Name = "new", Kept = "excluded", Age = "51" };
            var mapper = new Mapper(new Selection(source, new() { ["Name"] = source.Name }));
            var result = mapper.MapTo<Target>(source)!;
            Assert.That(result.Name, Is.EqualTo("new"));
            Assert.That(result.Kept, Is.EqualTo("kept"));
            Assert.That(result.Age, Is.EqualTo(23));
            Assert.That(result.Count, Is.EqualTo(7));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void JN13_01_PopulateAppliesOnlyValidSelectedChanges(bool configured)
        {
            var values = new Dictionary<string, object?> { ["Age"] = "bad", ["Name"] = "new", ["Count"] = null };
            var source = configured ? new { Name = "new", Kept = "excluded", Age = "bad" } : (object)values;
            var mapper = configured ? new Mapper(new Selection(source, values)) : Mapper.Default;
            var destination = new Target { Kept = "existing" };

            var failed = mapper.Populate(source, destination);
            Assert.That(failed.Status, Is.EqualTo(MappingResultStatus.Failure));
            AssertFailure(failed.Error, "Age", typeof(FormatException));
            Assert.That(destination.Name, Is.EqualTo("initial"));
            Assert.That(destination.Count, Is.EqualTo(7));
            Assert.That(destination.Age, Is.EqualTo(23));
            Assert.That(destination.Kept, Is.EqualTo("existing"));

            values["Age"] = "51";
            var succeeded = mapper.Populate(source, destination);
            Assert.That(succeeded.Status, Is.EqualTo(MappingResultStatus.Success));
            Assert.That(succeeded.Value, Is.SameAs(destination));
            Assert.That(destination.Name, Is.EqualTo("new"));
            Assert.That(destination.Count, Is.Null);
            Assert.That(destination.Age, Is.EqualTo(51));
            Assert.That(destination.Kept, Is.EqualTo("existing"));
        }

        private static void AssertFailure(MappingException? error, string path, Type cause)
        {
            Assert.That(error?.Path, Is.EqualTo(path));
            Assert.That(error?.InnerException, Is.TypeOf(cause));
        }
    }
}
