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

if ($failed) {
    exit 1
}

Write-Host "Repo Guardrails PASS ($($trackedSrc.Count) archivos src + $($trackedBrand.Count) activos de marca verificados)."
