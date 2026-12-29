using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;

namespace Xania.ObjectMapper.Tests
{
    public class ConstructionTests
    {
        private sealed record Ticket
        {
            public Ticket() => Constructor = "empty";

            [JsonConstructor]
            public Ticket(int id, [DefaultValue("standard")] string? label = "standard")
            {
                Constructor = "typed";
                Id = id;
                Label = label;
            }

            public string Constructor { get; }
            public int Id { get; }
            public string? Label { get; }
        }

        [Test]
        public void JN04_01_JsonConstructorAndOptionalLabel()
        {
            const string json = """{"id":"7"}""";
            var plain = JsonConvert.DeserializeObject<Ticket>(json);
            Assert.That(plain?.Constructor, Is.EqualTo("typed"));
            Assert.That(plain?.Id, Is.TypeOf<int>().And.EqualTo(7));
            Assert.That(plain!.Label, Is.Null);

            var settings = new JsonSerializerSettings { DefaultValueHandling = DefaultValueHandling.Populate };
            var result = JsonConvert.DeserializeObject<Ticket>(json, settings);
            Assert.That(result?.Constructor, Is.EqualTo("typed"));
            Assert.That(result?.Id, Is.TypeOf<int>().And.EqualTo(7));
            Assert.That(result?.Label, Is.EqualTo("standard"));
        }

        private static Ticket? MapTicket(Dictionary<string, object?> source)
        {
            var type = typeof(Ticket);
            var ctor = type.GetConstructor([typeof(int), typeof(string)])!;
            var mapping = new ObjectMapping(source, type, ctor);
            Assert.That(mapping.Dependencies.Single(d => d.Name == "id").TargetType, Is.EqualTo(typeof(int)));
            return new Mapper(new Registration(source, type, mapping)).MapTo<Ticket>(source);
        }

        [Test]
        public void JN04_01_ExplicitResolverOverridesInferredConstructor()
        {
            var source = new Dictionary<string, object?> { ["id"] = "7", ["label"] = "priority" };
            Assert.That(new ObjectMapping(source, typeof(Ticket)).Ctor.GetParameters(), Is.Empty);
            var error = Assert.Throws<MappingException>(() => source.MapTo<Ticket>());
            Assert.That(error?.InnerException, Is.TypeOf<InvalidOperationException>());
            Assert.That(error?.InnerException?.Message, Is.EqualTo("read only"));

            var reference = JsonConvert.DeserializeObject<Ticket>(JsonConvert.SerializeObject(source));
            var result = MapTicket(source);
            foreach (var ticket in new[] { reference, result })
            {
                Assert.That(ticket?.Constructor, Is.EqualTo("typed"));
                Assert.That(ticket?.Id, Is.TypeOf<int>().And.EqualTo(7));
                Assert.That(ticket?.Label, Is.EqualTo("priority"));
            }
        }

        [Test]
        public void JN04_01_OmittedOptionalArgumentUsesDefaultAndExplicitNullClears()
        {
            var source = new Dictionary<string, object?> { ["id"] = "7" };
            Assert.That(MapTicket(source)?.Label, Is.EqualTo("standard"));
            source["label"] = null;
            Assert.That(MapTicket(source)?.Label, Is.Null);
            source["id"] = null;
            var error = Assert.Throws<MappingException>(() => MapTicket(source));
            Assert.That(error?.Path, Is.EqualTo("id"));
            Assert.That(error?.InnerException, Is.TypeOf<InvalidCastException>());
        }

        private sealed class Profile
        {
            public string FirstName { get; set; } = "initial";
            [JsonProperty("display_name")]
            public string DisplayName { get; set; } = "initial";
            public string PublicField = "initial";
            [JsonProperty("Alias_ID")]
            private string Code { get; set; } = "initial";
            private string Hidden { get; set; } = "secret";
            [JsonIgnore]
            public string Ignored { get; set; } = "initial";
            public string Summary => $"{Code}/{Hidden}";
        }

