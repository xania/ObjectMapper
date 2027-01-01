param([Parameter(Mandatory)][string] $AssemblyPath)

$ErrorActionPreference = 'Stop'

function Get-NullableSlotCount($type) {
    # The compiler encodes annotations in preorder. Plain value types and
    # Nullable<T> wrappers do not consume slots.
    if ($type.IsByRef -or $type.IsPointer) {
        return (Get-NullableSlotCount $type.GetElementType())
    }
    $underlying = [Nullable]::GetUnderlyingType($type)
    if ($underlying) { return (Get-NullableSlotCount $underlying) }
    if ($type.IsArray) { return (1 + (Get-NullableSlotCount $type.GetElementType())) }
    if ($type.IsGenericType) {
        $count = 1
        foreach ($argument in $type.GetGenericArguments()) {
            $count += Get-NullableSlotCount $argument
        }
        return $count
    }
    if ($type.IsValueType -and !$type.IsGenericParameter) { return 0 }
    return 1
}

function Format-ApiType($type, $nullability, $nullableFlags, $nullableContext, [int] $offset = 0) {
    $suffix = if ($nullability.ReadState -eq 'Nullable' -and !$type.IsValueType) { '?' }
    if ($type.IsGenericParameter -and $nullability) {
        # Reflection reports effective nullability, which can include null for a
        # declared T. Use the compiler's annotation for the generic use instead.
        $annotation = if ($nullableFlags -is [array]) { $nullableFlags[$offset] }
            elseif ($null -ne $nullableFlags) { $nullableFlags }
            else { $nullableContext }
        $suffix = if ($annotation -eq 2) { '?' }
    }
    if ($type.HasElementType) {
        $elementInfo = $nullability.ElementType
        $elementOffset = $offset
        if ($type.IsArray) { $elementOffset++ }
        if ($type.IsByRef) { $elementInfo = $nullability }
        $element = Format-ApiType $type.GetElementType() $elementInfo $nullableFlags $nullableContext $elementOffset
        if ($type.IsByRef) {
            # Keep the existing reference-type by-ref spelling.
            if ($type.GetElementType().IsGenericParameter) { return "$element&" }
            return "$($element.TrimEnd('?'))&$suffix"
        }
        return "$element$($type.Name.Substring($type.GetElementType().Name.Length))$suffix"
    }
    $underlying = [Nullable]::GetUnderlyingType($type)
    if ($underlying) {
        return "System.Nullable<$(Format-ApiType $underlying $nullability $nullableFlags $nullableContext $offset)>"
    }
    if ($type.IsGenericType) {
        $arguments = $type.GetGenericArguments()
        $argumentOffset = $offset + 1
        $names = for ($index = 0; $index -lt $arguments.Length; $index++) {
            $argumentNullability = if ($nullability) { $nullability.GenericTypeArguments[$index] }
            Format-ApiType $arguments[$index] $argumentNullability $nullableFlags $nullableContext $argumentOffset
            $argumentOffset += Get-NullableSlotCount $arguments[$index]
        }
        $definition = $type.GetGenericTypeDefinition().FullName -creplace '`[0-9]+', ''
        return "$definition<$($names -join ', ')>$suffix"
    }
    if ($type.IsGenericParameter) { return "$($type.Name)$suffix" }
    return "$($type.FullName)$suffix"
}

function Format-AnnotatedApiType($type, $provider, $context) {
    $attribute = $provider.GetCustomAttributesData() | Where-Object {
        $_.AttributeType.FullName -ceq 'System.Runtime.CompilerServices.NullableAttribute'
    }
    $flags = $null
    if ($attribute) {
        $value = $attribute.ConstructorArguments[0].Value
        $flags = if ($value -is [byte]) { $value } else { ,@($value | ForEach-Object Value) }
    }
    $member = if ($provider -is [Reflection.ParameterInfo]) { $provider.Member } else { $provider }
    $annotationContext = $null
    while ($member) {
        $attribute = $member.GetCustomAttributesData() | Where-Object {
            $_.AttributeType.FullName -ceq 'System.Runtime.CompilerServices.NullableContextAttribute'
        }
        if ($attribute) {
            $annotationContext = $attribute.ConstructorArguments[0].Value
            break
        }
        $member = $member.DeclaringType
    }
    Format-ApiType $type ($context.Create($provider)) $flags $annotationContext
}

