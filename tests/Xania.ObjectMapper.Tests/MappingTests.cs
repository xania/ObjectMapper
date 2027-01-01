using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public class MappingTests
    {
        [Test]
        public void MapStringToInt()
        {
            var str = "123";
            Assert.That(str.MapTo<int>(), Is.EqualTo(123));
        }

        [Test]
        public void MapToDateTime()
        {
            var now = DateTime.Now;
            var str = now.ToString("O");
            Assert.That(str.MapTo<DateTime>(), Is.EqualTo(now));
        }

        [Test]
        public void MapToDateTimeOffset()
        {
            var now = DateTimeOffset.Now;
            var str = now.ToString("O");
            Assert.That(str.MapTo<DateTimeOffset>(), Is.EqualTo(now));
        }

        [Test]
        public void MapToPrimitive()
        {
            Assert.That(1.MapTo<float>(), Is.EqualTo(1f));
            Assert.That("1".MapTo<decimal>(), Is.EqualTo(1m));
            Assert.That(1m.MapTo<double>(), Is.EqualTo(1d));
            Assert.That(1.MapTo<sbyte>(), Is.EqualTo(1));
            Assert.That(1.MapTo<byte>(), Is.EqualTo(1));
            Assert.That(1.MapTo<long>(), Is.EqualTo(1L));
        }

        [Test]
        public void MapToNullable()
        {
            int? nill = null;
            Assert.That(nill.MapTo<int?>(), Is.Null);
            Assert.That(1.MapTo<float?>(), Is.EqualTo(1f));

            DateTime? now = DateTime.Now;
            Assert.That(now.MapTo<DateTime?>(), Is.EqualTo(now));
        }

        [Test]
        public void MapDictionaryToObject()
        {
            var dict = new Dictionary<string, object?>
            {
                {"firstName", "Ibrahim"},
                {"lastName", "ben Salah"},
                {"parent", new { firstName = "MFadel" }}
            };
            var person = dict.MapTo<Person>();
            Assert.That(person?.FirstName, Is.EqualTo("Ibrahim"));
            Assert.That(person?.LastName, Is.EqualTo("ben Salah"));
            Assert.That(person?.Parent?.FirstName, Is.EqualTo("MFadel"));
        }

        [Test]
        public void MapObjectToObject()
        {
            var obj = new
            {
                firstName = "Ibrahim",
                lastName = "ben Salah",
                Parent = new
                {
                    firstName = "Mfadel"
                }
            };
            var person = obj.MapTo<Person>();
            Assert.That(person?.FirstName, Is.EqualTo(obj.firstName));
            Assert.That(person?.LastName, Is.EqualTo(obj.lastName));
            Assert.That(person?.Parent?.FirstName, Is.EqualTo(obj.Parent.firstName));
        }

        [Test]
        public void CustomMapToObject()
        {
            // arrange
            var mapper = new Mapper(new GraphSONMappingResolver());
            var g = new GraphSON();
            g.Properties.Add("firstName", "Ibrahim");
            g.Properties.Add("lastName", "ben Salah");
            g.Edges.Add("parent", new { firstName = "MFadel" });

            // act
            var person = mapper.MapTo<Person>(g);

            // assert
            Assert.That(person?.FirstName, Is.EqualTo("Ibrahim"));
            Assert.That(person?.LastName, Is.EqualTo("ben Salah"));
            Assert.That(person?.Parent?.FirstName, Is.EqualTo("MFadel"));
        }

        [Test]
        public void MapToDynamicType()
        {
            var obj = new
            {
                firstName = 123,
                Parent = new Contact()
            };

            var mapper = new Mapper(new PersonConstract());
            var person = mapper.MapTo<Person>(obj);

            Assert.That(person?.FirstName, Is.EqualTo("Ibrahim 123"));
        }

        [Test]
        public void MapToEnumerable()
        {
            var obj = new
            {
                numbers = new[] { 1m, 2m, 3m },
                names = new[] { "1", "2", "3" }
            };
            var contact = obj.MapTo<Contact>();
            Assert.That(contact?.Numbers, Is.EquivalentTo(obj.numbers));
        }

        [Test]
        public void MapToPrivateCollection()
        {
            var obj = new
            {
                items = new[] { 1, 2, 3 },
            };
            var container = obj.MapTo<Container>();
            Assert.That(container?.Items, Is.EquivalentTo(obj.items));
        }

        [Test]
        public void CircularTest()
        {
            var mFaddal = new Person
            {
                FirstName = "MFaddel"
            };
            var ibrahim = new Person
            {
                FirstName = "Ibrahim",
                Parent = mFaddal
            };
            mFaddal.Child = ibrahim;

            var result = mFaddal.MapTo<Person>();
            Assert.That(result, Is.Not.Null);
            Assert.That(result?.Child?.Parent, Is.SameAs(result));
        }

    }

    public class MappingCharacterizationTests
    {
        [Test]
        public void NullSourceMapsToNullForReferenceType()
        {
            object? source = null;
            Assert.That(source.MapTo<Person>(), Is.Null);
        }

        [Test]
        public void NullSourceThrowsForNonNullableInt()
        {
            object? source = null;
            Action map = () => source.MapTo<int>();
            Assert.Throws<MappingException>(map);
        }

        [Test]
        public void NullMemberLeavesInitializedValueInPlace()
        {
            var result = new { Name = (string?)null }.MapTo<Destination>();
            Assert.That(result?.Name, Is.EqualTo("initial"));
        }

        [Test]
        public void MissingMemberKeepsDefaultAndUnknownMemberIsIgnored()
        {
            var result = new { Unknown = "unused" }.MapTo<Destination>();
            Assert.That(result?.Name, Is.EqualTo("initial"));
        }

        [Test]
        public void InvalidIntegerTextPreservesFormatException()
        {
            Action map = () => "invalid".MapTo<int>();
            Assert.That(Assert.Throws<MappingException>(map)?.InnerException, Is.TypeOf<FormatException>());
        }

        [Test]
        public void OutOfRangeBytePreservesOverflowException()
        {
            Action map = () => 256.MapTo<byte>();
            Assert.That(Assert.Throws<MappingException>(map)?.InnerException, Is.TypeOf<OverflowException>());
        }

        [Test]
        public void ReadOnlyCollectionAppendsConvertedItemsInOrderAndSkipsNulls()
        {
            var result = new { Items = new[] { "2", null, "1", "2" } }.MapTo<Destination>();
            Assert.That(result?.Items, Is.EqualTo(new[] { 0, 2, 1, 2 }));
        }

        [Test]
        public void CycleCreatesNewObjectsAndReusesMappedParent()
        {
            var parent = new Person { Child = new Person() };
            parent.Child.Parent = parent;

            var result = parent.MapTo<Person>();

            Assert.That(result?.Child, Is.Not.Null);
            Assert.That(result, Is.Not.SameAs(parent));
            Assert.That(result?.Child, Is.Not.SameAs(parent.Child));
            Assert.That(result?.Child, Is.Not.SameAs(result));
            Assert.That(result?.Child?.Parent, Is.SameAs(result));
        }

        class Destination
        {
            public string Name { get; set; } = "initial";
            public ICollection<int> Items { get; } = new List<int> { 0 };
        }
    }

    class GraphSON
    {
        public IDictionary<string, object?> Properties { get; } = new Dictionary<string, object?>(StringComparer.InvariantCultureIgnoreCase);
        public IDictionary<string, object?> Edges { get; } = new Dictionary<string, object?>(StringComparer.InvariantCultureIgnoreCase);
    }

    class Contact
    {
        public int[]? Numbers { get; set; }
        public IEnumerable<int>? Names { get; set; }
    }

    class Container
    {
        public ICollection<int> Items { get; } = new List<int>();
    }

    class GraphSONMappingResolver : IMappingResolver
    {
        MappingResult<IMapping> IMappingResolver.Resolve(object obj, Type targetType)
        {
            if (obj is GraphSON g)
                return MappingResult<IMapping>.Success(Mapping.Object(g.Properties.Concat(g.Edges), targetType));

            return MappingResult<IMapping>.NoMatch();
        }
    }

    class PersonConstract : IMappingResolver
    {
        public MappingResult<IMapping> Resolve(object obj, Type targetType)
        {
            if (obj is int i && targetType == typeof(string))
                return MappingResult<IMapping>.Success(Mapping.Constant($"Ibrahim {i}"));

            return MappingResult<IMapping>.NoMatch();
        }
    }
}
