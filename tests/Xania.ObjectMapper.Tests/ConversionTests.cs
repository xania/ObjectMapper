using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public abstract class ConversionTests
    {
        protected abstract T? ConvertTo<T>(object? source);

        [Test]
        public void JN01_01_DecimalTextToInt32()
        {
            Assert.That(ConvertTo<int>("123"), Is.EqualTo(123));
        }

        [Test]
        public void JN01_03_EnumNameAndGuidText()
        {
            const string id = "00112233-4455-6677-8899-aabbccddeeff";
            Assert.That(ConvertTo<DayOfWeek>("Friday"), Is.EqualTo(DayOfWeek.Friday));
            Assert.That(ConvertTo<Guid>(id), Is.EqualTo(new Guid(id)));
        }

        [Test]
        [SetCulture("en-US")]
        public void JN01_05_PrimitivesAndStrings()
        {
            Assert.That(ConvertTo<bool>("true"), Is.True);
            Assert.That(ConvertTo<char>("X"), Is.EqualTo('X'));
            Assert.That(ConvertTo<string>(-42), Is.EqualTo("-42"));
        }

        [Test]
        public void JN01_06_NumericConversions()
        {
            Assert.That(ConvertTo<byte>(255), Is.EqualTo((byte)255));
            Assert.That(ConvertTo<long>(-42), Is.EqualTo(-42L));
            Assert.That(ConvertTo<decimal>(1.25), Is.EqualTo(1.25m));
        }

        [Test]
        [SetCulture("fr-FR")]
        public void JN01_07_DecimalComma()
        {
            Assert.That(ConvertFrenchDecimal("1,25"), Is.EqualTo(1.25m));
        }

        protected abstract decimal ConvertFrenchDecimal(string text);

        [Test]
        public void JN02_01_OmissionPreservesInitializerAndZeroReplacesIt()
        {
            Assert.That(ConvertTo<Defaults>(new { })?.Count, Is.EqualTo(7));
            Assert.That(ConvertTo<Defaults>(new { Count = 0 })?.Count, Is.EqualTo(0));
        }

        [Test]
        public void JN02_02_NullableAndReferenceRoots()
        {
            Assert.That(ConvertTo<int?>("42"), Is.EqualTo(42));
            Assert.That(ConvertTo<int?>(null), Is.Null);
            Assert.That(ConvertTo<string>(null), Is.Null);
        }

        [Test]
        public void JN03_01_ObjectAndDictionaryBindPublicProperty()
        {
            var input = new Dictionary<string, object?> { ["firstName"] = "Ada", ["lastName"] = 42 };
            foreach (var source in new object[] { new { firstName = "Ada", lastName = 42 }, input })
            {
                var result = ConvertRequired<Person>(source);
                Assert.That(result.FirstName, Is.EqualTo("Ada"));
                Assert.That(result.LastName, Is.EqualTo("42"));
            }
        }

        [Test]
        public void JN04_02_InferImmutableConstructorAndConvertArgumentsByName()
        {
            var input = new Dictionary<string, object?> { ["label"] = "seven", ["id"] = "7" };
            foreach (var source in new object[] { new { label = "seven", id = "7" }, input })
            {
                var result = ConvertTo<ImmutableItem>(source);
                Assert.That(result?.Id, Is.TypeOf<int>().And.EqualTo(7));
                Assert.That(result?.Label, Is.EqualTo("seven"));
            }
        }

        private sealed class ImmutableItem(int id, string label)
        {
            public int Id { get; } = id;
            public string Label { get; } = label;
        }

        [Test]
        public void JN04_03_InferParameterlessConstructorWhenAvailable()
        {
            var result = ConvertTo<Choice>(new { id = "7" });
            Assert.That(result?.Constructor, Is.EqualTo("empty"));
            Assert.That(result?.Id, Is.EqualTo(7));
        }

        private sealed class Choice
        {
            public Choice() => Constructor = "empty";
            public Choice(int id) => (Constructor, Id) = ("int", id);

            public string Constructor { get; }
            public int Id { get; set; }
        }

        protected class Defaults
        {
            public int? Count { get; set; } = 7;
        }

        protected class RequiredMember
        {
            [JsonProperty(Required = Required.Always)]
            public string? Name { get; set; }
        }

        protected T ConvertRequired<T>(object source) where T : class =>
            ConvertTo<T>(source) ?? throw new InvalidOperationException("Expected a non-null result.");

        [Test]
        public void JN06_02_GetterOnlyCollectionAppendsInPlace()
        {
            var result = ConvertRequired<CollectionOwner>(new { Items = new[] { "2", "1", "2" } });

            Assert.That(result.Items, Is.SameAs(result.OriginalItems));
            Assert.That(result.Items, Is.EqualTo(new[] { 0, 2, 1, 2 }));
        }

        [Test]
        public void JN06_03_NestedArrayReplacesInitializerInOrder()
        {
            var result = ConvertRequired<Envelope>(new { Owner = new { Numbers = new[] { "2", "1", "2" } } });

            Assert.That(result.Owner?.Numbers, Is.Not.SameAs(result.Owner?.OriginalNumbers));
            Assert.That(result.Owner?.Numbers, Is.EqualTo(new[] { 2, 1, 2 }));
            Assert.That(result.Owner?.OriginalNumbers, Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void JN06_04_ListInterfacePreservesOrderAndDuplicates()
        {
            var result = ConvertRequired<IList<int>>(new[] { "2", "1", "2" });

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
        protected static object ItemsWithNull() => new { Items = new[] { "2", null, "1", "2" } };

        protected class Family
        {
            public Child? Child { get; set; }
        }

        protected class Child
        {
            public int Age { get; set; }
        }

        protected static object FamilyWithAge(string age) => new { child = new { age } };

        [Test]
        public void JN13_02_BindsValidNestedIntegerText()
        {
            Assert.That(ConvertTo<Family>(FamilyWithAge("7"))?.Child?.Age, Is.EqualTo(7));
        }

    }

    public class JsonNetConversionTests : ConversionTests
    {
        [Test]
        public void JN06_01_ConvertsDictionaryValuesToLists()
        {
            var result = ConvertRequired<Dictionary<string, IList<int>>>(Groups());

            Assert.That(result.Count, Is.EqualTo(1));
            Assert.That(result["scores"], Is.EqualTo(new[] { 2, 1 }));
        }

        [Test]
        public void JN06_05_AppendsToWritableListInPlace()
        {
            var result = ConvertRequired<CollectionOwner>(new { Values = new[] { "2", "1", "2" } });

            Assert.That(result.Values, Is.SameAs(result.OriginalValues));
            Assert.That(result.Values, Is.EqualTo(new[] { 0, 2, 1, 2 }));
        }

        [Test]
        public void JN06_06_CreatesConcreteList()
        {
            var result = ConvertRequired<List<int>>(new[] { "2", "1", "2" });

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
            var result = ConvertRequired<CollectionOwner>(new { Child = new { FirstName = "Ada" } });

            Assert.That(result.Child, Is.SameAs(result.OriginalChild));
            Assert.That(result.Child.FirstName, Is.EqualTo("Ada"));
            Assert.That(result.Child.LastName, Is.EqualTo("Lovelace"));
        }

        protected override decimal ConvertFrenchDecimal(string text)
        {
            var settings = new JsonSerializerSettings { Culture = CultureInfo.CurrentCulture };
            return JsonConvert.DeserializeObject<decimal>(JsonConvert.SerializeObject(text), settings);
        }

        protected override T? ConvertTo<T>(object? source) where T : default
        {
            return JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(source));
        }

        [Test]
        public void JN01_02_RejectsOverflowAndMalformedText()
        {
            Assert.Throws<JsonSerializationException>(() => ConvertTo<byte>(256));
            Assert.Throws<JsonReaderException>(() => ConvertTo<int>("abc"));
        }

        [Test]
        [SetCulture("fr-FR")]
        public void JN01_04_ExplicitDateFormatRoundTrips()
        {
            var settings = new JsonSerializerSettings
            {
                Culture = CultureInfo.CurrentCulture,
                DateFormatString = "dd/MM/yyyy"
            };
            const string json = "\"03/04/2026\"";
            var date = JsonConvert.DeserializeObject<DateTime>(json, settings);
            Assert.That(date, Is.EqualTo(new DateTime(2026, 4, 3)));
            Assert.That(JsonConvert.SerializeObject(date, settings), Is.EqualTo(json));
        }

        [Test]
        public void JN02_01_ExplicitNullClearsInitializer()
        {
            var result = ConvertTo<Defaults>(new { Count = (int?)null });
            Assert.That(result, Is.Not.Null);
            Assert.That(result?.Count, Is.Null);
        }

        [Test]
        public void JN02_01_RejectsMissingOrNullRequiredMember()
        {
            Assert.Throws<JsonSerializationException>(() => ConvertTo<RequiredMember>(new { }));
            Assert.Throws<JsonSerializationException>(() => ConvertTo<RequiredMember>(new { Name = (string?)null }));
        }

        [Test]
        public void JN02_03_RejectsNullForInt32()
        {
            Assert.Throws<JsonSerializationException>(() => ConvertTo<int>(null));
        }

        [Test]
        public void JN06_07_RejectsNullIntegerElementAtItsIndex()
        {
            var error = Assert.Throws<JsonSerializationException>(() => ConvertTo<CollectionOwner>(ItemsWithNull()));
            Assert.That(error?.Path, Is.EqualTo("Items[1]"));
        }

        [Test]
        public void JN13_02_ReportsInvalidIntegerAtNestedPath()
        {
            var error = Assert.Throws<JsonReaderException>(() => ConvertTo<Family>(FamilyWithAge("abc")));
            Assert.That(error?.Path, Is.EqualTo("child.age"));
        }

    }

    public class ObjectMapperConversionTests : ConversionTests
    {
        [Test]
        public void JN06_01_ConvertsDictionaryValuesToLists()
        {
            var result = ConvertRequired<Dictionary<string, IList<int>>>(Groups());
            Assert.That(result.Keys, Is.EqualTo(new[] { "scores" }));
            Assert.That(result["scores"], Is.EqualTo(new[] { 2, 1 }));
        }

        [Test]
        public void JN06_06_CreatesConcreteList()
        {
            var result = ConvertRequired<List<int>>(new[] { "2", "1", "2" });

            Assert.That(result, Is.AssignableTo<List<int>>());
            Assert.That(result, Is.EqualTo(new[] { 2, 1, 2 }));
        }

        [Test]
        public void JN06_05_ReplacesWritableList()
        {
            var result = ConvertRequired<CollectionOwner>(new { Values = new[] { "2", "1", "2" } });

            Assert.That(result.Values, Is.Not.SameAs(result.OriginalValues));
            Assert.That(result.Values, Is.EqualTo(new[] { 2, 1, 2 }));
            Assert.That(result.OriginalValues, Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void JN13_03_ReplacesInitializedChild()
        {
            var result = ConvertRequired<CollectionOwner>(new { Child = new { FirstName = "Ada" } });

            Assert.That(result.Child, Is.Not.SameAs(result.OriginalChild));
            Assert.That(result.Child.FirstName, Is.EqualTo("Ada"));
            Assert.That(result.Child.LastName, Is.Null);
            Assert.That(result.OriginalChild.FirstName, Is.EqualTo("Old"));
            Assert.That(result.OriginalChild.LastName, Is.EqualTo("Lovelace"));
        }

        protected override decimal ConvertFrenchDecimal(string text)
        {
            return ConvertTo<decimal>(text);
        }

        protected override T? ConvertTo<T>(object? source) where T : default
        {
            return source.MapTo<T>();
        }

        [Test]
        public void JN01_02_RejectsOverflowAndMalformedText()
        {
            Assert.That(Assert.Throws<MappingException>(() => ConvertTo<byte>(256))?.InnerException, Is.TypeOf<OverflowException>());
            var error = Assert.Throws<MappingException>(() => ConvertTo<int>("abc"));
            Assert.That(error?.InnerException, Is.TypeOf<FormatException>());
            Assert.That(error?.Path, Is.Empty);
        }

        [Test]
        [SetCulture("fr-FR")]
        public void JN01_04_AmbientCultureIncludesTimeOnOutput()
        {
            var date = ConvertTo<DateTime>("03/04/2026");
            Assert.That(date, Is.EqualTo(new DateTime(2026, 4, 3)));
            Assert.That(ConvertTo<string>(date), Is.EqualTo("03/04/2026 00:00:00"));
        }

        [Test]
        public void JN02_01_ExplicitNullClearsInitializer()
        {
            Assert.That(ConvertTo<Defaults>(new { Count = (int?)null })?.Count, Is.Null);
        }

        [Test]
        public void JN02_01_AcceptsMissingOrNullRequiredMember()
        {
            Assert.That(ConvertTo<RequiredMember>(new { }), Is.Not.Null);
            Assert.That(ConvertTo<RequiredMember>(new { Name = (string?)null }), Is.Not.Null);
        }

        [Test]
        public void JN02_03_NullForInt32FailsWithMappingException()
        {
            Assert.Throws<MappingException>(() => ConvertTo<int>(null));
        }

        [Test]
        public void JN06_07_RejectsNullIntegerElementAtItsIndex()
        {
            var error = Assert.Throws<MappingException>(() => ConvertTo<CollectionOwner>(ItemsWithNull()));
            Assert.That(error?.Path, Is.EqualTo("Items[1]"));
            Assert.That(error?.InnerException, Is.TypeOf<InvalidCastException>());
        }

        [Test]
        public void JN13_02_ReportsInvalidIntegerAtNestedPath()
        {
            var root = Assert.Throws<MappingException>(() => ConvertTo<int>("abc"));
            var error = Assert.Throws<MappingException>(() => ConvertTo<Family>(FamilyWithAge("abc")));
            Assert.That(error?.InnerException, Is.TypeOf<FormatException>());
            Assert.That(error?.InnerException?.Message, Is.EqualTo(root?.InnerException?.Message));
            Assert.That(error?.Path, Is.EqualTo("child.age"));
        }

    }
}
