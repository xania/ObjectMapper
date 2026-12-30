using System;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public class CompositionTests
    {
        private sealed class Marker(string value)
        {
            public string Value { get; } = value;
        }

        private sealed class Sites
        {
            public Marker? Plain { get; set; }

            [JsonConverter(typeof(MarkerConverter), "member")]
            public Marker? Member { get; set; }

            [JsonProperty(ItemConverterType = typeof(MarkerConverter), ItemConverterParameters = new object[] { "item" })]
            public Marker[] Items { get; set; } = [];
        }

        private sealed class MarkerConverter(string? label) : JsonConverter
        {
            public override bool CanConvert(Type objectType) => label != null && objectType == typeof(Marker);

            public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
                => new Marker($"{label}:{reader.Value}");

            public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
                => throw new NotSupportedException();
        }

        private sealed class MarkerResolver(string? label) : IMappingResolver
        {
            public IOption<IMappable> Resolve(object obj)
                => label != null && obj is string text
                    ? new Candidate(typeof(Marker), new TerminalMapping(new Marker($"{label}:{text}"))).Some()
                    : Option<IMappable>.None();
        }

        private sealed class Candidate(Type target, IMapping mapping) : IMappable
        {
            public IOption<IMapping> To(Type targetType)
                => targetType == target ? mapping.Some() : Option<IMapping>.None();
        }

        [Test]
        public void JN08_01_MemberAndItemOverridesAreAvailableOnlyOnJsonSide()
        {
            var source = new { Plain = "x", Member = "x", Items = new[] { "y", "z" } };
            var reference = JsonConvert.DeserializeObject<Sites>(JsonConvert.SerializeObject(source), new MarkerConverter("type"));
            var mapped = new Mapper(new MarkerResolver("type")).MapTo<Sites>(source);

            Assert.That(reference?.Plain?.Value, Is.EqualTo("type:x"));
            Assert.That(mapped?.Plain?.Value, Is.EqualTo("type:x"));
            Assert.That(reference?.Member?.Value, Is.EqualTo("member:x"));
            Assert.That(mapped?.Member?.Value, Is.EqualTo("type:x"));
            Assert.That(Array.ConvertAll(reference!.Items, item => item.Value), Is.EqualTo(new[] { "item:y", "item:z" }));
            Assert.That(Array.ConvertAll(mapped!.Items, item => item.Value), Is.EqualTo(new[] { "type:y", "type:z" }));
        }

        private sealed class Box(Marker child)
        {
            public Marker Child { get; } = child;
        }

        private sealed class BoxResolver : IMappingResolver
        {
            public IOption<IMappable> Resolve(object obj)
            {
                if (obj is not string text)
                    return Option<IMappable>.None();

                var child = new GenericDependency { Name = "child", Value = text, TargetType = typeof(Marker) };
                var mapping = new GenericMapping(
                    values => new Box((Marker)values["child"].Value!).Some(), [child]);
                return new Candidate(typeof(Box), mapping).Some();
            }
        }

        [Test]
        public void JN09_01_EngineResolvesTypedDependencyUsingConfiguredOrder()
        {
            var mapper = new Mapper(new BoxResolver(), new MarkerResolver("local"), new MarkerResolver("parent"));
            Assert.That(mapper.MapTo<Box>("x")?.Child.Value, Is.EqualTo("local:x"));
        }

        private sealed class WrapperResolver : IMappingResolver
        {
            public int Creations { get; private set; }

            public IOption<IMappable> Resolve(object obj)
            {
                if (obj is not string text)
                    return Option<IMappable>.None();

                var next = new GenericDependency { Name = "next", Value = text, TargetType = typeof(Marker) };
                var mapping = new GenericMapping(values =>
                {
                    Creations++;
                    return values["next"].Value is Marker inner
                        ? new Marker($"wrapped:{inner.Value}").Some()
                        : Option<Marker>.None();
                }, [next]);
                return new Candidate(typeof(Marker), mapping).Some();
            }
        }

        [Test]
        public void JN09_01_OrdinarySamePairDependencyIsUnresolved()
        {
            var wrapper = new WrapperResolver();
            var mapper = new Mapper(wrapper, new MarkerResolver("base"));
            Assert.That(mapper.Map("x", typeof(Marker)).Status, Is.EqualTo(MappingResultStatus.NoMatch));
            Assert.That(wrapper.Creations, Is.EqualTo(1));
        }

        [Test]
        public void JN09_01_DecliningCandidateLeavesNextMatchUnwrapped()
        {
            AssertOrder(null, "base", "base:x");
        }

        [Test]
        public void JN10_01_IndependentListsSharingResolversStayIsolated()
        {
            var box = new BoxResolver();
            var first = new MarkerResolver("parent");
            var second = new MarkerResolver("other");
            var parent = new Mapper(box, first, second);
            var sibling = new Mapper(box, first, second);
            var local = new Mapper(new MarkerResolver("a"), new MarkerResolver("b"), box, first, second);

            Assert.That(parent.MapTo<Box>("x")?.Child.Value, Is.EqualTo("parent:x"));
            Assert.That(local.MapTo<Box>("x")?.Child.Value, Is.EqualTo("a:x"));
            Assert.That(sibling.MapTo<Box>("x")?.Child.Value, Is.EqualTo("parent:x"));
            Assert.That(parent.MapTo<Box>("x")?.Child.Value, Is.EqualTo("parent:x"));
        }

        [Test]
        public void JN10_01_FirstRegisteredMatchWinsInEitherOrder()
        {
            AssertOrder("a", "b", "a:x");
            AssertOrder("b", "a", "b:x");
        }

        private static void AssertOrder(string? first, string second, string expected)
        {
            var reference = JsonConvert.DeserializeObject<Marker>("\"x\"", new MarkerConverter(first), new MarkerConverter(second));
            var mapper = new Mapper(new MarkerResolver(first), new MarkerResolver(second));
            Assert.That(reference?.Value, Is.EqualTo(expected));
            Assert.That(mapper.MapTo<Marker>("x")?.Value, Is.EqualTo(expected));
        }
    }
}
