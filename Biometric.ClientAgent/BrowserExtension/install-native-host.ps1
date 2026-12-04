param(
    [Parameter(Mandatory = $true)][string]$ExtensionId,
    [Parameter(Mandatory = $true)][string]$HostExePath
)
$ErrorActionPreference = "Stop"
if ($ExtensionId -notmatch '^[a-p]{32}$') { throw "Use the 32-character extension ID shown by chrome://extensions or edge://extensions." }
if (-not (Test-Path -LiteralPath $HostExePath -PathType Leaf)) { throw "Host executable not found: $HostExePath" }

$name = "com.zems.browser_activity"
$manifestPath = Join-Path $env:LOCALAPPDATA "ZEMS\BrowserNativeHost\$name.json"
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $manifestPath) | Out-Null
@{
    name = $name
    description = "ZEMS browser activity bridge"
    path = (Resolve-Path -LiteralPath $HostExePath).Path
    type = "stdio"
    allowed_origins = @("chrome-extension://$ExtensionId/")
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath -Encoding UTF8

@(
    "HKCU:\Software\Google\Chrome\NativeMessagingHosts\$name",
    "HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\$name"
) | ForEach-Object {
    New-Item -Path $_ -Force | Out-Null
    Set-Item -Path $_ -Value $manifestPath
}
Write-Host "ZEMS native host registered for Chrome and Edge."
