param([Parameter(Mandatory)][string] $AssemblyPath)

$ErrorActionPreference = 'Stop'
$expected = @(Get-Content -LiteralPath "$PSScriptRoot/PublicApi.txt")
$actual = @(& "$PSScriptRoot/Get-PublicApi.ps1" -AssemblyPath $AssemblyPath)
$differences = Compare-Object -ReferenceObject $expected -DifferenceObject $actual -CaseSensitive
if ($differences) {
    $changes = foreach ($difference in $differences) {
        $prefix = if ($difference.SideIndicator -eq '=>') { 'Added' } else { 'Removed' }
        "$prefix $($difference.InputObject)"
    }
    throw "Packaged public API differs from the approved baseline.`n$($changes -join "`n")"
}
Write-Host 'Packaged public API matches the approved baseline.'