function Get-NullableDeclarationContext($member) {
    while ($member) {
        $attribute = $member.GetCustomAttributesData() | Where-Object {
            $_.AttributeType.FullName -ceq 'System.Runtime.CompilerServices.NullableContextAttribute'
        }
        if ($attribute) { return [byte]$attribute.ConstructorArguments[0].Value }
        $member = $member.DeclaringType
    }
    return [byte]0
}

function Get-GenericNullableFlag($parameter) {
    $attribute = $parameter.GetCustomAttributesData() | Where-Object {
        $_.AttributeType.FullName -ceq 'System.Runtime.CompilerServices.NullableAttribute'
    }
    if ($attribute) {
        $value = $attribute.ConstructorArguments[0].Value
        if ($value -is [byte]) { return $value }
        return [byte]$value[0].Value
    }
    $member = if ($parameter.DeclaringMethod) { $parameter.DeclaringMethod } else { $parameter.DeclaringType }
    return (Get-NullableDeclarationContext $member)
}

function Get-ConstraintNullableFlags($metadata, $constraint, [byte]$contextFlag, [int]$slots) {
    $flags = @($contextFlag)
    foreach ($handle in $constraint.GetCustomAttributes()) {
        $attribute = $metadata.GetCustomAttribute($handle)
        $typeHandle = if ($attribute.Constructor.Kind -eq 'MethodDefinition') {
            $metadata.GetMethodDefinition([System.Reflection.Metadata.MethodDefinitionHandle]$attribute.Constructor).GetDeclaringType()
        } elseif ($attribute.Constructor.Kind -eq 'MemberReference') {
            $metadata.GetMemberReference([System.Reflection.Metadata.MemberReferenceHandle]$attribute.Constructor).Parent
        }
        $type = if ($typeHandle.Kind -eq 'TypeDefinition') {
            $metadata.GetTypeDefinition([System.Reflection.Metadata.TypeDefinitionHandle]$typeHandle)
        } elseif ($typeHandle.Kind -eq 'TypeReference') {
            $metadata.GetTypeReference([System.Reflection.Metadata.TypeReferenceHandle]$typeHandle)
        }
        if (!$type -or $metadata.GetString($type.Name) -cne 'NullableAttribute' -or
            $metadata.GetString($type.Namespace) -cne 'System.Runtime.CompilerServices') { continue }
        $blob = $metadata.GetBlobReader($attribute.Value)
        if ($blob.ReadUInt16() -ne 1) { throw 'Invalid nullable constraint metadata.' }
        if ($blob.RemainingBytes -eq 3) { $flags = @($blob.ReadByte()) }
        else {
            $count = $blob.ReadInt32()
            if ($count -lt 1 -or $count -ne ($blob.RemainingBytes - 2)) { throw 'Invalid nullable constraint flags.' }
            $flags = @($blob.ReadBytes($count))
        }
        if ($blob.ReadUInt16() -ne 0 -or $blob.RemainingBytes -ne 0) { throw 'Invalid nullable constraint attribute.' }
        break
    }
    if ($flags.Count -eq 1) { $flags = @($flags[0]) * $slots }
    if ($flags.Count -ne $slots -or @($flags | Where-Object { $_ -notin 0,1,2 }).Count) {
        throw 'Unexpected nullable constraint annotation shape.'
    }
    return ($flags -join ',')
}

