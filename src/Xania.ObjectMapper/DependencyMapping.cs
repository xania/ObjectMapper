using System;
using System.Collections;
using System.ComponentModel;
using System.Linq;

namespace Xania.ObjectMapper
{
    public class PropertyDependency : IDependency
    {
        public object? Value { get; set; }
        public PropertyDescriptor Property { get; set; } = null!;
        internal string? SourceName { get; set; }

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

        public object? Item1 => Value;
        public Type Item2 => TargetType;
    }
}
