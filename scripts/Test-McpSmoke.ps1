param(
    [Parameter(Mandatory = $true)]
    [string]$ExePath,

    [switch]$VerifyHttpBridge
)

$ErrorActionPreference = 'Stop'

function Test-StdioTransport {
    param([string]$ResolvedExe)

    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $ResolvedExe
    $psi.WorkingDirectory = Split-Path -Parent $ResolvedExe
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $psi.StandardErrorEncoding = [System.Text.Encoding]::UTF8

    $proc = [System.Diagnostics.Process]::Start($psi)
    if ($null -eq $proc) {
        Write-Host "::error::No se pudo iniciar el proceso MCP stdio: $ResolvedExe"
        exit 1
    }

    try {
        $stderrTask = $proc.StandardError.ReadToEndAsync()

        $initRequest = '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{},"clientInfo":{"name":"ci-smoke","version":"1.0"}}}'
        $proc.StandardInput.WriteLine($initRequest)
        $proc.StandardInput.Flush()

        $readTask = $proc.StandardOutput.ReadLineAsync()
        if (-not $readTask.Wait(15000)) {
            try { $proc.Kill($true) } catch { Write-Verbose $_.Exception.Message }
            $stderr = if ($stderrTask.Wait(3000)) { $stderrTask.Result } else { '(stderr timeout)' }
            Write-Host "::error::Timeout esperando respuesta JSON-RPC de $ResolvedExe. stderr: $stderr"
            exit 1
        }

        $line = $readTask.Result
        $proc.StandardInput.Close()
        if (-not $proc.WaitForExit(10000)) {
            $proc.Kill($true)
        }

        $stderr = if ($stderrTask.Wait(3000)) { $stderrTask.Result } else { '' }
        if ([string]::IsNullOrWhiteSpace($line)) {
            Write-Host "::error::stdout vacío tras initialize en $ResolvedExe (exit=$($proc.ExitCode)). stderr: $stderr"
            exit 1
        }

        $parsed = $line | ConvertFrom-Json -ErrorAction Stop
        if ($parsed.jsonrpc -ne '2.0' -or $parsed.id -ne 1 -or -not $parsed.result.serverInfo.name) {
            Write-Host "::error::Respuesta MCP inesperada en stdout: $line"
            exit 1
        }

        Write-Host "MCP stdio smoke test PASS: server=$($parsed.result.serverInfo.name) version=$($parsed.result.serverInfo.version) (0 bytes basura en stdout)."
    }
    finally {
        if (-not $proc.HasExited) {
            try { $proc.Kill($true) } catch { Write-Verbose $_.Exception.Message }
        }
        $proc.Dispose()
    }
}

