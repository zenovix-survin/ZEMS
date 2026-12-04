# ZEMS Browser Activity Extension

Supports Google Chrome and Microsoft Edge (Manifest V3). Captures the active tab's full HTTP/HTTPS URL, title, browser name and observation time. Background tabs are not tracked. Browser-internal pages, extension pages, file URLs and incognito are excluded.

## Development installation

1. Build `Biometric.ClientAgent` in Release.
2. Load this directory as an unpacked extension in `chrome://extensions` and `edge://extensions`.
3. Copy the extension ID displayed by each browser.
4. Run PowerShell in the employee's Windows account, passing the built ClientAgent executable:
   `./install-native-host.ps1 -ChromeExtensionId "<chrome-id>" -EdgeExtensionId "<edge-id>" -ClientAgentExePath "<full path to BiometricClientAgent.exe>"`
5. Restart Chrome and Edge. The normal ClientAgent tray application must be running.

The browser launches a second instance of the existing `BiometricClientAgent.exe` for Native Messaging. That instance is detected by its redirected standard input/output pipes and forwards browser events to the running tray agent through the current-user-only named pipe. No separate browser-host project or executable is required.

The ClientAgent combines browser URL events with the foreground process and idle state. Activity intervals continue through the existing SQLite queue and uploader. The extension refreshes the active tab periodically so long visits remain attributable.

This is a development installation. Production deployment still requires a signed/published extension strategy and an installer for the registry manifests.
