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
  try {
    nativePort.postMessage(message);
  } catch {
    nativePort = null;
  }
}

function reportInactive(reason) {
  lastReportedKey = "";
  sendMessage({
    type: "browser-focus",
    focused: false,
    browser: browserName(),
    reason,
    observedAtUtc: new Date().toISOString()
  });
}

async function reportTab(tab, reason) {
  if (!browserFocused || !tab || !tab.active || !tab.url) {
    if (!browserFocused) reportInactive(reason);
    return;
  }

  let parsed;
  try {
    parsed = new URL(tab.url);
  } catch {
    return;
  }

  // Browser-internal, extension, file and other restricted pages are intentionally excluded.
  if (!SUPPORTED_PROTOCOLS.has(parsed.protocol)) return;

  const key = `${tab.id}| ${tab.url}`;
  if (key === lastReportedKey) return;
  lastReportedKey = key;

  sendMessage({
    type: "active-tab",
    browser: browserName(),
    tabId: tab.id,
    title: tab.title || "",
    url: tab.url,
    reason,
    observedAtUtc: new Date().toISOString()
  });
}

async function reportCurrentTab(reason = "reconcile") {
  if (!browserFocused) {
    reportInactive(reason);
    return;
  }

  try {
    const tabs = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
    await reportTab(tabs[0], reason);
  } catch {
    // The browser may be shutting down or no focused window may exist.
  }
}

chrome.tabs.onActivated.addListener(async info => {
  try {
    const tab = await chrome.tabs.get(info.tabId);
    await reportTab(tab, "tab-activated");
  } catch {
    reportCurrentTab("tab-activated-reconcile");
  }
});

chrome.tabs.onUpdated.addListener(async (tabId, changeInfo, tab) => {
  if (tab.active && (changeInfo.url || changeInfo.title || changeInfo.status === "complete")) {
    await reportTab(tab, "active-tab-updated");
  }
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

connectNativeHost();
reportCurrentTab("service-worker-startup");