function Format-GenericParameter($parameter) {
    # GenericParameterAttributes does not encode notnull or class?; annotations
    # may be explicit on the generic parameter or inherited from its context.
    $attributes = $parameter.GenericParameterAttributes
    $annotation = Get-GenericNullableFlag $parameter
    $member = if ($parameter.DeclaringMethod) { $parameter.DeclaringMethod } else { $parameter.DeclaringType }
    $contextFlag = Get-NullableDeclarationContext $member
    $metadataParameter = $metadata.GetGenericParameter([System.Reflection.Metadata.Ecma335.MetadataTokens]::GenericParameterHandle($parameter.MetadataToken -band 0x00ffffff))
    $typeArguments = $parameter.DeclaringType.GetGenericArguments()
    $methodArguments = if ($parameter.DeclaringMethod) { $parameter.DeclaringMethod.GetGenericArguments() } else { @() }
    $constraints = @(foreach ($handle in $metadataParameter.GetConstraints()) {
        $constraint = $metadata.GetGenericParameterConstraint($handle)
        $token = [System.Reflection.Metadata.Ecma335.MetadataTokens]::GetToken($constraint.Type)
        $type = $parameter.Module.ResolveType($token, [Type[]]$typeArguments, [Type[]]$methodArguments)
        $name = Format-ApiType $type
        if ($type -eq [ValueType] -and ($attributes -band [Reflection.GenericParameterAttributes]::NotNullableValueTypeConstraint)) {
            $name
        } else {
            $flags = Get-ConstraintNullableFlags $metadata $constraint $contextFlag (Get-NullableSlotCount $type)
            "$name nullable=$flags"
        }
    })
    [Array]::Sort($constraints, [StringComparer]::Ordinal)
    $parts = @(if ($attributes -ne 'None') { "$attributes" }; $constraints)
    if (!($attributes -band [Reflection.GenericParameterAttributes]::NotNullableValueTypeConstraint)) {
        if ($attributes -band [Reflection.GenericParameterAttributes]::ReferenceTypeConstraint) { $parts += "nullable=$annotation" }
        elseif ($annotation -eq 1) { $parts += 'notnull' }
        elseif ($annotation -eq 0) { $parts += 'nullable-oblivious' }
    }
    if ($parts.Count) { return "$($parameter.Name) [$($parts -join '; ')]" }
    return $parameter.Name
}

function Format-Parameter($parameter, $context) {
    $modifiers = if ($parameter.IsOut) { 'out ' }
        elseif ($parameter.IsIn) { 'in ' }
        elseif ($parameter.IsDefined([ParamArrayAttribute], $false)) { 'params ' }
    $default = if ($parameter.IsOptional) { " = $(ConvertTo-Json -InputObject $parameter.RawDefaultValue -Compress)" }
    $type = Format-AnnotatedApiType $parameter.ParameterType $parameter $context
    return "$modifiers$type $($parameter.Name)$default"
}

$assemblyFile = (Resolve-Path -LiteralPath $AssemblyPath).Path
$assembly = [Reflection.Assembly]::LoadFile($assemblyFile)
$metadataStream = [IO.File]::OpenRead($assemblyFile)
$metadataPe = [System.Reflection.PortableExecutable.PEReader]::new($metadataStream)
$metadata = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($metadataPe)
try {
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

    $properties = $type.GetProperties($flags)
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
            " -> $(Format-AnnotatedApiType $method.ReturnType $method.ReturnParameter $context)"
        }
        $property = $properties | Where-Object { $method -in $_.GetAccessors($true) }
        $propertyIdentity = if ($property) { " property $($property.Name)" }
        "$name | $access$modifier$extension$propertyIdentity $($method.Name)$generic($arguments)$returns"
    }

    foreach ($field in $type.GetFields($flags)) {
        if (!$field.IsPublic -and ($type.IsSealed -or (!$field.IsFamily -and !$field.IsFamilyOrAssembly))) {
            continue
        }
        $value = if ($field.IsLiteral) { " = $($field.GetRawConstantValue())" }
        "$name | field [$($field.Attributes)] $($field.Name) : $(Format-AnnotatedApiType $field.FieldType $field $context)$value"
    }
}
[Array]::Sort($signatures, [StringComparer]::Ordinal)
$signatures
} finally {
    $metadataPe.Dispose()
    $metadataStream.Dispose()
}
