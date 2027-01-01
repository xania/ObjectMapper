using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public class MappingFactoryTests
    {
        private sealed class Resolver : IMappingResolver
        {
            public MappingResult<IMapping> Resolve(object obj, Type targetType)
            {
                if (obj is Candidate candidate && targetType == candidate.Target)
                    return MappingResult<IMapping>.Success(candidate.Mapping);

                if (obj is Relation relation)
                    return ResolveRelation(relation, targetType);

                return MappingResult<IMapping>.NoMatch();
            }

            private static MappingResult<IMapping> ResolveRelation(Relation relation, Type targetType)
            {
                var references = relation.Ids.Select(id => new Dictionary<string, object?> { ["Id"] = id });
                if (targetType == typeof(IEnumerable<Node>))
                    return MappingResult<IMapping>.Success(Mapping.Collection(references, targetType.GenericTypeArguments[0]));

                if (targetType == typeof(Node) && relation.Ids.Count == 1)
                    return MappingResult<IMapping>.Success(Mapping.Object(references.Single(), targetType));

                return MappingResult<IMapping>.NoMatch();
            }
        }

        private sealed class Candidate(Type target, IMapping mapping)
        {
            public Type Target { get; } = target;
            public IMapping Mapping { get; } = mapping;
        }

        private sealed class Relation(params string[] ids)
        {
            public IReadOnlyList<string> Ids { get; } = Array.AsReadOnly(ids.ToArray());
        }

        private sealed class Label(string text)
        {
            public string Text { get; } = text;
        }

        private sealed class Node(int id)
        {
            public int Id { get; } = id;
            public Label? Label { get; set; }
            public Node? Parent { get; set; }
            public IEnumerable<Node> Friends { get; set; } = [];
        }

        [Test]
        public void CustomConstructionUsesTypedAndRuntimeDependencies()
        {
            var label = new Dependency<Label>("label", new Candidate(typeof(Label), Mapping.Constant(new Label("Ada"))));
            var id = new Dependency("id", "42", typeof(int));
            var mapping = Mapping.Custom([label, id], values =>
                new Node((int)values["ID"]!) { Label = values.Get(label) });

            var node = new Mapper(new Resolver()).MapTo<Node>(new Candidate(typeof(Node), mapping));

            Assert.That(node?.Id, Is.EqualTo(42));
            Assert.That(node?.Label?.Text, Is.EqualTo("Ada"));
        }

        [Test]
        public void CustomConstructionReceivesTypedPrimitiveConstant()
        {
            var id = new Dependency<int>("id", new Candidate(typeof(int), Mapping.Constant(42)));
            var mapping = Mapping.Custom([id], values => new Node(values.Get(id)));

            var node = new Mapper(new Resolver()).MapTo<Node>(new Candidate(typeof(Node), mapping));

            Assert.That(node?.Id, Is.EqualTo(42));
        }

        private sealed class DeferredNodeMapping(IEnumerable<IDependency> dependencies) : IMapping
        {
            public IEnumerable<IDependency> Dependencies { get; } = dependencies;

            public MappingResult<object?> Create(ResolvedValues values) =>
                MappingResult<object?>.Success(new Node((int)values["id"]!));
        }

        [Test]
        public void DeferredDependenciesProvideResolvedValues()
        {
            var dependencies = new[] { 42 }.Select(id => new Dependency<int>("id", id));
            var mapping = new DeferredNodeMapping(dependencies);

            var node = new Mapper(new Resolver()).MapTo<Node>(new Candidate(typeof(Node), mapping));

            Assert.That(node?.Id, Is.EqualTo(42));
        }

        [Test]
        public void ResolvedNullIsAvailableToCustomConstruction()
        {
            var label = new Dependency<Label?>("label", new Candidate(typeof(Label), Mapping.Constant(null)));
            var mapping = Mapping.Custom([label], values => values.Get(label));

            var result = new Mapper(new Resolver()).Map(new Candidate(typeof(Label), mapping), typeof(Label));

            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.Success));
            Assert.That(result.Value, Is.Null);
        }

        [Test]
        public void MissingDependencySkipsConstruction()
        {
            var missing = new Dependency<IDisposable>("missing", new object());
            var mapping = Mapping.Custom<Node>([missing], _ => throw new AssertionException("Unexpected construction"));

            var result = new Mapper(new Resolver()).Map(new Candidate(typeof(Node), mapping), typeof(Node));

            Assert.That(result.Status, Is.EqualTo(MappingResultStatus.NoMatch));
        }

        [Test]
        public void CustomConstructionRejectsAmbiguousNames()
        {
            Assert.Throws<ArgumentException>(() => Mapping.Custom(
                [new Dependency<int>("id", "1"), new Dependency<string>("ID", "2")], _ => new Node(0)));
        }

        [Test]
        public void VertexMapsPropertiesAndSingleAndGroupedRelations()
        {
            var vertex = Mapping.Object<Node>(new Dictionary<string, object?>
            {
                ["Id"] = "7",
                ["Label"] = new { Text = "Ada" },
                ["Parent"] = new Relation("2"),
                ["Friends"] = new Relation("5", "3", "5")
            });

            var node = new Mapper(new Resolver()).MapTo<Node>(new Candidate(typeof(Node), vertex));

            Assert.That(node?.Id, Is.EqualTo(7));
            Assert.That(node?.Label?.Text, Is.EqualTo("Ada"));
            Assert.That(node?.Parent?.Id, Is.EqualTo(2));
            Assert.That(node?.Friends.Select(friend => friend.Id), Is.EqualTo(new[] { 5, 3, 5 }));
        }

        [Test]
        public void TypedCollectionResolvesArrayElementsInOrder()
        {
            var mapping = Mapping.Collection<int>(new[] { "12", "3", "12" });
            var result = new Mapper(new Resolver()).MapTo<int[]>(new Candidate(typeof(int[]), mapping));

            Assert.That(result, Is.EqualTo(new[] { 12, 3, 12 }));
        }

        [Test]
        public void DictionaryUsesRegisteredValueResolverAndKeepsDistinctKeys()
        {
            var source = new Dictionary<string, Candidate?>
            {
                ["scores"] = new Candidate(typeof(int?), Mapping.Constant(2)),
                ["Scores"] = null
            };

            var result = new Mapper(new Resolver()).MapTo<Dictionary<string, int?>>(source);

            Assert.That(result!.Keys, Is.EquivalentTo(new[] { "scores", "Scores" }));
            Assert.That(result["scores"], Is.EqualTo(2));
            Assert.That(result["Scores"], Is.Null);
        }
    }
}
