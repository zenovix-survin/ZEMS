
# Provision-Agent.ps1
# Saves an enrollment token using machine-level Windows DPAPI.

$ErrorActionPreference = "Stop"

$secureDirectory = "C:\ProgramData\BiometricAgent\secure"
$tokenFile = Join-Path $secureDirectory "BiometricAgent_EnrollmentToken.bin"

# Ask for the one-time enrollment token without displaying it.
$secureToken = Read-Host "Paste the Employee 16 enrollment token" -AsSecureString

if ($secureToken.Length -eq 0) {
    throw "Enrollment token cannot be empty."
}

$bstr = [IntPtr]::Zero

try {
    # Convert SecureString to bytes temporarily.
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureToken)
    $plainText = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
    $plainBytes = [System.Text.Encoding]::UTF8.GetBytes($plainText)

    # Create secure directory.
    New-Item -ItemType Directory -Path $secureDirectory -Force | Out-Null

    # Restrict directory access to SYSTEM and Administrators.
    & icacls.exe $secureDirectory /inheritance:r /grant:r `
        "*S-1-5-18:(OI)(CI)F" `
        "*S-1-5-32-544:(OI)(CI)F" | Out-Null

    if ($LASTEXITCODE -ne 0) {
        throw "Could not configure secure folder permissions."
    }

    
   # Load the .NET Framework security assembly containing DPAPI.
Add-Type -AssemblyName System.Security
    # Encrypt using LocalMachine DPAPI, matching CredentialStore.cs.
    $encryptedBytes = [System.Security.Cryptography.ProtectedData]::Protect(
        $plainBytes,
        $null,
        [System.Security.Cryptography.DataProtectionScope]::LocalMachine
    )

    [System.IO.File]::WriteAllBytes($tokenFile, $encryptedBytes)

    Write-Host "Enrollment token saved successfully." -ForegroundColor Green
    Write-Host "Secure token file: $tokenFile"
}
finally {
    if ($bstr -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }

    if ($plainBytes) {
        [Array]::Clear($plainBytes, 0, $plainBytes.Length)
    }

    $plainText = $null
    $secureToken = $null
}
