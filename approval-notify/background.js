"use strict";

const NOTIFICATION_ID = "approval-counts";
const STORAGE_KEY = "approvalCountSignature";
const SETTINGS_KEY = "approvalNotifySettings";
const HOST_NAME = "com.edunotice.approvalsettings";
const TRAY_URL = "http://127.0.0.1:47332";
// 트레이 앱은 이 헤더가 있는 요청만 받는다. 웹페이지는 사전 확인(preflight) 없이
// 사용자 정의 헤더를 붙일 수 없으므로, 아무 사이트나 가짜 알림을 띄울 수 없다.
const TRAY_HEADERS = { "X-Approval-Notify": "1" };

const ALLOWED_KEYS = new Set([
  "neisPending",
  "eduApproval",
  "edufineApproval",
  "edufineProgress"
]);

const tabs = new Map();

function cleanCounts(input) {
  if (!input || typeof input !== "object") return null;
  const counts = {};
  for (const [key, value] of Object.entries(input)) {
    if (!ALLOWED_KEYS.has(key)) continue;
    if (!Number.isInteger(value) || value < 0 || value > 99999) continue;
    counts[key] = value;
  }
  return Object.keys(counts).length ? counts : null;
}

function hostOf(sender) {
  const raw = (sender && sender.url) || (sender && sender.tab && sender.tab.url) || "";
  try {
    return new URL(raw).hostname;
  } catch (_) {
    return "";
  }
}

function kindOf(host) {
  if (host === "klef.gwe.go.kr" || host.endsWith(".klef.go.kr") || host.endsWith(".klef.gwe.go.kr")) return "edufine";
  if (host === "neis.go.kr" || host.endsWith(".neis.go.kr")) return "neis";
  if (host === "eduptl.kr" || host.endsWith(".eduptl.kr")) return "portal";
  return "";
}

function pickKey(key, kinds) {
  for (const kind of kinds) {
    let best = null;
    for (const entry of tabs.values()) {
      if (entry.kind !== kind) continue;
      if (entry.counts[key] == null) continue;
      if (!best || entry.at > best.at) best = entry;
    }
    if (best) return best.counts[key];
  }
  return undefined;
}

function mergedCounts() {
  const counts = {};
  const approval = pickKey("edufineApproval", ["edufine", "portal"]);
  const progress = pickKey("edufineProgress", ["edufine", "portal"]);
  const pending = pickKey("neisPending", ["neis", "portal"]);
  const internal = pickKey("eduApproval", ["portal"]);
  if (approval != null) counts.edufineApproval = approval;
  if (progress != null) counts.edufineProgress = progress;
  if (pending != null) counts.neisPending = pending;
  if (internal != null) counts.eduApproval = internal;
  return counts;
}

function signatureOf(counts) {
  return JSON.stringify({
    edufineApproval: counts.edufineApproval || 0,
    edufineProgress: counts.edufineProgress || 0,
    neis: (counts.neisPending || 0) + (counts.eduApproval || 0)
  });
}

function messageOf(counts) {
  const edufineApproval = counts.edufineApproval || 0;
  const edufineProgress = counts.edufineProgress || 0;
  const neis = (counts.neisPending || 0) + (counts.eduApproval || 0);
  if (!edufineApproval && !edufineProgress && !neis) return "";
  return `에듀파인: 결재(긴급) ${edufineApproval}건, 진행 ${edufineProgress}건\n나이스: ${neis}건`;
}

function storageGet(key) {
  return new Promise((resolve) => {
    chrome.storage.local.get(key, (stored) => resolve(stored[key] || ""));
  });
}

function storageSet(value) {
  return new Promise((resolve) => {
    chrome.storage.local.set({ [STORAGE_KEY]: value }, resolve);
  });
}

// 트레이 앱의 스킨 알림창으로 보낸다. 트레이 앱이 받으면 true.
async function showCard(message) {
  try {
    const res = await fetch(`${TRAY_URL}/show`, { method: "POST", headers: TRAY_HEADERS, body: message });
    return res.ok;
  } catch (_) {
    return false;
  }
}

async function showNotification(message) {
  try {
    chrome.runtime.sendNativeMessage(HOST_NAME, { type: "settings", message }, () => {
      void chrome.runtime.lastError;
    });
  } catch (_) {}
  // 스킨 알림창이 뜨면 Windows 기본 알림은 띄우지 않는다.
  // 트레이 앱이 꺼져 있을 때만 Windows 기본 알림으로 대신 알린다.
  if (await showCard(message)) {
    await chrome.notifications.clear(NOTIFICATION_ID);
    return;
  }
  await chrome.notifications.clear(NOTIFICATION_ID);
  await chrome.notifications.create(NOTIFICATION_ID, {
    type: "basic",
    iconUrl: chrome.runtime.getURL("icon128.png"),
    title: "결재 건수",
    message,
    priority: 2
  });
}

function storageGetObj(key) {
  return new Promise((resolve) => {
    chrome.storage.local.get(key, (stored) => resolve(stored[key]));
  });
}

