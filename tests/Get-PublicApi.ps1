param([Parameter(Mandatory)][string] $AssemblyPath)

$ErrorActionPreference = 'Stop'

function Format-ApiType($type, $nullability) {
    $suffix = if ($nullability.ReadState -eq 'Nullable' -and !$type.IsValueType) { '?' }
    if ($type.HasElementType) {
        $element = Format-ApiType $type.GetElementType() $nullability.ElementType
        return "$element$($type.Name.Substring($type.GetElementType().Name.Length))$suffix"
    }
    if ($type.IsGenericType) {
        $arguments = $type.GetGenericArguments()
        $names = for ($index = 0; $index -lt $arguments.Length; $index++) {
            $argumentNullability = if ($nullability) { $nullability.GenericTypeArguments[$index] }
            Format-ApiType $arguments[$index] $argumentNullability
        }
        $definition = $type.GetGenericTypeDefinition().FullName -creplace '`[0-9]+', ''
        return "$definition<$($names -join ', ')>$suffix"
    }
    if ($type.IsGenericParameter) { return "$($type.Name)$suffix" }
    return "$($type.FullName)$suffix"
}

function Format-GenericParameter($parameter) {
    $constraints = $parameter.GetGenericParameterConstraints() | ForEach-Object { Format-ApiType $_ }
    $attributes = $parameter.GenericParameterAttributes
    if ($attributes -ne 'None' -or $constraints) {
        return "$($parameter.Name) [$attributes; $($constraints -join ', ')]"
    }
    return $parameter.Name
}

function Format-Parameter($parameter, $context) {
    $modifiers = if ($parameter.IsOut) { 'out ' }
        elseif ($parameter.IsIn) { 'in ' }
        elseif ($parameter.IsDefined([ParamArrayAttribute], $false)) { 'params ' }
    $default = if ($parameter.IsOptional) { " = $(ConvertTo-Json -InputObject $parameter.RawDefaultValue -Compress)" }
    $type = Format-ApiType $parameter.ParameterType ($context.Create($parameter))
    return "$modifiers$type $($parameter.Name)$default"
}

$assembly = [Reflection.Assembly]::LoadFile((Resolve-Path -LiteralPath $AssemblyPath).Path)
$context = [Reflection.NullabilityInfoContext]::new()
$flags = [Reflection.BindingFlags]'Public, NonPublic, Instance, Static, DeclaredOnly'
function Get-ApiType($type) {
    $type
    foreach ($nested in $type.GetNestedTypes([Reflection.BindingFlags]'Public, NonPublic')) {
        if ($nested.IsNestedPublic -or
            (!$type.IsSealed -and ($nested.IsNestedFamily -or $nested.IsNestedFamORAssem))) {
            Get-ApiType $nested
        }
    }
}

$signatures = foreach ($type in $assembly.GetExportedTypes() | Where-Object { !$_.IsNested } | ForEach-Object { Get-ApiType $_ }) {
    $name = Format-ApiType $type
    $kind = if ($type.IsInterface) { 'interface' }
        elseif ($type.IsEnum) { 'enum' }
        elseif ($type.IsValueType) { 'struct' }
        elseif ($type.IsSealed -and $type.IsAbstract) { 'static class' }
        elseif ($type.IsSealed) { 'sealed class' }
        elseif ($type.IsAbstract) { 'abstract class' }
        else { 'class' }
    $inheritedInterfaces = if ($type.BaseType) { $type.BaseType.GetInterfaces() }
    $parentTypes = @($type.BaseType; $type.GetInterfaces() | Where-Object { $_ -notin $inheritedInterfaces }) |
        Where-Object { $_ -and $_ -ne [object] } |
        ForEach-Object { Format-ApiType $_ } | Sort-Object -CaseSensitive
    $parents = if ($parentTypes) { " : $($parentTypes -join ', ')" }
    $parameters = if ($type.IsGenericTypeDefinition) {
        $descriptions = $type.GetGenericArguments() | ForEach-Object { Format-GenericParameter $_ }
        if ($descriptions -join ', ' -cne ($type.GetGenericArguments().Name -join ', ')) {
            " [$($descriptions -join ', ')]"
        }
    }
    $visibility = if ($type.IsNestedFamily) { 'protected ' }
        elseif ($type.IsNestedFamORAssem) { 'protected internal ' }
    "$visibility$kind $name$parameters$parents"

    foreach ($method in @($type.GetConstructors($flags); $type.GetMethods($flags))) {
        if (!$method.IsPublic -and ($type.IsSealed -or (!$method.IsFamily -and !$method.IsFamilyOrAssembly))) {
            continue
        }
        $access = if ($method.IsPublic) { 'public' } else { 'protected' }
        $modifier = if ($method.IsStatic) { ' static' }
            elseif ($method.IsAbstract) { ' abstract' }
            elseif ($method.IsVirtual -and !$method.IsFinal) { ' virtual' }
        $extension = if ($method.IsDefined([Runtime.CompilerServices.ExtensionAttribute], $false)) { ' extension' }
        $generic = if ($method.IsGenericMethod) {
            "<$(($method.GetGenericArguments() | ForEach-Object { Format-GenericParameter $_ }) -join ', ')>"
        }
        $arguments = ($method.GetParameters() | ForEach-Object { Format-Parameter $_ $context }) -join ', '
        $returns = if (!$method.IsConstructor) {
            " -> $(Format-ApiType $method.ReturnType ($context.Create($method.ReturnParameter)))"
        }
        "$name | $access$modifier$extension $($method.Name)$generic($arguments)$returns"
    }

    foreach ($field in $type.GetFields($flags)) {
        if (!$field.IsPublic -and ($type.IsSealed -or (!$field.IsFamily -and !$field.IsFamilyOrAssembly))) {
            continue
        }
        $value = if ($field.IsLiteral) { " = $($field.GetRawConstantValue())" }
        "$name | field [$($field.Attributes)] $($field.Name) : $(Format-ApiType $field.FieldType ($context.Create($field)))$value"
    }
}
[Array]::Sort($signatures, [StringComparer]::Ordinal)
$signatures