function Test-StreamableHttpTransport {
    param([string]$ResolvedExe)

    $port = 39421
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $ResolvedExe
    $psi.Arguments = "--http --port $port"
    $psi.WorkingDirectory = Split-Path -Parent $ResolvedExe
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true

    $proc = [System.Diagnostics.Process]::Start($psi)
    if ($null -eq $proc) {
        Write-Host "::error::No se pudo iniciar el proceso MCP --http: $ResolvedExe"
        exit 1
    }

    try {
        $stdoutTask = $proc.StandardOutput.ReadToEndAsync()
        $stderrTask = $proc.StandardError.ReadToEndAsync()
        $http = [System.Net.Http.HttpClient]::new()
        $http.Timeout = [TimeSpan]::FromSeconds(3)

        try {
            $healthy = $false
            for ($attempt = 0; $attempt -lt 30; $attempt++) {
                if ($proc.HasExited) {
                    break
                }

                try {
                    $resp = $http.GetAsync("http://127.0.0.1:$port/health").GetAwaiter().GetResult()
                    if ($resp.IsSuccessStatusCode) {
                        $body = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
                        if ($body.status -eq 'ok' -and $body.transport -eq 'streamable-http') {
                            $healthy = $true
                            break
                        }
                    }
                }
                catch {
                    Start-Sleep -Milliseconds 250
                }
            }

            if (-not $healthy) {
                $errOut = if ($stderrTask.Wait(1500)) { $stderrTask.Result } else { '' }
                $stdOut = if ($stdoutTask.Wait(500)) { $stdoutTask.Result } else { '' }
                Write-Host "::error::El servidor MCP Streamable HTTP no respondió en /health (127.0.0.1:$port). stderr=$errOut stdout=$stdOut"
                exit 1
            }

            # 1. Fail-closed: sin token Bearer debe responder 401 Unauthorized con RFC 9728 resource_metadata
            $unauthContent = [System.Net.Http.StringContent]::new('{"jsonrpc":"2.0","id":1,"method":"initialize"}', [System.Text.Encoding]::UTF8, 'application/json')
            $unauthResp = $http.PostAsync("http://127.0.0.1:$port/mcp", $unauthContent).GetAwaiter().GetResult()
            if ([int]$unauthResp.StatusCode -ne 401) {
                Write-Host "::error::Se esperaba HTTP 401 sin token Bearer en /mcp y se recibió $([int]$unauthResp.StatusCode)."
                exit 1
            }

            $wwwAuth = $unauthResp.Headers.WwwAuthenticate.ToString()
            if ($wwwAuth -notmatch 'resource_metadata=') {
                Write-Host "::error::Cabecera WWW-Authenticate en 401 no declara resource_metadata (RFC 9728): $wwwAuth"
                exit 1
            }

            # 1b. Descubrimiento OAuth 2.1 (RFC 9728 + RFC 8414 con PKCE S256)
            $prmResp = $http.GetAsync("http://127.0.0.1:$port/.well-known/oauth-protected-resource").GetAwaiter().GetResult()
            $asmResp = $http.GetAsync("http://127.0.0.1:$port/.well-known/oauth-authorization-server").GetAwaiter().GetResult()
            if (-not $prmResp.IsSuccessStatusCode -or -not $asmResp.IsSuccessStatusCode) {
                Write-Host "::error::Fallaron los endpoints de descubrimiento OAuth 2.1 (.well-known)."
                exit 1
            }
            $asmBody = $asmResp.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
            if (-not ($asmBody.code_challenge_methods_supported -contains 'S256')) {
                Write-Host "::error::Metadatos OAuth 2.1 no declaran PKCE S256."
                exit 1
            }

            # 2. Anti-DNS-rebinding: Origin malicioso debe responder 403 Forbidden
            $evilReq = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post, "http://127.0.0.1:$port/mcp")
            [void]$evilReq.Headers.TryAddWithoutValidation('Origin', 'https://evil.example.com')
            $evilReq.Content = [System.Net.Http.StringContent]::new('{"jsonrpc":"2.0","id":1,"method":"initialize"}', [System.Text.Encoding]::UTF8, 'application/json')
            $evilResp = $http.SendAsync($evilReq).GetAwaiter().GetResult()
            if ([int]$evilResp.StatusCode -ne 403) {
                Write-Host "::error::Se esperaba HTTP 403 para Origin malicioso en /mcp y se recibió $([int]$evilResp.StatusCode)."
                exit 1
            }

            Write-Host "MCP Streamable HTTP + OAuth 2.1 smoke test PASS: /health=200, .well-known=200 (S256), unauth /mcp=401 (RFC 9728), evil Origin /mcp=403."
        }
        finally {
            $http.Dispose()
        }
    }
    finally {
        if (-not $proc.HasExited) {
            try { $proc.Kill($true) } catch { Write-Verbose $_.Exception.Message }
            [void]$proc.WaitForExit(5000)
        }
        $proc.Dispose()
    }
}

try {
    if (-not (Test-Path -LiteralPath $ExePath)) {
        Write-Host "::error::No se encontró el ejecutable MCP para smoke test: $ExePath"
        exit 1
    }

    $resolved = (Resolve-Path -LiteralPath $ExePath).Path
    Test-StdioTransport -ResolvedExe $resolved

    if ($VerifyHttpBridge) {
        Test-StreamableHttpTransport -ResolvedExe $resolved
    }
}
catch {
    Write-Host "::error::Fallo inesperado en MCP smoke test: $($_.Exception.Message)"
    exit 1
}