function normalizeSettings(input) {
  const minutes = input && (input.minutes === 5 || input.minutes === 10) ? input.minutes : 3;
  return { minutes, enabled: !(input && input.enabled === false) };
}

function readHostSettings() {
  return new Promise((resolve) => {
    try {
      chrome.runtime.sendNativeMessage(HOST_NAME, { type: "settings" }, (response) => {
        if (chrome.runtime.lastError || !response) {
          resolve(null);
          return;
        }
        resolve(normalizeSettings(response));
      });
    } catch (_) {
      resolve(null);
    }
  });
}

async function notificationsEnabled() {
  const stored = await storageGetObj(SETTINGS_KEY);
  return !(stored && stored.enabled === false);
}

async function syncSettings() {
  const next = await readHostSettings();
  if (!next) return;
  const current = await storageGetObj(SETTINGS_KEY);
  if (!(current && current.minutes === next.minutes && current.enabled === next.enabled)) {
    await new Promise((resolve) => {
      chrome.storage.local.set({ [SETTINGS_KEY]: next }, resolve);
    });
  }
  await armReadAlarm(next);
}

async function armReadAlarm(settings) {
  if (!settings || settings.enabled === false) {
    await chrome.alarms.clear("approval-read");
    return;
  }
  const current = await chrome.alarms.get("approval-read");
  if (current && current.periodInMinutes === settings.minutes) return;
  chrome.alarms.create("approval-read", { periodInMinutes: settings.minutes });
}

async function woken(tabId) {
  try {
    const stored = await chrome.storage.session.get("approvalWake");
    const at = stored.approvalWake && stored.approvalWake[String(tabId)];
    return typeof at === "number" && Date.now() - at < 20000;
  } catch (_) {
    return false;
  }
}

async function readOpenTabs() {
  let found = [];
  try {
    found = await chrome.tabs.query({
      url: ["https://*.eduptl.kr/*", "https://klef.gwe.go.kr/*", "https://*.klef.go.kr/*", "https://*.neis.go.kr/*"]
    });
  } catch (_) {
    return;
  }
  for (const tab of found) {
    if (!Number.isInteger(tab.id)) continue;
    try {
      await chrome.tabs.sendMessage(tab.id, { type: "read-now" });
    } catch (_) {
      try {
        const stored = await chrome.storage.session.get("approvalWake");
        const map = stored.approvalWake || {};
        map[String(tab.id)] = Date.now();
        await chrome.storage.session.set({ approvalWake: map });
        // 새로고침하면 작성 중인 내용이 날아갈 수 있으므로, 스크립트만 다시 넣는다.
        await chrome.scripting.executeScript({
          target: { tabId: tab.id, allFrames: true },
          files: ["content.js"]
        });
      } catch (_) {}
    }
  }
}

async function publish(force, periodic) {
  if (!(await notificationsEnabled())) return;
  const counts = mergedCounts();
  const message = messageOf(counts) || "표시할 결재 건수가 없습니다.";
  const signature = signatureOf(counts);
  const previous = await storageGet(STORAGE_KEY);
  if (!force && !periodic && signature === previous) return;
  await storageSet(signature);
  await showNotification(message);
}

chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
  if (message && message.type === "poll-refresh") {
    fetch(`${TRAY_URL}/refresh`, { headers: TRAY_HEADERS })
      .then((res) => res.text())
      .then((text) => sendResponse({ read: text.trim() === "1" }))
      .catch(() => sendResponse({ read: false }));
    return true;
  }
  if (!message || message.type !== "approval-counts") return;
  handleCounts(message, sender);
});

async function handleCounts(message, sender) {
  const tabId = sender.tab && sender.tab.id;
  if (!Number.isInteger(tabId)) return;
  const counts = cleanCounts(message.counts);
  if (!counts) return;
  const frameId = Number.isInteger(sender.frameId) ? sender.frameId : 0;
  const current = tabs.get(tabId) || { counts: {}, at: 0, kind: "" };
  const kind = kindOf(hostOf(sender)) || current.kind;
  tabs.set(tabId, {
    counts: { ...current.counts, ...counts },
    at: Date.now() + frameId / 1000,
    kind
  });
  const card = message.refresh === true || message.periodic === true || await woken(tabId);
  if (card) {
    const text = messageOf(mergedCounts()) || "표시할 결재 건수가 없습니다.";
    showCard(text);
    return;
  }
  publish(false, false);
}

chrome.tabs.onRemoved.addListener((tabId) => {
  if (!tabs.delete(tabId)) return;
  publish(false);
});

chrome.action.onClicked.addListener(async () => {
  if (!(await notificationsEnabled())) return;
  const message = messageOf(mergedCounts());
  showNotification(message || "표시할 결재 건수가 없습니다.");
});

chrome.alarms.create("approval-settings-sync", { periodInMinutes: 1 });
chrome.alarms.onAlarm.addListener((alarm) => {
  if (alarm.name === "approval-settings-sync") syncSettings();
  if (alarm.name === "approval-read") readOpenTabs();
});
syncSettings();
