param(
    [Parameter(Mandatory = $true)]
    [string]$FilePath,

    [Parameter(Mandatory = $true)]
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$ExpectedRid
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $FilePath)) {
    Write-Host "::error::Ejecutable no encontrado para verificación PE: $FilePath"
    exit 1
}

$bytes = [System.IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $FilePath).Path)
if ($bytes.Length -lt 4096 -or $bytes[0] -ne 0x4D -or $bytes[1] -ne 0x5A) {
    Write-Host "::error::Cabecera MZ/PE inválida o archivo truncado: $FilePath ($($bytes.Length) bytes)"
    exit 1
}

$peOffset = [System.BitConverter]::ToInt32($bytes, 0x3C)
if ($peOffset -lt 0 -or ($peOffset + 6) -gt $bytes.Length) {
    Write-Host "::error::Offset PE corrupto ($peOffset) en $FilePath"
    exit 1
}

if ($bytes[$peOffset] -ne 0x50 -or $bytes[$peOffset + 1] -ne 0x45 -or $bytes[$peOffset + 2] -ne 0 -or $bytes[$peOffset + 3] -ne 0) {
    Write-Host "::error::Firma PE\0\0 ausente en $FilePath"
    exit 1
}

$machine = [System.BitConverter]::ToUInt16($bytes, $peOffset + 4)
$expectedMachine = if ($ExpectedRid -eq 'win-x64') { [uint16]0x8664 } else { [uint16]0xAA64 }
if ($machine -ne $expectedMachine) {
    Write-Host ("::error::Arquitectura PE incorrecta en {0}: esperado 0x{1:X4} ({2}), encontrado 0x{3:X4}." -f $FilePath, $expectedMachine, $ExpectedRid, $machine)
    exit 1
}

Write-Host ("PE header OK [{0}]: Machine=0x{1:X4} ({2}), Size={3:N0} bytes" -f (Split-Path -Leaf $FilePath), $machine, $ExpectedRid, $bytes.Length)
