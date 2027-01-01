using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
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

            var interfaces = TargetType.GetInterfaces().Concat(new[] { TargetType });
            var collectionInterfaces = interfaces.Where(type => type.IsGenericType &&
                type.GetGenericTypeDefinition() == typeof(ICollection<>)).Distinct().ToArray();
            var addMethods = collectionInterfaces.Select(type => type.GetMethod("Add")!).ToArray();
            if (addMethods.Length == 0)
                addMethods = TargetType.GetMethods().Where(method => method.Name == "Add" &&
                    method.GetParameters().Length == 1).ToArray();

            var additions = enumerable.Cast<object?>().Select(element =>
            {
                var matches = addMethods.Where(method => AcceptsElement(method, element)).Distinct().ToArray();
                if (matches.Length != 1)
                    throw new InvalidOperationException($"The selected collection member {Name} has no unique compatible Add method.");
                var method = matches[0];
                var contract = method.DeclaringType;
                if (contract != null && contract.IsInterface && contract.IsGenericType &&
                    contract.GetGenericTypeDefinition() == typeof(ICollection<>) &&
                    (bool)contract.GetProperty("IsReadOnly")!.GetValue(collection)!)
                    throw new InvalidOperationException($"The selected collection member {Name} is read-only.");
                return (Method: method, Element: element);
            }).ToArray();

            return () =>
            {
                foreach (var addition in additions)
                    addition.Method.Invoke(collection, new[] { addition.Element });
            };
        }

        private static bool AcceptsElement(MethodInfo method, object? element)
        {
            var parameter = method.GetParameters()[0].ParameterType;
            return element != null ? parameter.IsInstanceOfType(element) : Mapper.AcceptsNull(parameter);
        }

    }
}
