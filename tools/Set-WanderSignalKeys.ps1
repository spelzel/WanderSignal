<#
  Stores WanderSignal API keys as Windows USER environment variables.
  - Prompts for each key with hidden input (nothing is echoed or logged).
  - Press Enter on a blank prompt to skip a key (an existing value is kept).
  - Contains no secrets; safe to commit.
  Usage (in a normal PowerShell window):
      powershell -ExecutionPolicy Bypass -File "C:\VS Projects\WanderSignal\tools\Set-WanderSignalKeys.ps1"
#>

$keys = [ordered]@{
    "WS_SERPAPI_KEY"    = "SerpApi"
    "WS_SEARCHAPI_KEY"  = "SearchApi.io"
    "WS_LITEAPI_KEY"    = "LiteAPI sandbox"
    "WS_IGNAV_KEY"      = "Ignav (optional)"
    "MYAPP_ANTHROPIC_API_KEY" = "Anthropic"
}

foreach ($name in $keys.Keys) {
    $existing = [Environment]::GetEnvironmentVariable($name, "User")
    $status = if ($existing) { "currently SET" } else { "not set" }
    $secure = Read-Host -AsSecureString "$($keys[$name]) key [$status] (Enter to skip)"
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try {
        $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
    } finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
    if ($plain -and $plain.Trim()) {
        [Environment]::SetEnvironmentVariable($name, $plain.Trim(), "User")
        Write-Host "  saved $name" -ForegroundColor Green
    } else {
        Write-Host "  skipped $name"
    }
    $plain = $null
}

Write-Host ""
Write-Host "Summary (values hidden):"
foreach ($name in $keys.Keys) {
    $set = [bool][Environment]::GetEnvironmentVariable($name, "User")
    Write-Host ("  {0,-20} {1}" -f $name, $(if ($set) { "SET" } else { "-" }))
}
Write-Host ""
Write-Host "Now fully restart Claude Code (and any terminals/VS) so they pick up the new variables."
