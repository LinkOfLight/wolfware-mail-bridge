param(
    [Parameter(Mandatory = $true)]
    [string]$McpFullDir,

    [Parameter(Mandatory = $true)]
    [string]$AppBaseDir,

    [Parameter(Mandatory = $true)]
    [string]$OutputDeltaDir
)

$ErrorActionPreference = 'Stop'

$resolvedMcp = (Resolve-Path -LiteralPath $McpFullDir).Path.TrimEnd('\', '/')
$resolvedApp = (Resolve-Path -LiteralPath $AppBaseDir).Path.TrimEnd('\', '/')

if (Test-Path -LiteralPath $OutputDeltaDir) {
    Remove-Item -LiteralPath $OutputDeltaDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $OutputDeltaDir | Out-Null

$existingSet = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
Get-ChildItem -LiteralPath $resolvedApp -File -Recurse | ForEach-Object {
    $rel = $_.FullName.Substring($resolvedApp.Length + 1)
    [void]$existingSet.Add($rel)
}

$copiedCount = 0
$skippedCount = 0
$copiedBytes = [long]0
$skippedBytes = [long]0

Get-ChildItem -LiteralPath $resolvedMcp -File -Recurse | ForEach-Object {
    if ($_.Extension -ieq '.pdb') {
        return
    }

    $rel = $_.FullName.Substring($resolvedMcp.Length + 1)
    if ($existingSet.Contains($rel)) {
        $skippedCount++
        $skippedBytes += $_.Length
        return
    }

    $dest = Join-Path $OutputDeltaDir $rel
    $destParent = Split-Path -Parent $dest
    if (-not (Test-Path -LiteralPath $destParent)) {
        New-Item -ItemType Directory -Force -Path $destParent | Out-Null
    }

    Copy-Item -LiteralPath $_.FullName -Destination $dest -Force
    $copiedCount++
    $copiedBytes += $_.Length
}

Write-Host ("Shared-runtime MCP delta: copied {0} unique files ({1:N2} MB), deduplicated {2} shared runtime/Core files ({3:N2} MB saved uncompressed)." -f `
    $copiedCount, ($copiedBytes / 1MB), $skippedCount, ($skippedBytes / 1MB))

if (-not (Test-Path -LiteralPath (Join-Path $OutputDeltaDir 'WolfWare.MailBridge.McpServer.exe'))) {
    Write-Host "::error::WolfWare.MailBridge.McpServer.exe no se incluyó en el delta compartido."
    exit 1
}
