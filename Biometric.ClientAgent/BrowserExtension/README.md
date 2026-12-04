# ZEMS Browser Activity Extension

This Manifest V3 extension is the browser-side component for H2 website activity tracking.

## Supported browsers
- Google Chrome
- Microsoft Edge

## Captured data
- Active tab URL (full URL, including path and query string)
- Active tab title
- Browser name
- Tab identifier and observation timestamp

Only the active tab in the focused browser window is reported. Background tabs are not tracked. Only ordinary HTTP and HTTPS pages are reported; browser-internal pages, extension pages, and file URLs are excluded.

## Native host dependency
The extension connects to the Native Messaging host named `com.zems.browser_activity`. The host executable and its Chrome/Edge registration manifests are a required companion component and must be installed before this extension can deliver events to ClientAgent.

Do not treat this extension alone as a complete installation. The ClientAgent-side native host bridge and interval integration must also be deployed.
