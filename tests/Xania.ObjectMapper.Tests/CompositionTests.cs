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

        private sealed class TypeOnlySites
        {
            public Marker? Plain { get; set; }

            public Marker? Member { get; set; }

            public Marker[] Items { get; set; } = [];
        }

        private sealed class MarkerResolver(string? label) : IMappingResolver
        {
            public MappingResult<IMapping> Resolve(object obj, Type targetType)
                => targetType == typeof(Marker) && label != null && obj is string text
                    ? MappingResult<IMapping>.Success(Mapping.Constant(new Marker($"{label}:{text}")))
                    : MappingResult<IMapping>.NoMatch();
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

        [TestCase("y", "z", TestName = "JN08_01_TypeResolverMapsNonOverlappingItemsInOrder")]
        [TestCase("x", "y", TestName = "JN08_02_TypeResolverMapsOverlappingItemsInOrder")]
        [TestCase("x", "x", TestName = "TypeResolverPreservesRepeatedCollectionItems")]
        public void TypeResolverMapsItemsInOrder(string first, string second)
        {
            var source = new { Plain = "x", Member = "x", Items = new[] { first, second } };
            var mapper = new Mapper(new MarkerResolver("type"));
            var mapped = mapper.MapTo<TypeOnlySites>(source);

            Assert.That(mapped?.Plain?.Value, Is.EqualTo("type:x"));
            Assert.That(mapped?.Member?.Value, Is.EqualTo("type:x"));
            Assert.That(Array.ConvertAll(mapped!.Items, item => item.Value), Is.EqualTo(new[] { $"type:{first}", $"type:{second}" }));
        }

        private class Box(Marker child)
        {
            public Marker Child { get; } = child;
        }

        private sealed class BoxResolver : IMappingResolver
        {
            public MappingResult<IMapping> Resolve(object obj, Type targetType)
            {
                if (targetType != typeof(Box) || obj is not string text)
                    return MappingResult<IMapping>.NoMatch();

                var child = new Dependency<Marker>("child", text);
                var mapping = Mapping.Custom([child], values => new Box(values.Get(child)));
                return MappingResult<IMapping>.Success(mapping);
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
            public MappingResult<IMapping> Resolve(object obj, Type targetType)
            {
                if (targetType != typeof(Marker) || obj is not string text)
                    return MappingResult<IMapping>.NoMatch();

                var next = new Dependency<Marker>("next", text);
                var mapping = Mapping.Custom([next], values => new Marker($"wrapped:{values.Get(next).Value}"));
                return MappingResult<IMapping>.Success(mapping);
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

        private sealed class WrappedBox(Box inner) : Box(inner.Child)
        {
            public Box Inner { get; } = inner;
        }

        private sealed class BoxWrapperResolver(bool accepts) : IMappingResolver
        {
            public MappingResult<IMapping> Resolve(object obj, Type targetType)
            {
                if (!accepts || targetType != typeof(Box) || obj is not string)
                    return MappingResult<IMapping>.NoMatch();

                var next = Dependency<Box>.NextMatch("inner", obj);
                return MappingResult<IMapping>.Success(Mapping.Custom([next], values => new WrappedBox(values.Get(next))));
            }
        }

        [Test]
        public void JN09_01_NextMatchWrapsOncePerRequestAndRetainsLocalDependencies()
        {
            var parent = new Mapper(new BoxResolver(), new MarkerResolver("parent"));
            var child = parent.CreateScope(new BoxWrapperResolver(false), new BoxWrapperResolver(true), new MarkerResolver("local"));

            var first = child.MapTo<Box>("x") as WrappedBox;
            var second = child.MapTo<Box>("x") as WrappedBox;

            Assert.That(first?.Inner, Is.TypeOf<Box>());
            Assert.That(first!.Inner.Child.Value, Is.EqualTo("local:x"));
            Assert.That(second?.Inner, Is.TypeOf<Box>());
            Assert.That(second!.Inner.Child.Value, Is.EqualTo("local:x"));
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(second.Inner, Is.Not.SameAs(first.Inner));
        }

        [Test]
        public void JN09_01_DecliningBoxWrapperLeavesParentBoxUnwrapped()
        {
            var parent = new Mapper(new BoxResolver(), new MarkerResolver("parent"));
            var child = parent.CreateScope(new BoxWrapperResolver(false), new MarkerResolver("local"));

            var result = child.MapTo<Box>("x");

            Assert.That(result, Is.TypeOf<Box>());
            Assert.That(result!.Child.Value, Is.EqualTo("local:x"));
        }

        [Test]
        public void JN09_01_NextMatchPropagatesFailure()
        {
            var error = new MappingException(typeof(string), typeof(Box), "Parent mapping failed.");
            var parent = Mapper.FromResolvers((_, _) => MappingResult<IMapping>.Failure(error), new BoxResolver().Resolve);
            var child = parent.CreateScope(new BoxWrapperResolver(true), new MarkerResolver("local"));

            var result = child.Map<Box>("x");

            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(result.Error, Is.SameAs(error));
        }

        private sealed class BoxTarget
        {
            public string Name { get; set; } = "kept";
            public Box? Box { get; set; }
        }

        [Test]
        public void NextMatchDuringPopulatePreservesSelectedUpdateAndScopeRules()
        {
            var parent = new Mapper(new BoxResolver(), new MarkerResolver("parent"));
            var child = parent.CreateScope(new BoxWrapperResolver(true), new MarkerResolver("local"));
            var destination = new BoxTarget();
            var result = child.Populate(new { Box = "x" }, destination);

            Assert.That(result.Value, Is.SameAs(destination));
            Assert.That(destination.Box, Is.TypeOf<WrappedBox>());
            Assert.That(destination.Box!.Child.Value, Is.EqualTo("local:x"));
            Assert.That(destination.Name, Is.EqualTo("kept"));
        }

        [Test]
        public void NextMatchFailureDuringPopulateUsesInputPathAndLeavesDestinationUnchanged()
        {
            var cause = new FormatException("Bad box");
            var error = new MappingException(typeof(string), typeof(Box), "Parent mapping failed.", cause);
            var parent = Mapper.FromResolvers((_, type) => type == typeof(Box)
                ? MappingResult<IMapping>.Failure(error) : MappingResult<IMapping>.NoMatch());
            var child = parent.CreateScope(new BoxWrapperResolver(true));
            var old = new Box(new Marker("old"));
            var destination = new BoxTarget { Box = old };
            var result = child.Populate(new { Name = "new", Box = "x" }, destination);

            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(result.Error?.Path, Is.EqualTo("Box"));
            Assert.That(result.Error?.InnerException, Is.SameAs(cause));
            Assert.That(destination.Name, Is.EqualTo("kept"));
            Assert.That(destination.Box, Is.SameAs(old));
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
                (_, _) => MappingResult<IMapping>.NoMatch(),
                (_, targetType) => MappingResult<IMapping>.Failure(new MappingException(typeof(string), targetType, error.Message, error)),
                (_, _) => MappingResult<IMapping>.Success(Mapping.Constant("unexpected")));

            var result = mapper.Map<string>("source");

            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Failure));
            Assert.That(result.Error?.InnerException, Is.SameAs(error));
        }

        [Test]
        public void FirstAcceptedResolverPreventsLaterResolution()
        {
            var mapper = Mapper.FromResolvers(
                (_, _) => MappingResult<IMapping>.Success(Mapping.Constant("first")),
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

            Func<object, Type, MappingResult<IMapping>>[] delegates = [(_, _) => MappingResult<IMapping>.Success(Mapping.Constant("custom"))];
            var custom = Mapper.FromResolvers(delegates);
            delegates[0] = (_, _) => MappingResult<IMapping>.Success(Mapping.Constant("updated"));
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
