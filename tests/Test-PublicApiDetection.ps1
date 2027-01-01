param([Parameter(Mandatory)][string] $OutputDirectory)

$ErrorActionPreference = 'Stop'
$assembly = Join-Path $OutputDirectory 'PublicApiFixture.dll'
$baseline = Join-Path $OutputDirectory 'PublicApiFixture.txt'
Add-Type -OutputAssembly $assembly -TypeDefinition @'
#nullable enable
namespace ApiFixture
{
    public class Contract
    {
        public void Added() { }
        public void Changed(long value) { }
        public string get_Source() => "";
        public string Name => "";
        public T Get<T>(System.Func<int, T> factory) => factory(0);
        public T? GetOptional<T>(System.Func<T, T?> factory, T value) => factory(value);

        protected class Nested
        {
            internal Nested() { }

            public sealed class Visible
            {
                internal Visible() { }
            }
        }

        private protected class Hidden { }
    }
}
'@

$reviewed = @(
    'class ApiFixture.Contract'
    'ApiFixture.Contract | public .ctor()'
    'ApiFixture.Contract | public Added() -> System.Void'
    'ApiFixture.Contract | public Changed(System.Int64 value) -> System.Void'
    'ApiFixture.Contract | public get_Source() -> System.String'
    'ApiFixture.Contract | public property Name get_Name() -> System.String'
    'ApiFixture.Contract | public Get<T>(System.Func<System.Int32, T> factory) -> T'
    'ApiFixture.Contract | public GetOptional<T>(System.Func<T, T?> factory, T value) -> T?'
    'protected class ApiFixture.Contract+Nested'
    'sealed class ApiFixture.Contract+Nested+Visible'
)
$reviewed | Set-Content -LiteralPath $baseline
& "$PSScriptRoot/Test-PublicApi.ps1" -AssemblyPath $assembly -BaselinePath $baseline

$cases = @(
    @{
        Name = 'addition'
        Baseline = $reviewed | Where-Object { $_ -cnotlike '* Added()*' }
        Diagnostics = @('Added ApiFixture.Contract | public Added() -> System.Void')
    }
    @{
        Name = 'removal'
        Baseline = $reviewed + 'ApiFixture.Contract | public Removed() -> System.Void'
        Diagnostics = @('Removed ApiFixture.Contract | public Removed() -> System.Void')
    }
    @{
        Name = 'signature change'
        Baseline = $reviewed -creplace 'System.Int64 value', 'System.Int32 value'
        Diagnostics = @(
            'Added ApiFixture.Contract | public Changed(System.Int64 value) -> System.Void'
            'Removed ApiFixture.Contract | public Changed(System.Int32 value) -> System.Void'
        )
    }
    @{
        Name = 'replacing a property with an accessor-named method'
        Baseline = $reviewed -creplace 'public get_Source', 'public property Source get_Source'
        Diagnostics = @(
            'Added ApiFixture.Contract | public get_Source() -> System.String'
            'Removed ApiFixture.Contract | public property Source get_Source() -> System.String'
        )
    }
    @{
        Name = 'generic return nullability change'
        Baseline = $reviewed -creplace '(Get<T>.* -> T)$', '$1?'
        Diagnostics = @(
            'Added ApiFixture.Contract | public Get<T>(System.Func<System.Int32, T> factory) -> T'
            'Removed ApiFixture.Contract | public Get<T>(System.Func<System.Int32, T> factory) -> T?'
        )
    }
    @{
        Name = 'nested generic argument nullability change'
        Baseline = $reviewed -creplace '(Get<T>.*System.Int32, T)>', '$1?>'
        Diagnostics = @(
            'Added ApiFixture.Contract | public Get<T>(System.Func<System.Int32, T> factory) -> T'
            'Removed ApiFixture.Contract | public Get<T>(System.Func<System.Int32, T?> factory) -> T'
        )
    }
    @{
        Name = 'protected nested type addition'
        Baseline = $reviewed | Where-Object { $_ -cnotlike '*Contract+Nested*' }
        Diagnostics = @(
            'Added protected class ApiFixture.Contract+Nested'
            'Added sealed class ApiFixture.Contract+Nested+Visible'
        )
    }
)

foreach ($case in $cases) {
    $case.Baseline | Set-Content -LiteralPath $baseline
    $message = try {
        & "$PSScriptRoot/Test-PublicApi.ps1" -AssemblyPath $assembly -BaselinePath $baseline
    } catch {
        $_.Exception.Message
    }
    $expected = @('Packaged public API differs from the approved baseline.') + $case.Diagnostics
    if (!$message -or (Compare-Object $expected ($message -split '\r?\n') -CaseSensitive)) {
        throw "Unexpected API check result for $($case.Name): $message"
    }
    Write-Host "Public API check rejected $($case.Name) with the expected diagnostics."
}
