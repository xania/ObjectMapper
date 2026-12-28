using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    internal static class MapperJsonAdapter
    {
        public static T? Read<T>(string json)
        {
            return Unwrap(JToken.Parse(json)).MapTo<T>();
        }

        private static object? Unwrap(JToken token)
        {
            return token switch
            {
                JObject obj => obj.Properties().ToDictionary(p => p.Name, p => Unwrap(p.Value)),
                JArray array => array.Select(Unwrap).ToArray(),
                JValue value => value.Value,
                _ => throw new JsonSerializationException($"Unexpected token {token.Type}")
            };
        }

        public static string Write<TWire>(object source)
        {
            return JsonConvert.SerializeObject(source.MapTo<TWire>());
        }
    }

    public abstract class JsonRoundTripTests
    {
        protected abstract T? Read<T>(string json);
        protected abstract string Write<TWire>(object source);

        [Test]
        public void JN03_02_ObjectPreservesNameInBothDirections()
        {
            const string json = """{"Name":"Ada"}""";
            var person = Read<Named>(json);
            Assert.That(person?.Name, Is.EqualTo("Ada"));
            Assert.That(Write<WireName>(person!), Is.EqualTo(json));

            var output = Write<WireName>(new Named { Name = "Grace" });
            Assert.That(output, Is.EqualTo("""{"Name":"Grace"}"""));
            Assert.That(Read<Named>(output)?.Name, Is.EqualTo("Grace"));
        }

        [Test]
        public void JN03_02_ArrayPreservesNamesAndOrderInBothDirections()
        {
            const string json = """[{"Name":"Ada"},{"Name":"Grace"}]""";
            var people = Read<Named[]>(json);
            Assert.That(people?.Select(p => p.Name), Is.EqualTo(new[] { "Ada", "Grace" }));
            Assert.That(Write<WireName[]>(people!), Is.EqualTo(json));

            var output = Write<WireName[]>(new[] { new Named { Name = "Grace" }, new Named { Name = "Ada" } });
            Assert.That(output, Is.EqualTo("""[{"Name":"Grace"},{"Name":"Ada"}]"""));
            Assert.That(Read<Named[]>(output)?.Select(p => p.Name), Is.EqualTo(new[] { "Grace", "Ada" }));
        }

        protected const string WithExtra = """{"Name":"Ada","extra":"keep"}""";

        [Test]
        public void JN12_02_DefaultIgnoresUnknownMember()
        {
            var person = Read<Named>(WithExtra);
            Assert.That(person?.Name, Is.EqualTo("Ada"));
            Assert.That(Write<WireName>(person!), Is.EqualTo("""{"Name":"Ada"}"""));
        }

        [Test]
        public void JN12_03_IncludesEnabledMember()
        {
            var source = new Conditional { Detail = "visible", Enabled = true };
            Assert.That(Write<DetailOnly>(source), Is.EqualTo("""{"Detail":"visible"}"""));
        }

        protected class Named
        {
            public string? Name { get; set; }
        }

        protected class WireName
        {
            public string? Name { get; set; }
        }

        protected class Extensible : Named
        {
            [JsonExtensionData]
            public IDictionary<string, JToken> Extras { get; } = new Dictionary<string, JToken>();

            [JsonIgnore]
            public int Calls { get; private set; }

            [JsonIgnore]
            public string? NameAtCallback { get; private set; }

            [OnDeserialized]
            private void AfterRead(StreamingContext context)
            {
                Calls++;
                NameAtCallback = Name;
            }
        }

        protected class DetailOnly
        {
            public string? Detail { get; set; }
        }

        protected class Conditional
        {
            [JsonIgnore]
            public bool Enabled { get; set; }
            public string? Detail { get; set; }
            public bool ShouldSerializeDetail() => Enabled;
        }
    }

    public class JsonNetRoundTripTests : JsonRoundTripTests
    {
        protected override T? Read<T>(string json) where T : default => JsonConvert.DeserializeObject<T>(json);
        protected override string Write<TWire>(object source) => JsonConvert.SerializeObject(source);

        [Test]
        public void JN12_01_CapturesExtraAndCallsBackAfterBinding()
        {
            var person = Read<Extensible>(WithExtra)!;
            Assert.That(person.Calls, Is.EqualTo(1));
            Assert.That(person.NameAtCallback, Is.EqualTo("Ada"));
            Assert.That((string?)person.Extras["extra"], Is.EqualTo("keep"));
            Assert.That(JToken.DeepEquals(JToken.Parse(Write<WireName>(person)), JToken.Parse(WithExtra)), Is.True);
        }

        [Test]
        public void JN12_02_StrictPolicyRejectsUnknownMember()
        {
            var settings = new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error };
            Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject<Named>(WithExtra, settings));
        }

        [Test]
        public void JN12_03_OmitsDisabledMember()
        {
            Assert.That(Write<DetailOnly>(new Conditional { Detail = "hidden" }), Is.EqualTo("{}"));
        }
    }

    public class ObjectMapperRoundTripTests : JsonRoundTripTests
    {
        protected override T? Read<T>(string json) where T : default => MapperJsonAdapter.Read<T>(json);
        protected override string Write<TWire>(object source) => MapperJsonAdapter.Write<TWire>(source);

        [Test]
        public void JN12_01_UnmatchedKeyIsDroppedAndCallbackDoesNotRun()
        {
            var person = Read<Extensible>(WithExtra)!;
            Assert.That(person.Name, Is.EqualTo("Ada"));
            Assert.That(person.Extras, Is.Empty);
            Assert.That(person.Calls, Is.Zero);
            Assert.That(Write<WireName>(person), Is.EqualTo("""{"Name":"Ada"}"""));
        }

        [Test]
        public void JN12_03_ProjectionCopiesDisabledMember()
        {
            Assert.That(Write<DetailOnly>(new Conditional { Detail = "hidden" }), Is.EqualTo("""{"Detail":"hidden"}"""));
        }

        [Test]
        public void JN14_01_StreamEscapesQuoteAndReadsValuesInOrder()
        {
            using var output = new StringWriter();
            using (var writer = new JsonTextWriter(output))
            {
                writer.WriteStartArray();
                writer.WriteValue("a\"b");
                writer.WriteValue("end");
                writer.WriteEndArray();
            }
            Assert.That(output.ToString(), Is.EqualTo("""["a\"b","end"]"""));

            using var reader = new JsonTextReader(new StringReader(output.ToString()));
            Assert.That(reader.Read(), Is.True);
            Assert.That(reader.TokenType, Is.EqualTo(JsonToken.StartArray));
            Assert.That(reader.ReadAsString(), Is.EqualTo("a\"b"));
            Assert.That(reader.ReadAsString(), Is.EqualTo("end"));
            Assert.That(reader.Read(), Is.True);
            Assert.That(reader.TokenType, Is.EqualTo(JsonToken.EndArray));
            Assert.That(reader.Read(), Is.False);
        }
    }
}