        [Test]
        public void JN05_01_CamelCaseAndExplicitMemberRules()
        {
            var source = new
            {
                firstName = "Ada",
                display_name = "Ada L.",
                publicField = "field",
                Alias_ID = "custom",
                hidden = "overwrite",
                ignored = "overwrite"
            };
            var resolver = new DefaultContractResolver
            {
                NamingStrategy = new CamelCaseNamingStrategy { OverrideSpecifiedNames = false }
            };
            var contract = (JsonObjectContract)resolver.ResolveContract(typeof(Profile));
            Assert.That(contract.Properties.Single(p => p.UnderlyingName == "Code").PropertyName, Is.EqualTo("Alias_ID"));
            var settings = new JsonSerializerSettings { ContractResolver = resolver };
            var reference = JsonConvert.DeserializeObject<Profile>(JsonConvert.SerializeObject(source), settings);
            Assert.That(reference?.FirstName, Is.EqualTo("Ada"));
            Assert.That(reference?.DisplayName, Is.EqualTo("Ada L."));
            Assert.That(reference?.PublicField, Is.EqualTo("field"));
            Assert.That(reference?.Summary, Is.EqualTo("custom/secret"));
            Assert.That(reference?.Ignored, Is.EqualTo("initial"));

            var mapped = source.MapTo<Profile>();
            Assert.That(mapped?.FirstName, Is.EqualTo("Ada"));
            Assert.That(mapped?.DisplayName, Is.EqualTo("initial"));
            Assert.That(mapped?.PublicField, Is.EqualTo("initial"));
            Assert.That(mapped?.Summary, Is.EqualTo("initial/secret"));
            Assert.That(mapped?.Ignored, Is.EqualTo("overwrite"));
        }

        [Test]
        public void JN05_02_SnakeCaseRequiresMoreThanCaseInsensitiveMatching()
        {
            var source = new Dictionary<string, object?> { ["first_name"] = "Ada" };
            var json = JsonConvert.SerializeObject(source);
            var settings = new JsonSerializerSettings
            {
                ContractResolver = new DefaultContractResolver { NamingStrategy = new SnakeCaseNamingStrategy() }
            };

            Assert.That(JsonConvert.DeserializeObject<Profile>(json)?.FirstName, Is.EqualTo("initial"));
            Assert.That(JsonConvert.DeserializeObject<Profile>(json, settings)?.FirstName, Is.EqualTo("Ada"));
            Assert.That(source.MapTo<Profile>()?.FirstName, Is.EqualTo("initial"));
        }

        private sealed class Product
        {
            private Product() { }
            public static Product Create() => new Product();
            public int Id { get; set; }
        }

        [Test]
        public void JN13_04_FactoryRunsOnceForNewProduct()
        {
            var calls = 0;
            Product Create()
            {
                calls++;
                return Product.Create();
            }

            var resolver = new DefaultContractResolver();
            resolver.ResolveContract(typeof(Product)).DefaultCreator = Create;
            var settings = new JsonSerializerSettings { ContractResolver = resolver };
            var source = new { id = "7" };
            var reference = JsonConvert.DeserializeObject<Product>(JsonConvert.SerializeObject(source), settings);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(reference?.Id, Is.EqualTo(7));

            calls = 0;
            var mapping = new GenericMapping(values =>
            {
                var product = Create();
                product.Id = (int)values["id"].Value!;
                return product.Some();
            }, [new GenericDependency { Name = "id", Value = source.id, TargetType = typeof(int) }]);
            var mapper = new Mapper(new Registration(source, typeof(Product), mapping));
            var mapped = mapper.MapTo<Product>(source);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(mapped?.Id, Is.EqualTo(7));
        }

        private sealed class Registration(object source, Type target, IMapping mapping) : IMappingResolver, IMappable
        {
            public IOption<IMappable> Resolve(object obj) =>
                ReferenceEquals(source, obj) ? this.Some() : Option<IMappable>.None();

            public IOption<IMapping> To(Type targetType) =>
                target == targetType ? mapping.Some() : Option<IMapping>.None();
        }
    }
}
