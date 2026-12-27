using System;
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

        protected class Defaults
        {
            public int? Count { get; set; } = 7;
        }

        protected class RequiredMember
        {
            [JsonProperty(Required = Required.Always)]
            public string? Name { get; set; }
        }
    }

    public class JsonNetConversionTests : ConversionTests
    {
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
    }

    public class ObjectMapperConversionTests : ConversionTests
    {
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
            Assert.Throws<OverflowException>(() => ConvertTo<byte>(256));
            Assert.Throws<FormatException>(() => ConvertTo<int>("abc"));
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
        public void JN02_01_ExplicitNullPreservesInitializer()
        {
            Assert.That(ConvertTo<Defaults>(new { Count = (int?)null })?.Count, Is.EqualTo(7));
        }

        [Test]
        public void JN02_01_AcceptsMissingOrNullRequiredMember()
        {
            Assert.That(ConvertTo<RequiredMember>(new { }), Is.Not.Null);
            Assert.That(ConvertTo<RequiredMember>(new { Name = (string?)null }), Is.Not.Null);
        }

        [Test]
        public void JN02_03_NullForInt32FailsDuringCast()
        {
            Assert.Throws<NullReferenceException>(() => ConvertTo<int>(null));
        }
    }
}
