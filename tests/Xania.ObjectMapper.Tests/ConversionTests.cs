using System.Collections.Generic;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public abstract class ConversionTests
    {
        protected abstract T? ConvertTo<T>(object source);

        [Test]
        public void JN01_01_DecimalTextToInt32()
        {
            Assert.That(ConvertTo<int>("123"), Is.EqualTo(123));
        }

        [Test]
        public void JN03_01_ObjectAndDictionaryBindPublicProperty()
        {
            var input = new Dictionary<string, object?> { ["firstName"] = "Ada" };
            Assert.That(ConvertTo<Person>(new { firstName = "Ada" })?.FirstName, Is.EqualTo("Ada"));
            Assert.That(ConvertTo<Person>(input)?.FirstName, Is.EqualTo("Ada"));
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
    }

    public class JsonNetConversionTests : ConversionTests
    {
        protected override T? ConvertTo<T>(object source) where T : default
        {
            return JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(source));
        }
    }

    public class ObjectMapperConversionTests : ConversionTests
    {
        protected override T? ConvertTo<T>(object source) where T : default
        {
            return source.MapTo<T>();
        }
    }
}
