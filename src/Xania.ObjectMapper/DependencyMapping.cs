using System;
using System.Collections;
using System.ComponentModel;
using System.Linq;

namespace Xania.ObjectMapper
{
    internal sealed class PropertyDependency(object? value, PropertyDescriptor property) : IDependency
    {
        public object? Value { get; } = value;
        public PropertyDescriptor Property { get; } = property;

        public string Name => Property.Name;
        public Type TargetType => Property.PropertyType;

        public void SetValue(object? instance, object? value)
        {
            if (Property.IsReadOnly)
            {
                var collection = Property.GetValue(instance);
                if (collection != null && value is IEnumerable enumerable)
                {
                    foreach (var element in enumerable)
                    {
                        var elementType = element.GetType();
                        var addMethods =
                            from m in TargetType.GetMethods()
                            let parameters = m.GetParameters()
                                .SingleOrDefault(p => p.ParameterType.IsAssignableFrom(elementType))
                            where parameters != null &&
                                  m.Name.Equals("Add", StringComparison.CurrentCultureIgnoreCase)
                            select m
                            ;
                        var addMethod = addMethods.SingleOrDefault();
                        if (addMethod != null)
                        {
                            addMethod.Invoke(collection, new[] { element });
                        }
                    }
                }
                else
                    throw new InvalidOperationException("read only");
            }
            else
            {
                Property.SetValue(instance, value);
            }
        }

    }
}
