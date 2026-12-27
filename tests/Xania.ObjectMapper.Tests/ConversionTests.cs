using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public abstract class ConversionTests
    {
        protected abstract T ConvertTo<T>(object source);

        [Test]
        public void JN01_01_DecimalTextToInt32()
        {
            Assert.That(ConvertTo<int>("123"), Is.EqualTo(123));
        }

        [Test]
        public void JN06_02_GetterOnlyCollectionAppendsInPlace()
        {
            var result = ConvertTo<CollectionOwner>(new { Items = new[] { "2", "1", "2" } });

            Assert.That(result.Items, Is.SameAs(result.OriginalItems));
            Assert.That(result.Items, Is.EqualTo(new[] { 0, 2, 1, 2 }));
        }

        [Test]
        public void JN06_03_NestedArrayReplacesInitializerInOrder()
        {
            var result = ConvertTo<Envelope>(new { Owner = new { Numbers = new[] { "2", "1", "2" } } });

            Assert.That(result.Owner?.Numbers, Is.Not.SameAs(result.Owner?.OriginalNumbers));
            Assert.That(result.Owner?.Numbers, Is.EqualTo(new[] { 2, 1, 2 }));
            Assert.That(result.Owner?.OriginalNumbers, Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void JN06_04_ListInterfacePreservesOrderAndDuplicates()
        {
            var result = ConvertTo<IList<int>>(new[] { "2", "1", "2" });

            Assert.That(result, Is.EqualTo(new[] { 2, 1, 2 }));
        }

        protected class Envelope
        {
            public CollectionOwner? Owner { get; set; }
        }

        protected class CollectionOwner
        {
            public CollectionOwner()
            {
                Items = OriginalItems;
                Numbers = OriginalNumbers;
                Values = OriginalValues;
                Child = OriginalChild;
            }

            public ICollection<int> OriginalItems { get; } = new List<int> { 0 };
            public ICollection<int> Items { get; }
            public int[] OriginalNumbers { get; } = new[] { 0 };
            public int[] Numbers { get; set; }
            public IList<int> OriginalValues { get; } = new List<int> { 0 };
            public IList<int> Values { get; set; }
            public Person OriginalChild { get; } = new Person { FirstName = "Old", LastName = "Lovelace" };
            public Person Child { get; set; }
        }

        protected static Dictionary<string, string[]> Groups() =>
            new Dictionary<string, string[]> { ["scores"] = new[] { "2", "1" } };
    }

    public class JsonNetConversionTests : ConversionTests
    {
        [Test]
        public void JN06_01_ConvertsDictionaryValuesToLists()
        {
            var result = ConvertTo<Dictionary<string, IList<int>>>(Groups());

            Assert.That(result.Count, Is.EqualTo(1));
            Assert.That(result["scores"], Is.EqualTo(new[] { 2, 1 }));
        }

        [Test]
        public void JN06_05_AppendsToWritableListInPlace()
        {
            var result = ConvertTo<CollectionOwner>(new { Values = new[] { "2", "1", "2" } });

            Assert.That(result.Values, Is.SameAs(result.OriginalValues));
            Assert.That(result.Values, Is.EqualTo(new[] { 0, 2, 1, 2 }));
        }

        [Test]
        public void JN06_06_CreatesConcreteList()
        {
            var result = ConvertTo<List<int>>(new[] { "2", "1", "2" });

            Assert.That(result, Is.EqualTo(new[] { 2, 1, 2 }));
        }

        [Test]
        public void JN13_01_PopulatesExistingPerson()
        {
            var person = new Person { FirstName = "Old", LastName = "Lovelace" };

            JsonConvert.PopulateObject(@"{""FirstName"":""Ada""}", person);

            Assert.That(person.FirstName, Is.EqualTo("Ada"));
            Assert.That(person.LastName, Is.EqualTo("Lovelace"));
        }

        [Test]
        public void JN13_03_ReusesInitializedChild()
        {
            var result = ConvertTo<CollectionOwner>(new { Child = new { FirstName = "Ada" } });

            Assert.That(result.Child, Is.SameAs(result.OriginalChild));
            Assert.That(result.Child.FirstName, Is.EqualTo("Ada"));
            Assert.That(result.Child.LastName, Is.EqualTo("Lovelace"));
        }

        protected override T ConvertTo<T>(object source)
        {
            return JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(source)) ?? throw new InvalidOperationException("Expected a non-null result.");
        }
    }

    public class ObjectMapperConversionTests : ConversionTests
    {
        [Test]
        public void JN06_01_CannotCastEntriesToDictionary()
        {
            var source = Groups();
            Action map = () => source.MapTo<Dictionary<string, IList<int>>>();
            Assert.Throws<InvalidCastException>(map);
        }

        [Test]
        public void JN06_06_CannotCastArrayToConcreteList()
        {
            Action map = () => new[] { "2", "1", "2" }.MapTo<List<int>>();
            Assert.Throws<InvalidCastException>(map);
        }

        [Test]
        public void JN06_05_ReplacesWritableList()
        {
            var result = ConvertTo<CollectionOwner>(new { Values = new[] { "2", "1", "2" } });

            Assert.That(result.Values, Is.Not.SameAs(result.OriginalValues));
            Assert.That(result.Values, Is.EqualTo(new[] { 2, 1, 2 }));
            Assert.That(result.OriginalValues, Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void JN13_03_ReplacesInitializedChild()
        {
            var result = ConvertTo<CollectionOwner>(new { Child = new { FirstName = "Ada" } });

            Assert.That(result.Child, Is.Not.SameAs(result.OriginalChild));
            Assert.That(result.Child.FirstName, Is.EqualTo("Ada"));
            Assert.That(result.Child.LastName, Is.Null);
            Assert.That(result.OriginalChild.FirstName, Is.EqualTo("Old"));
            Assert.That(result.OriginalChild.LastName, Is.EqualTo("Lovelace"));
        }

        protected override T ConvertTo<T>(object source)
        {
            return source.MapTo<T>() ?? throw new InvalidOperationException("Expected a non-null result.");
        }
    }
}
