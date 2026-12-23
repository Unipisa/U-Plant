$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '../../UPlant.Dymo.Windows'
$output = Join-Path $project 'bin/Release'
$publish = Join-Path $output ('client-' + [guid]::NewGuid().ToString('N'))
$zip = Join-Path $output 'UPlant-Dymo-Bluetooth-multiriga-19mm-win-x64.zip'
$setup = Join-Path $output 'UPlant-Dymo-Setup-win-x64.exe'
dotnet publish $project -c Release -r win-x64 --self-contained true -o $publish
if ($LASTEXITCODE) { throw 'Pubblicazione non riuscita.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$tempZip = "$publish.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($publish, $tempZip, [IO.Compression.CompressionLevel]::Optimal, $false)
Move-Item -LiteralPath $tempZip -Destination $zip -Force
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/resource:$zip,client.zip" "/out:$setup" "$PSScriptRoot\Setup.cs"
if ($LASTEXITCODE) { throw 'Compilazione del setup non riuscita.' }
Write-Output $setup
