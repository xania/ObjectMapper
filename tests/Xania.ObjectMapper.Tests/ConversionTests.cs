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
