param(
    [Parameter(Mandatory = $true)]
    [string]$McpFullDir,

    [Parameter(Mandatory = $true)]
    [string]$AppBaseDir,

    [Parameter(Mandatory = $true)]
    [string]$OutputDeltaDir,

    [switch]$AllowNewerDllOverride
)

$ErrorActionPreference = 'Stop'

$resolvedMcp = (Resolve-Path -LiteralPath $McpFullDir).Path.TrimEnd('\', '/')
$resolvedApp = (Resolve-Path -LiteralPath $AppBaseDir).Path.TrimEnd('\', '/')

if (Test-Path -LiteralPath $OutputDeltaDir) {
    Remove-Item -LiteralPath $OutputDeltaDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $OutputDeltaDir | Out-Null

$existingMap = [System.Collections.Generic.Dictionary[string, string]]::new([System.StringComparer]::OrdinalIgnoreCase)
Get-ChildItem -LiteralPath $resolvedApp -File -Recurse | ForEach-Object {
    $rel = $_.FullName.Substring($resolvedApp.Length + 1)
    $existingMap[$rel] = $_.FullName
}

$copiedCount = 0
$skippedCount = 0
$upgradedCount = 0
$copiedBytes = [long]0
$skippedBytes = [long]0

Get-ChildItem -LiteralPath $resolvedMcp -File -Recurse | ForEach-Object {
    if ($_.Extension -ieq '.pdb') {
        return
    }

    $rel = $_.FullName.Substring($resolvedMcp.Length + 1)
    if ($existingMap.ContainsKey($rel)) {
        $shouldCopyNewerDll = $false
        if ($_.Extension -ieq '.dll') {
            $mcpInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($_.FullName)
            $appInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($existingMap[$rel])
            $vMcp = [version]::new([Math]::Max(0, $mcpInfo.FileMajorPart), [Math]::Max(0, $mcpInfo.FileMinorPart), [Math]::Max(0, $mcpInfo.FileBuildPart))
            $vApp = [version]::new([Math]::Max(0, $appInfo.FileMajorPart), [Math]::Max(0, $appInfo.FileMinorPart), [Math]::Max(0, $appInfo.FileBuildPart))
            if ($vMcp -gt $vApp) {
                if ($AllowNewerDllOverride) {
                    $shouldCopyNewerDll = $true
                    $upgradedCount++
                } else {
                    Write-Host "::error::Conflicto de versión en runtime compartido para '$rel': McpServer=$vMcp > App=$vApp. Alinea la versión en Directory.Packages.props."
                    exit 1
                }
            }
        }

        if (-not $shouldCopyNewerDll) {
            $skippedCount++
            $skippedBytes += $_.Length
            return
        }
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

Write-Host ("Shared-runtime MCP delta: copied {0} unique/newer files ({1:N2} MB, {2} upgraded DLLs), deduplicated {3} shared runtime/Core files ({4:N2} MB saved uncompressed)." -f `
    $copiedCount, ($copiedBytes / 1MB), $upgradedCount, $skippedCount, ($skippedBytes / 1MB))

if (-not (Test-Path -LiteralPath (Join-Path $OutputDeltaDir 'WolfWare.MailBridge.McpServer.exe'))) {
    Write-Host "::error::WolfWare.MailBridge.McpServer.exe no se incluyó en el delta compartido."
    exit 1
}
