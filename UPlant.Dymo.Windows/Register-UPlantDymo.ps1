param(
    [Parameter(Mandatory = $true)]
    [string] $PortalUrl,
    [switch] $Unregister
)

$ErrorActionPreference = 'Stop'
$portal = $null
if (-not [Uri]::TryCreate($PortalUrl, [UriKind]::Absolute, [ref]$portal) -or
    $portal.Scheme -ne 'https' -or $portal.UserInfo -or $portal.Query -or $portal.Fragment -or $PortalUrl.Contains('"')) {
    throw 'Indica un indirizzo HTTPS di UPlant, includendo il percorso se presente.'
}

$program = Join-Path $PSScriptRoot 'UPlant.Dymo.Windows.exe'
$protocolPath = 'HKCU:\Software\Classes\uplant-dymo'
$commandPath = Join-Path $protocolPath 'shell\open\command'
$expected = '"{0}" --portal "{1}" "%1"' -f $program, $portal.AbsoluteUri
$registered = if (Test-Path -LiteralPath $commandPath) { (Get-Item -LiteralPath $commandPath).GetValue('') }

if ($Unregister) {
    if ($registered -ne $expected) {
        throw 'Il protocollo non corrisponde a questa copia del programma e a questo portale.'
    }
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree('Software\Classes\uplant-dymo')
    return
}
if (-not (Test-Path -LiteralPath $program -PathType Leaf)) {
    throw 'Esegui lo script dalla cartella che contiene UPlant.Dymo.Windows.exe.'
}
if ((Test-Path -LiteralPath $protocolPath) -and $registered -ne $expected) {
    throw 'Il protocollo uplant-dymo risulta registrato con un altro programma.'
}

New-Item -Path $protocolPath -Force | Out-Null
Set-Item -LiteralPath $protocolPath -Value 'URL:UPlant DYMO Bluetooth'
New-ItemProperty -LiteralPath $protocolPath -Name 'URL Protocol' -Value '' -PropertyType String -Force | Out-Null
New-Item -Path $commandPath -Force | Out-Null
Set-Item -LiteralPath $commandPath -Value $expected
Write-Output "Stampa Bluetooth UPlant registrata per $($portal.AbsoluteUri)"
