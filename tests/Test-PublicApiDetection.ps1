param([Parameter(Mandatory)][string] $OutputDirectory)

$ErrorActionPreference = 'Stop'
$assembly = Join-Path $OutputDirectory 'PublicApiFixture.dll'
$baseline = Join-Path $OutputDirectory 'PublicApiFixture.txt'
Add-Type -OutputAssembly $assembly -TypeDefinition @'
namespace ApiFixture
{
    public class Contract
    {
        public void Added() { }
        public void Changed(long value) { }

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
