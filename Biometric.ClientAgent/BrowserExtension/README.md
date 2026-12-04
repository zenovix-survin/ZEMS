# ZEMS Browser Activity Extension

Supports Google Chrome and Microsoft Edge (Manifest V3). Captures the active tab's full HTTP/HTTPS URL, title, browser name and observation time. Background tabs are not tracked. Browser-internal pages, extension pages, file URLs and incognito are excluded.

## Development installation
1. Build `Biometric.BrowserNativeHost` in Release.
2. Load this directory as an unpacked extension in `chrome://extensions` and `edge://extensions`.
3. Copy the extension ID displayed by the browser.
4. Run PowerShell in the employee's Windows account:
   `.install-native-host.ps1 -ExtensionId "<id>" -HostExePath "<full path to Biometric.BrowserNativeHost.exe>"`
5. Restart the browser. ClientAgent must be running.

The ClientAgent starts a current-user-only named pipe and combines recent browser URL events with the foreground process and idle state. Activity intervals continue through the existing SQLite queue and uploader.

This is a development installation. Production deployment still requires a signed/published extension strategy and an installer for the native host and registry manifests.
