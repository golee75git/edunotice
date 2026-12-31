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

const EDUFINE_KEYS = ["edufineApproval", "edufineProgress"];
const STATE_KEY = "approvalFrameState";

// 화면(프레임)마다 따로 기록한다. 키는 "탭ID:프레임ID".
// since[key]는 그 화면의 값이 마지막으로 "바뀐" 시각이다. 같은 숫자를 다시 보내면 그대로 둔다.
const frames = new Map();
// K-에듀파인 화면이 마지막으로 읽은 값. 에듀파인 창을 닫아도 남아 있다가,
// 업무포털 값이 그 뒤에 실제로 바뀌었을 때(새로고침 등)만 업무포털 값에 자리를 내준다.
let sticky = {};

const ready = (async () => {
  try {
    const stored = await chrome.storage.session.get(STATE_KEY);
    const state = stored[STATE_KEY];
    if (state && Array.isArray(state.frames)) {
      for (const [id, entry] of state.frames) frames.set(id, entry);
    }
    if (state && state.sticky && typeof state.sticky === "object") sticky = state.sticky;
  } catch (_) {}
})();

function saveState() {
  try {
    chrome.storage.session.set({ [STATE_KEY]: { frames: [...frames], sticky } }).catch(() => {});
  } catch (_) {}
}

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

// kind 화면들 가운데 key 값을 가진 것을 고른다. order는 비교할 시각("at" 또는 "since").
function newestOf(key, kind, order) {
  let best = null;
  let bestAt = -1;
  for (const entry of frames.values()) {
    if (entry.kind !== kind || entry.counts[key] == null) continue;
    const at = order === "since" ? (entry.since[key] || 0) : entry.at;
    if (at > bestAt) {
      best = entry;
      bestAt = at;
    }
  }
  return best ? { value: best.counts[key], at: bestAt } : null;
}

function pickKey(key, kinds) {
  for (const kind of kinds) {
    const found = newestOf(key, kind, "at");
    if (found) return found.value;
  }
  return undefined;
}

function pickEdufineKey(key) {
  const live = newestOf(key, "edufine", "at");
  if (live) return live.value;
  const portal = newestOf(key, "portal", "since");
  const kept = sticky[key];
  if (kept && (!portal || kept.at >= portal.at)) return kept.value;
  return portal ? portal.value : undefined;
}

function mergedCounts() {
  const counts = {};
  const approval = pickEdufineKey("edufineApproval");
  const progress = pickEdufineKey("edufineProgress");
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
  await ready;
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
  const kind = kindOf(hostOf(sender));
  if (!kind) return;
  await ready;
  const frameId = Number.isInteger(sender.frameId) ? sender.frameId : 0;
  const id = `${tabId}:${frameId}`;
  const now = Date.now();
  let entry = frames.get(id);
  // 같은 프레임이 다른 사이트로 넘어갔으면 이전 사이트의 숫자는 버린다.
  if (!entry || entry.kind !== kind) entry = { tabId, kind, counts: {}, since: {}, at: 0, loadedAt: 0 };
  // 문서가 새로 열렸으면(새로고침·페이지 이동) 서버에서 새로 받은 값이므로 같은 숫자라도 "바뀐 값"으로 본다.
  // 스크립트만 다시 넣거나 주소 뒤 #만 바뀐 경우는 문서 시작 시각이 같아서 해당하지 않는다.
  const loadedAt = Number.isFinite(message.loadedAt) ? message.loadedAt : 0;
  const fresh = loadedAt !== entry.loadedAt;
  for (const [key, value] of Object.entries(counts)) {
    if (fresh || entry.counts[key] !== value) entry.since[key] = now;
    entry.counts[key] = value;
    if (kind === "edufine" && EDUFINE_KEYS.includes(key)) sticky[key] = { value, at: now };
  }
  entry.loadedAt = loadedAt;
  entry.at = now;
  frames.set(id, entry);
  saveState();
  const card = message.refresh === true || message.periodic === true || await woken(tabId);
  if (card) {
    const text = messageOf(mergedCounts()) || "표시할 결재 건수가 없습니다.";
    showCard(text);
    return;
  }
  publish(false, false);
}

async function dropTab(tabId) {
  await ready;
  let removed = false;
  for (const [id, entry] of frames) {
    if (entry.tabId !== tabId) continue;
    frames.delete(id);
    removed = true;
  }
  if (!removed) return;
  saveState();
  publish(false);
}

chrome.tabs.onRemoved.addListener((tabId) => {
  dropTab(tabId);
});

chrome.action.onClicked.addListener(async () => {
  if (!(await notificationsEnabled())) return;
  await ready;
  const message = messageOf(mergedCounts());
  showNotification(message || "표시할 결재 건수가 없습니다.");
});

chrome.alarms.create("approval-settings-sync", { periodInMinutes: 1 });
chrome.alarms.onAlarm.addListener((alarm) => {
  if (alarm.name === "approval-settings-sync") syncSettings();
  if (alarm.name === "approval-read") readOpenTabs();
});
syncSettings();
