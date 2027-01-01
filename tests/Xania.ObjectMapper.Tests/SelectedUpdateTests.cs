using System;
using System.Collections.Generic;
using System.Linq;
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

        private sealed class Selection(object source, Dictionary<string, object?> values, Type? selectionType = null) : IMappingResolver
        {
            public MappingResult<IMapping> Resolve(object value, Type targetType) =>
                ReferenceEquals(value, source) && targetType == (selectionType ?? typeof(Target))
                    ? MappingResult<IMapping>.Success(Mapping.Object(values, targetType))
                    : MappingResult<IMapping>.NoMatch();
        }
        [Test]
        public void ResultPreservesPresentNullAndAbsence()
        {
            var present = MappingResult<string?>.Success(null);
            Assert.That(present.Status, Is.EqualTo(MappingResultStatus.Success));
            Assert.That(present.Value, Is.Null);
            Assert.That(MappingResult<string?>.NoMatch().Status, Is.EqualTo(MappingResultStatus.NoMatch));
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

        private sealed class ConstructorTarget(int age)
        {
            public int Age { get; set; } = age;
            public string Name { get; set; } = "initial";
        }

        private sealed class DisposableItem : IDisposable
        {
            public void Dispose() { }
        }

        private sealed class CollectionTarget
        {
            public List<IDisposable> Items { get; set; } = new List<IDisposable>();
        }

        private sealed class GetterCollectionTarget
        {
            public IList<int> Items { get; } = new List<int> { 0 };
            public string Name { get; set; } = "initial";
        }

        [Test]
        public void MappingPlanExposesAReadOnlyDependencySnapshot()
        {
            var selected = new Dictionary<string, object?> { ["Name"] = "first" };
            var plan = Mapping.Object<Target>(selected);
            selected["Name"] = "changed";
            var dependencies = plan.Dependencies;
            Assert.That(dependencies, Is.Not.InstanceOf<IDependency[]>());
            Assert.That(dependencies.Single().Value, Is.EqualTo("first"));
            Assert.That(dependencies, Is.InstanceOf<IList<IDependency>>());
            var view = (IList<IDependency>)dependencies;
            Assert.Throws<NotSupportedException>(() => view[0] = new Dependency("Name", "overwritten", typeof(string)));
            Assert.That(plan.Dependencies.Single().Value, Is.EqualTo("first"));
        }

        [Test]
        public void ConfiguredPopulateValidatesWritableConstructorMatchedPropertyBeforeUpdating()
        {
            var source = new object();
            var invalid = new Dictionary<string, object?> { ["Age"] = "bad", ["Name"] = "new" };
            var destination = new ConstructorTarget(23);
            var mapper = new Mapper(new Selection(source, invalid, typeof(ConstructorTarget)));
            var rejected = mapper.Populate(source, destination);
            Assert.That(rejected.Status, Is.EqualTo(MappingResultStatus.Failure));
            AssertFailure(rejected.Error, "Age", typeof(FormatException));
            Assert.That(destination.Age, Is.EqualTo(23));
            Assert.That(destination.Name, Is.EqualTo("initial"));

            var valid = new Dictionary<string, object?> { ["Age"] = "51", ["Name"] = "new" };
            mapper = new Mapper(new Selection(source, valid, typeof(ConstructorTarget)));
            Assert.That(mapper.Populate(source, destination).Value, Is.SameAs(destination));
            Assert.That(destination.Age, Is.EqualTo(51));
            Assert.That(destination.Name, Is.EqualTo("new"));
        }

        [Test]
        public void ScopedPopulateUsesNearestSelectionAndPreservesParentSelection()
        {
            var source = new object();
            var parent = new Mapper(new Selection(source, new() { ["Age"] = "41" }, typeof(ConstructorTarget)));
            var child = parent.CreateScope(new Selection(source, new() { ["Name"] = "child" }, typeof(ConstructorTarget)));
            var sibling = parent.CreateScope();
            var parentTarget = new ConstructorTarget(23);
            var childTarget = new ConstructorTarget(23);
            var siblingTarget = new ConstructorTarget(23);

            Assert.That(parent.Populate(source, parentTarget).Value, Is.SameAs(parentTarget));
            Assert.That(child.Populate(source, childTarget).Value, Is.SameAs(childTarget));
            Assert.That(sibling.Populate(source, siblingTarget).Value, Is.SameAs(siblingTarget));
            Assert.That(parentTarget.Age, Is.EqualTo(41));
            Assert.That(parentTarget.Name, Is.EqualTo("initial"));
            Assert.That(childTarget.Age, Is.EqualTo(23));
            Assert.That(childTarget.Name, Is.EqualTo("child"));
            Assert.That(siblingTarget.Age, Is.EqualTo(41));
            Assert.That(siblingTarget.Name, Is.EqualTo("initial"));
        }
        [Test]
        public void ConcreteListReportsUnmappableElementIndex()
        {
            var source = new { Items = new object[] { new DisposableItem(), new object() } };
            var mapper = Mapper.FromResolvers((value, type) =>
                value is DisposableItem && type == typeof(IDisposable)
                    ? MappingResult<IMapping>.Success(Mapping.Constant(value))
                    : MappingResult<IMapping>.NoMatch());
            var result = mapper.Map<CollectionTarget>(source);
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(result.Error?.Path, Is.EqualTo("Items[1]"));
        }

        [Test]
        public void GetterOnlyListUsesInheritedCollectionAddDuringPopulate()
        {
            var destination = new GetterCollectionTarget();
            var result = Mapper.Default.Populate(new { Name = "new", Items = new[] { "2", "1" } }, destination);
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Success));
            Assert.That(result.Value, Is.SameAs(destination));
            Assert.That(destination.Items, Is.EqualTo(new[] { 0, 2, 1 }));
            Assert.That(destination.Name, Is.EqualTo("new"));
        }

        private sealed class ReadOnlyGetterTarget
        {
            public IList<int> Items { get; } = Array.AsReadOnly(new[] { 0 });
            public string Name { get; set; } = "initial";
        }

        [Test]
        public void ReadOnlyCollectionFailsDuringPreparationWithoutChangingOtherProperties()
        {
            var destination = new ReadOnlyGetterTarget();
            var result = Mapper.Default.Populate(new { Name = "new", Items = new[] { "2" } }, destination);
            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(result.Error?.Reason, Does.Contain("read-only"));
            Assert.That(destination.Items, Is.EqualTo(new[] { 0 }));
            Assert.That(destination.Name, Is.EqualTo("initial"));
        }

        private static void AssertFailure(MappingException? error, string path, Type cause)
        {
            Assert.That(error?.Path, Is.EqualTo(path));
            Assert.That(error?.InnerException, Is.TypeOf(cause));
        }
    }
}
