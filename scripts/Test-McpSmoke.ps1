param(
    [Parameter(Mandatory = $true)]
    [string]$ExePath
)

$ErrorActionPreference = 'Stop'

try {
    if (-not (Test-Path -LiteralPath $ExePath)) {
        Write-Host "::error::No se encontró el ejecutable MCP para smoke test: $ExePath"
        exit 1
    }

    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = (Resolve-Path -LiteralPath $ExePath).Path
    $psi.WorkingDirectory = Split-Path -Parent $psi.FileName
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $psi.StandardErrorEncoding = [System.Text.Encoding]::UTF8

    $proc = [System.Diagnostics.Process]::Start($psi)
    if ($null -eq $proc) {
        Write-Host "::error::No se pudo iniciar el proceso MCP: $ExePath"
        exit 1
    }

    try {
        # Drenar stderr asíncronamente desde el inicio para evitar bloqueos de buffer
        $stderrTask = $proc.StandardError.ReadToEndAsync()

        $initRequest = '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{},"clientInfo":{"name":"ci-smoke","version":"1.0"}}}'
        $proc.StandardInput.WriteLine($initRequest)
        $proc.StandardInput.Flush()

        $readTask = $proc.StandardOutput.ReadLineAsync()
        if (-not $readTask.Wait(15000)) {
            try { $proc.Kill($true) } catch { Write-Verbose $_.Exception.Message }
            $stderr = if ($stderrTask.Wait(3000)) { $stderrTask.Result } else { '(stderr timeout)' }
            Write-Host "::error::Timeout esperando respuesta JSON-RPC de $ExePath. stderr: $stderr"
            exit 1
        }

        $line = $readTask.Result
        $proc.StandardInput.Close()
        if (-not $proc.WaitForExit(10000)) {
            $proc.Kill($true)
        }

        $stderr = if ($stderrTask.Wait(3000)) { $stderrTask.Result } else { '' }
        if ([string]::IsNullOrWhiteSpace($line)) {
            Write-Host "::error::stdout vacío tras initialize en $ExePath (exit=$($proc.ExitCode)). stderr: $stderr"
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
catch {
    Write-Host "::error::Fallo inesperado en MCP smoke test: $($_.Exception.Message)"
    exit 1
}
