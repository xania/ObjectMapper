$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $args failed" }
}

$root = Split-Path $PSScriptRoot
$run = Join-Path $root "artifacts/package-test/$([IO.Path]::GetRandomFileName())"
$feed = Join-Path $run 'feed'
$id = 'Xania.ObjectMapper'
$version = '1.0.0-alpha.1'
Invoke-DotNet pack "$root/src/$id" -c Release -o $feed

$package = "$feed/$id.$version.nupkg"
$contents = Join-Path $run 'contents'
[IO.Compression.ZipFile]::ExtractToDirectory($package, $contents)
$metadata = ([xml](Get-Content "$contents/$id.nuspec" -Raw)).package.metadata
if ($metadata.id -cne $id -or $metadata.version -cne $version -or
    $metadata.license.type -ne 'expression' -or $metadata.license.InnerText -ne 'MIT' -or
    $metadata.readme -cne 'README.md' -or !(Get-Item "$contents/README.md").Length) {
    throw 'Unexpected package identity, license or readme.'
}
if ($metadata.dependencies.group.targetFramework -ne '.NETStandard2.0' -or
    $metadata.SelectSingleNode(".//*[local-name()='dependency']")) {
    throw 'Expected a .NET Standard 2.0 dependency group without package dependencies.'
}
$assembly = "$contents/lib/netstandard2.0/$id.dll"
& "$PSScriptRoot/Test-PublicApi.ps1" -AssemblyPath $assembly
& "$PSScriptRoot/Test-PublicApiDetection.ps1" -OutputDirectory $run
$dllHash = (Get-FileHash $assembly).Hash

$targets = @('net10.0')
if ([Environment]::OSVersion.Platform -eq 'Win32NT') {
    $targets += 'net472'
}
$cacheId = $id.ToLowerInvariant()
foreach ($target in $targets) {
    Write-Host "Verifying local package consumer for $target"
    $consumer = "$run/$target"
    New-Item -ItemType Directory -Path $consumer | Out-Null
    Copy-Item "$PSScriptRoot/PackageConsumer/Consumer.csproj", "$PSScriptRoot/PackageConsumer/Program.cs" $consumer
    $cache = "$run/packages-$target"
    Invoke-DotNet restore $consumer "-p:TargetFrameworks=$target" --source $feed --packages $cache
    $restored = "$cache/$cacheId/$version/$cacheId.$version.nupkg"
    if ((Get-FileHash $restored).Hash -ne (Get-FileHash $package).Hash) {
        throw "$target restored a different package."
    }
    Invoke-DotNet build $consumer "-p:TargetFrameworks=$target" -c Release --no-restore
    $output = "$consumer/bin/Release/$target"
    if ((Get-FileHash "$output/$id.dll").Hash -ne $dllHash) {
        throw "$target built with a different assembly."
    }
    if ($target -eq 'net472') {
        & "$output/Consumer.exe"
        if ($LASTEXITCODE -ne 0) { throw "$target mapping failed." }
    } else {
        Invoke-DotNet "$output/Consumer.dll"
    }
}
