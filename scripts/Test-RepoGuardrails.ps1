$ErrorActionPreference = 'Stop'

$failed = $false
$trackedAll = @(git ls-files)
foreach ($forbidden in @('AGENTS.md')) {
    if ($trackedAll -contains $forbidden) {
        Write-Host "::error::Archivo privado local rastreado indebidamente en Git: $forbidden"
        $failed = $true
    }
}

$trackedMedia = @($trackedAll | Where-Object { $_ -like 'media-kit/*' })
if ($trackedMedia.Count -gt 0) {
    Write-Host "::error::Carpeta local media-kit/ rastreada indebidamente en Git ($($trackedMedia.Count) archivos)."
    $failed = $true
}

$trackedSrc = @(git ls-files src | Where-Object { $_ -match '\.(cs|xaml|xml|json|svg|csproj|resx|appxmanifest)$' })
foreach ($rel in $trackedSrc) {
    $content = Get-Content -LiteralPath $rel -Raw
    $ext = [System.IO.Path]::GetExtension($rel)

    if ($content -match '(-----BEGIN [A-Z ]*PRIVATE KEY-----|sk_live_[0-9a-zA-Z]{24,}|rk_live_[0-9a-zA-Z]{24,}|ghp_[0-9a-zA-Z]{36}|github_pat_[0-9a-zA-Z_]{40,}|wwmb_[A-Za-z0-9\-_]{24,})') {
        Write-Host "::error::Secreto o clave privada detectada en $rel"
        $failed = $true
    }
    if ($ext -eq '.cs' -and $content -match 'catch\s*(\([^)]*\))?\s*\{\s*\}') {
        Write-Host "::error::Bloque catch vacío prohibido en $rel"
        $failed = $true
    }
    if ($ext -eq '.cs' -and $content -match '#pragma\s+warning\s+disable') {
        Write-Host "::error::Enmascaramiento #pragma warning disable prohibido en $rel"
        $failed = $true
    }
    if ($ext -eq '.cs' -and $content -match '(ServerCertificateValidationCallback|SecureSocketOptions\.None|SecureSocketOptions\.StartTlsWhenAvailable)') {
        Write-Host "::error::Degradación o bypass TLS prohibido (fail-closed) en $rel"
        $failed = $true
    }
    if ($ext -eq '.csproj' -and $content -match '<NoWarn>') {
        Write-Host "::error::Enmascaramiento <NoWarn> prohibido en $rel"
        $failed = $true
    }
    if ($content -match '(?i)#(1FDE82|2563EB|38BDF8|2EA3F2|5F45EA)\b') {
        Write-Host "::error::Color prohibido del Brand Kit v3.1 detectado en $rel"
        $failed = $true
    }
    if ($rel -like 'src/WolfWare.MailBridge.App/*' -and ($ext -in '.cs', '.xaml', '.csproj') -and $content -match '(?i)\bWebView2?\b') {
        Write-Host "::error::WebView prohibido en la interfaz nativa WinUI 3 ($rel)"
        $failed = $true
    }
}

foreach ($props in @('Directory.Build.props', 'Directory.Packages.props')) {
    if ((Test-Path -LiteralPath $props) -and ((Get-Content -LiteralPath $props -Raw) -match '<NoWarn>')) {
        Write-Host "::error::Enmascaramiento <NoWarn> prohibido en $props"
        $failed = $true
    }
}

$trackedBrand = @(git ls-files assets/brand | Where-Object { $_ -match '\.(svg|json|css)$' })
foreach ($rel in $trackedBrand) {
    if ((Get-Content -LiteralPath $rel -Raw) -match '(?i)#(1FDE82|2563EB|38BDF8|2EA3F2|5F45EA)\b') {
        Write-Host "::error::Color prohibido del Brand Kit v3.1 detectado en $rel"
        $failed = $true
    }
}

if (Test-Path -LiteralPath 'glama.json') {
    try {
        $glama = Get-Content -LiteralPath 'glama.json' -Raw | ConvertFrom-Json
        if ($glama.'$schema' -ne 'https://glama.ai/mcp/schemas/server.json') {
            Write-Host "::error::glama.json debe declarar el esquema oficial https://glama.ai/mcp/schemas/server.json"
            $failed = $true
        }
        if (-not ($glama.maintainers -contains 'LinkOfLight')) {
            Write-Host "::error::glama.json debe incluir 'LinkOfLight' en maintainers."
            $failed = $true
        }
    } catch {
        Write-Host "::error::glama.json contiene JSON inválido: $($_.Exception.Message)"
        $failed = $true
    }
}

if (Test-Path -LiteralPath 'server.json') {
    try {
        $mcpServer = Get-Content -LiteralPath 'server.json' -Raw | ConvertFrom-Json
        if ($mcpServer.'$schema' -notmatch '^https://static\.modelcontextprotocol\.io/schemas/\d{4}-\d{2}-\d{2}/server\.schema\.json$') {
            Write-Host "::error::server.json debe declarar un esquema oficial de static.modelcontextprotocol.io."
            $failed = $true
        }
        if ($mcpServer.name -ne 'io.github.LinkOfLight/wolfware-mail-bridge') {
            Write-Host "::error::server.json debe preservar exactamente el namespace io.github.LinkOfLight/wolfware-mail-bridge."
            $failed = $true
        }
        if ([string]::IsNullOrWhiteSpace($mcpServer.description) -or $mcpServer.description.Length -gt 100) {
            Write-Host "::error::server.json description debe tener entre 1 y 100 caracteres (actual: $($mcpServer.description.Length))."
            $failed = $true
        }
        if ($mcpServer.websiteUrl -notmatch '^https://') {
            Write-Host "::error::server.json websiteUrl debe ser una URL HTTPS válida."
            $failed = $true
        }
    } catch {
        Write-Host "::error::server.json contiene JSON inválido: $($_.Exception.Message)"
        $failed = $true
    }
}

if ($failed) {
    exit 1
}

Write-Host "Repo Guardrails PASS ($($trackedSrc.Count) archivos src + $($trackedBrand.Count) activos de marca verificados)."
