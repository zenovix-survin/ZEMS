param(
    [Parameter(Mandatory = $true)][string]$ChromeExtensionId,
    [Parameter(Mandatory = $true)][string]$EdgeExtensionId,
    [Parameter(Mandatory = $true)][string]$ClientAgentExePath
)
$ErrorActionPreference = "Stop"
foreach ($id in @($ChromeExtensionId, $EdgeExtensionId)) {
    if ($id -notmatch '^[a-p]{32}$') { throw "Extension IDs must be the 32-character IDs shown by chrome://extensions and edge://extensions." }
}
if (-not (Test-Path -LiteralPath $ClientAgentExePath -PathType Leaf)) { throw "ClientAgent executable not found: $ClientAgentExePath" }

$name = "com.zems.browser_activity"
$manifestPath = Join-Path $env:LOCALAPPDATA "ZEMS\BrowserNativeHost\$name.json"
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $manifestPath) | Out-Null
@{
    name = $name
    description = "ZEMS browser activity bridge"
    path = (Resolve-Path -LiteralPath $ClientAgentExePath).Path
    type = "stdio"
    allowed_origins = @(
        "chrome-extension://$ChromeExtensionId/",
        "chrome-extension://$EdgeExtensionId/"
    )
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath -Encoding UTF8

@(
    "HKCU:\Software\Google\Chrome\NativeMessagingHosts\$name",
    "HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\$name"
) | ForEach-Object {
    New-Item -Path $_ -Force | Out-Null
    Set-Item -Path $_ -Value $manifestPath
}
Write-Host "ZEMS ClientAgent registered as the Native Messaging host for Chrome and Edge."
