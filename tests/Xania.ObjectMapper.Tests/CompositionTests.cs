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
            public IOption<IMapping> Resolve(object obj, Type targetType)
                => targetType == typeof(Marker) && label != null && obj is string text
                    ? Mapping.Constant(new Marker($"{label}:{text}")).Some()
                    : Option<IMapping>.None();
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
            public IOption<IMapping> Resolve(object obj, Type targetType)
            {
                if (targetType != typeof(Box) || obj is not string text)
                    return Option<IMapping>.None();

                var child = new GenericDependency { Name = "child", Value = text, TargetType = typeof(Marker) };
                var mapping = new GenericMapping(
                    values => new Box((Marker)values["child"].Value!).Some(), [child]);
                return mapping.Some();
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
            public IOption<IMapping> Resolve(object obj, Type targetType)
            {
                if (targetType != typeof(Marker) || obj is not string text)
                    return Option<IMapping>.None();

                var next = new GenericDependency { Name = "next", Value = text, TargetType = typeof(Marker) };
                var mapping = new GenericMapping(values =>
                {
                    return values["next"].Value is Marker inner
                        ? new Marker($"wrapped:{inner.Value}").Some()
                        : Option<Marker>.None();
                }, [next]);
                return mapping.Some();
            }
        }

        [Test]
        public void JN09_01_OrdinarySamePairDependencyIsUnresolved()
        {
            var wrapper = new WrapperResolver();
            var mapper = new Mapper(wrapper, new MarkerResolver("base"));
            Assert.That(mapper.Map("x", typeof(Marker)).Status, Is.EqualTo(MappingResultStatus.NoMatch));
        }

        [Test]
        public void JN09_01_DecliningCandidateLeavesNextMatchUnwrapped()
        {
            AssertOrder(null, "base", "base:x");
        }

        [Test]
        public void JN10_01_ChildScopesKeepTheirRegistrationOrderAndDoNotAffectSiblings()
        {
            var box = new BoxResolver();
            var first = new MarkerResolver("parent");
            var second = new MarkerResolver("other");
            var parent = new Mapper(box, first, second);
            IMappingResolver[] localRules = [new MarkerResolver("a"), new MarkerResolver("b")];
            var local = parent.CreateScope(localRules);
            var sibling = parent.CreateScope();

            Assert.That(parent.MapTo<Box>("x")?.Child.Value, Is.EqualTo("parent:x"));
            Assert.That(local.MapTo<Box>("x")?.Child.Value, Is.EqualTo("a:x"));
            Assert.That(sibling.MapTo<Box>("x")?.Child.Value, Is.EqualTo("parent:x"));
            Assert.That(parent.MapTo<Box>("x")?.Child.Value, Is.EqualTo("parent:x"));

            Array.Reverse(localRules);
            var reversed = parent.CreateScope(localRules);

            Assert.That(reversed.MapTo<Box>("x")?.Child.Value, Is.EqualTo("b:x"));
            Assert.That(local.MapTo<Box>("x")?.Child.Value, Is.EqualTo("a:x"));
            Assert.That(sibling.MapTo<Box>("x")?.Child.Value, Is.EqualTo("parent:x"));
            Assert.That(parent.MapTo<Box>("x")?.Child.Value, Is.EqualTo("parent:x"));
        }

        [TestCase("parent", "other")]
        [TestCase("other", "parent")]
        public void JN10_01_DecliningScopesFallBackToTheNearestAcceptingAncestor(string first, string second)
        {
            var root = new Mapper(new BoxResolver(), new MarkerResolver(first), new MarkerResolver(second));
            var local = root.CreateScope(new MarkerResolver("a"), new MarkerResolver("b"));
            var declining = root.CreateScope(new MarkerResolver(null), new MarkerResolver(null));
            var grandchild = local.CreateScope(new MarkerResolver(null));

            Assert.That(root.MapTo<Box>("x")?.Child.Value, Is.EqualTo($"{first}:x"));
            Assert.That(declining.MapTo<Box>("x")?.Child.Value, Is.EqualTo($"{first}:x"));
            Assert.That(declining.CreateScope().MapTo<Box>("x")?.Child.Value, Is.EqualTo($"{first}:x"));
            Assert.That(local.MapTo<Box>("x")?.Child.Value, Is.EqualTo("a:x"));
            Assert.That(grandchild.MapTo<Box>("x")?.Child.Value, Is.EqualTo("a:x"));
        }

        [Test]
        public void JN10_01_FirstRegisteredMatchWinsInEitherOrder()
        {
            AssertOrder("a", "b", "a:x");
            AssertOrder("b", "a", "b:x");
        }

        [Test]
        public void ResolverFailureStopsResolution()
        {
            var error = new InvalidOperationException("Resolver failed.");
            var mapper = Mapper.FromResolvers(
                (_, _) => Option<IMapping>.None(),
                (_, _) => throw error,
                (_, _) => Mapping.Constant("unexpected").Some());

            var result = mapper.Map<string>("source");

            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(result.Error?.InnerException, Is.SameAs(error));
        }

        [Test]
        public void FirstAcceptedResolverPreventsLaterResolution()
        {
            var mapper = Mapper.FromResolvers(
                (_, _) => Mapping.Constant("first").Some(),
                (_, _) => throw new AssertionException("Unexpected resolution."));

            Assert.That(mapper.MapTo<string>("source"), Is.EqualTo("first"));
        }

        [Test]
        public void RegistrationArraysAreSnapshottedForEachMapper()
        {
            IMappingResolver[] registrations = [new MarkerResolver("original")];
            var original = new Mapper(registrations);
            registrations[0] = new MarkerResolver("updated");
            var updated = new Mapper(registrations);

            Func<object, Type, IOption<IMapping>>[] delegates = [(_, _) => Mapping.Constant("custom").Some()];
            var custom = Mapper.FromResolvers(delegates);
            delegates[0] = (_, _) => Mapping.Constant("updated").Some();
            var other = Mapper.FromResolvers(delegates);

            Assert.That(original.MapTo<Marker>("x")?.Value, Is.EqualTo("original:x"));
            Assert.That(updated.MapTo<Marker>("x")?.Value, Is.EqualTo("updated:x"));
            Assert.That(custom.MapTo<string>("x"), Is.EqualTo("custom"));
            Assert.That(other.MapTo<string>("x"), Is.EqualTo("updated"));
            Assert.That(Mapper.Default.MapTo<string>("x"), Is.EqualTo("x"));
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
