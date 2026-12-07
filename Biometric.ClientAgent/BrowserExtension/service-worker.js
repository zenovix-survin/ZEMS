const NATIVE_HOST = "com.zems.browser_activity";
const SUPPORTED_PROTOCOLS = new Set(["http:", "https:"]);
let nativePort = null;
let reconnectTimer = null;
let browserFocused = true;
let lastReportedKey = "";

function browserName() {
  return /Edg\//.test(navigator.userAgent) ? "Microsoft Edge" : "Google Chrome";
}

function connectNativeHost() {
  if (nativePort) return;
  try {
    nativePort = chrome.runtime.connectNative(NATIVE_HOST);
    nativePort.onDisconnect.addListener(() => {
      nativePort = null;
      if (reconnectTimer) clearTimeout(reconnectTimer);
      reconnectTimer = setTimeout(connectNativeHost, 5000);
    });
    reportCurrentTab();
  } catch {
    nativePort = null;
    if (reconnectTimer) clearTimeout(reconnectTimer);
    reconnectTimer = setTimeout(connectNativeHost, 5000);
  }
}

function sendMessage(message) {
  connectNativeHost();
  if (!nativePort) return;
  try { nativePort.postMessage(message); }
  catch { nativePort = null; }
}

function reportInactive(reason) {
  lastReportedKey = "";
  sendMessage({
    type: "browser-focus", focused: false, browser: browserName(), reason,
    observedAtUtc: new Date().toISOString()
  });
}

function reportUnsupportedTab(reason) {
  lastReportedKey = "";
  sendMessage({
    type: "active-tab", browser: browserName(), tabId: null,
    title: "", url: null, reason,
    observedAtUtc: new Date().toISOString()
  });
}

async function reportTab(tab, reason) {
  if (!browserFocused || !tab || !tab.active || !tab.url) {
    if (!browserFocused) reportInactive(reason);
    return;
  }

  let parsed;
  try { parsed = new URL(tab.url); }
  catch { reportUnsupportedTab(reason); return; }

  // Restricted/internal pages clear the previous URL; they are never collected.
  if (!SUPPORTED_PROTOCOLS.has(parsed.protocol)) {
    reportUnsupportedTab(reason);
    return;
  }

  const key = `${tab.id}|${tab.url}`;
  if (key === lastReportedKey && reason !== "heartbeat") return;
  lastReportedKey = key;

  sendMessage({
    type: "active-tab", browser: browserName(), tabId: tab.id,
    title: tab.title || "", url: tab.url, reason,
    observedAtUtc: new Date().toISOString()
  });
}

async function reportCurrentTab(reason = "reconcile") {
  if (!browserFocused) { reportInactive(reason); return; }
  try {
    const tabs = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
    await reportTab(tabs[0], reason);
  } catch { /* Browser may be shutting down or have no focused window. */ }
}

chrome.tabs.onActivated.addListener(async info => {
  try { await reportTab(await chrome.tabs.get(info.tabId), "tab-activated"); }
  catch { reportCurrentTab("tab-activated-reconcile"); }
});
chrome.tabs.onUpdated.addListener(async (tabId, changeInfo, tab) => {
  if (tab.active && (changeInfo.url || changeInfo.title || changeInfo.status === "complete"))
    await reportTab(tab, "active-tab-updated");
});
chrome.tabs.onRemoved.addListener(() => reportCurrentTab("tab-removed"));
chrome.windows.onFocusChanged.addListener(windowId => {
  browserFocused = windowId !== chrome.windows.WINDOW_ID_NONE;
  if (browserFocused) reportCurrentTab("browser-focused");
  else reportInactive("browser-unfocused");
});
chrome.runtime.onStartup.addListener(() => {
  browserFocused = true;
  reportCurrentTab("browser-startup");
});
chrome.runtime.onInstalled.addListener(() => reportCurrentTab("extension-installed"));

// MV3 service workers can be suspended. Alarms re-observe the active tab so the
// ClientAgent freshness guard does not expire during a long page visit.
chrome.alarms.create("zems-browser-heartbeat", { periodInMinutes: 0.5 });
chrome.alarms.onAlarm.addListener(alarm => {
  if (alarm.name === "zems-browser-heartbeat") reportCurrentTab("heartbeat");
});

connectNativeHost();
reportCurrentTab("service-worker-startup");
