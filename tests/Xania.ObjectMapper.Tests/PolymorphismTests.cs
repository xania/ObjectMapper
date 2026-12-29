using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public abstract class PolymorphismTests
    {
        protected interface IAnimal { }
        protected abstract class Animal : IAnimal { }
        protected sealed class Dog : Animal
        {
            public string? Name { get; set; }
        }
        protected sealed class Cat : Animal { }

        protected sealed class Input(string kind)
        {
            public string Kind { get; } = kind;
            public string Name => "Rex";
        }

        protected abstract object? Map(Input input, Type target);

        [TestCase(typeof(IAnimal))]
        [TestCase(typeof(Animal))]
        public void JN07_01_ApprovedDogRetainsName(Type target)
        {
            var result = Map(new Input("dog"), target);
            Assert.That(result, Is.TypeOf<Dog>());
            Assert.That((result as Dog)?.Name, Is.EqualTo("Rex"));
        }

        [TestCase(typeof(IAnimal))]
        [TestCase(typeof(Animal))]
        public void JN07_01_RejectsUnknownKindAndUnapprovedSubtype(Type target)
        {
            var typeName = typeof(Cat).AssemblyQualifiedName ?? throw new InvalidOperationException();
            foreach (var kind in new[] { "unknown", "cat", typeName })
            {
                void MapAnimal() => Map(new Input(kind), target);
                var error = this is ObjectMapperPolymorphismTests
                    ? Assert.Throws<MappingException>(MapAnimal)?.InnerException
                    : Assert.Throws<InvalidOperationException>(MapAnimal);
                Assert.That(error, Is.TypeOf<InvalidOperationException>());
                Assert.That(error?.Message, Is.EqualTo("Unapproved animal"));
            }
        }
    }

    public class JsonNetPolymorphismTests : PolymorphismTests
    {
        protected override object? Map(Input input, Type target)
        {
            return JsonConvert.DeserializeObject(JsonConvert.SerializeObject(input), target, new AnimalConverter());
        }

        private sealed class AnimalConverter : JsonConverter
        {
            public override bool CanConvert(Type objectType) => objectType == typeof(IAnimal) || objectType == typeof(Animal);

            public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
            {
                var input = JObject.Load(reader);
                if ((string?)input["Kind"] != "dog")
                    throw new InvalidOperationException("Unapproved animal");

                return input.ToObject<Dog>(serializer);
            }

            public override bool CanWrite => false;
            public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer) => throw new NotSupportedException();
        }
    }

    public class ObjectMapperPolymorphismTests : PolymorphismTests
    {
        protected override object? Map(Input input, Type target)
        {
            return new Mapper(new AnimalResolver()).MapTo(input, target);
        }

        private sealed class AnimalResolver : IMappingResolver
        {
            public IOption<IMappable> Resolve(object obj)
            {
                if (obj is Input input)
                    return new AnimalMapping(input).Some();

                return Option<IMappable>.None();
            }
        }

        private sealed class AnimalMapping(Input input) : IMappable
        {
            public IOption<IMapping> To(Type targetType)
            {
                if (targetType != typeof(IAnimal) && targetType != typeof(Animal))
                    return Option<IMapping>.None();
                if (input.Kind != "dog")
                    throw new InvalidOperationException("Unapproved animal");

                return new MappableObject(input).To(typeof(Dog));
            }
        }
    }
}
