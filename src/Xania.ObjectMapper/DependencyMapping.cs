using System;
using System.Collections;
using System.ComponentModel;
using System.Linq;

namespace Xania.ObjectMapper
{
    internal sealed class PropertyDependency(object? value, PropertyDescriptor property, string? sourceName = null) : IDependency
    {
        public object? Value { get; } = value;
        public PropertyDescriptor Property { get; } = property;
        internal string? SourceName { get; } = sourceName;

        public string Name => Property.Name;
        public Type TargetType => Property.PropertyType;

        public void SetValue(object? instance, object? value)
        {
            var assignment = PrepareAssignment(instance, value);
            assignment();
        }

        internal Action PrepareAssignment(object? instance, object? value)
        {
            if (!Property.IsReadOnly)
                return () => Property.SetValue(instance, value);

            var collection = Property.GetValue(instance);
            if (collection == null || value is not IEnumerable enumerable)
                throw new InvalidOperationException("read only");

            var additions = (
                from object? element in enumerable
                let addMethod = TargetType.GetMethods().SingleOrDefault(method =>
                {
                    var parameters = method.GetParameters();
                    return parameters.Length == 1
                        && method.Name.Equals("Add", StringComparison.CurrentCultureIgnoreCase)
                        && (element != null
                            ? parameters[0].ParameterType.IsInstanceOfType(element)
                            : Mapper.AcceptsNull(parameters[0].ParameterType));
                })
                where addMethod != null
                select (Method: addMethod, Element: element)).ToArray();

            return () =>
            {
                foreach (var addition in additions)
                    addition.Method.Invoke(collection, new[] { addition.Element });
            };
        }

    }
}
