using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public abstract class ReferenceTests
    {
        protected sealed class Node
        {
            public Node? Left { get; set; }
            public Node? Right { get; set; }
            public Node? Parent { get; set; }
            public int Value { get; set; }
        }

        protected static Node CreateCycle()
        {
            var child = new Node { Value = 7 };
            var root = new Node { Left = child, Right = child };
            child.Parent = root;
            return root;
        }

        protected abstract Node? Map(object source);

        [Test]
        public void JN11_01_SharedChildPointsBackToMappedRoot()
        {
            var source = CreateCycle();
            var result = Map(source);
            Assert.That(result, Is.Not.SameAs(source));
            Assert.That(result?.Left?.Value, Is.EqualTo(7));
            Assert.That(result?.Left, Is.Not.SameAs(source.Left));
            Assert.That(result?.Right, Is.SameAs(result?.Left));
            Assert.That(result?.Left?.Parent, Is.SameAs(result));
        }

        protected Node? MapEqualChildren()
        {
            var source = new { Left = new { Value = 7 }, Right = new { Value = 7 } };
            Assert.That(source.Left, Is.EqualTo(source.Right));
            Assert.That(source.Left, Is.Not.SameAs(source.Right));
            var result = Map(source);
            Assert.That(result?.Left?.Value, Is.EqualTo(7));
            Assert.That(result?.Right?.Value, Is.EqualTo(7));
            return result;
        }
    }

    public class JsonNetReferenceTests : ReferenceTests
    {
        protected override Node? Map(object source)
        {
            var settings = new JsonSerializerSettings { PreserveReferencesHandling = PreserveReferencesHandling.Objects };
            return JsonConvert.DeserializeObject<Node>(JsonConvert.SerializeObject(source, settings), settings);
        }

        [Test]
        public void JN11_02_IgnoreOmitsBackEdgeOnly()
        {
            var settings = new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Ignore };
            var json = JObject.Parse(JsonConvert.SerializeObject(CreateCycle(), settings));
            foreach (var name in new[] { "Left", "Right" })
            {
                Assert.That((int?)json[name]?["Value"], Is.EqualTo(7));
                Assert.That(json[name]?["Parent"], Is.Null);
            }
        }

        [Test]
        public void JN11_03_ErrorRejectsCycle()
        {
            var settings = new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Error };
            Assert.Throws<JsonSerializationException>(() => JsonConvert.SerializeObject(CreateCycle(), settings));
        }

        [Test]
        public void JN11_04_EqualChildrenRemainDistinct()
        {
            var result = MapEqualChildren();
            Assert.That(result?.Right, Is.Not.SameAs(result?.Left));
        }
    }

    public class ObjectMapperReferenceTests : ReferenceTests
    {
        protected override Node? Map(object source) => source.MapTo<Node>();

        [Test]
        public void JN11_04_EqualChildrenRemainDistinct()
        {
            var result = MapEqualChildren();
            Assert.That(result?.Right, Is.Not.SameAs(result?.Left));
        }
    }
}
