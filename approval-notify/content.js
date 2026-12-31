(function () {
  "use strict";

  if (window.__approvalCountWatch) return;
  window.__approvalCountWatch = true;

  const FIELDS = [
    { key: "neisPending", label: "미결/협조함" },
    { key: "eduApproval", label: "내부승인(요청)" },
    { key: "edufineApproval", label: "결재(긴급)" },
    { key: "edufineProgress", label: "문서진행" }
  ];

  function escapeRegExp(value) {
    return value.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
  }

  // 글자 사이 띄어쓰기("결재 (긴급)", "문서 진행")와 숫자 앞의 콜론("결재(긴급) : 3")도 허용한다.
  function labelPattern(label) {
    return [...label.replace(/\s+/g, "")].map(escapeRegExp).join("[\\s\\u00a0]*");
  }

  function readCount(text, field) {
    const pattern = new RegExp(
      labelPattern(field.label) + "[\\s\\u00a0:：]{0,20}(\\d{1,5})"
    );
    const match = text.match(pattern);
    if (!match) return null;
    const count = Number(match[1]);
    return Number.isInteger(count) ? count : null;
  }

  function readEdufinePair(text) {
    const at = text.search(/에듀파인/);
    const slice = at < 0 ? text : text.slice(at, at + 700);
    const approval = slice.match(/결재\s*\(긴급\)/);
    const progress = slice.match(/문서진행/);
    const marks = [];
    if (approval) marks.push({ key: "edufineApproval", index: approval.index, length: approval[0].length });
    if (progress) marks.push({ key: "edufineProgress", index: progress.index, length: progress[0].length });
    if (!marks.length) return {};
    marks.sort((a, b) => a.index - b.index);
    const counts = {};
    const numberRe = /(\d{1,5})(?:\(\d{1,5}\))?/g;
    numberRe.lastIndex = marks[0].index + marks[0].length;
    for (const mark of marks) {
      const found = numberRe.exec(slice);
      if (!found) break;
      const count = Number(found[1]);
      if (Number.isInteger(count)) counts[mark.key] = count;
    }
    return counts;
  }

  function readCounts() {
    let text = "";
    try {
      text = document.body ? document.body.innerText : "";
    } catch (_) {
      return null;
    }
    if (!text) return null;

    const counts = {};
    for (const field of FIELDS) {
      const count = readCount(text, field);
      if (count == null) continue;
      counts[field.key] = count;
    }
    if (location.hostname.endsWith("eduptl.kr")) {
      const paired = readEdufinePair(text);
      if (counts.edufineApproval == null && paired.edufineApproval != null) {
        counts.edufineApproval = paired.edufineApproval;
      }
      if (counts.edufineProgress == null && paired.edufineProgress != null) {
        counts.edufineProgress = paired.edufineProgress;
      }
    }
    return Object.keys(counts).length ? counts : null;
  }

  const SETTINGS_KEY = "approvalNotifySettings";
  // 이 문서가 열린 시각. 스크립트를 다시 넣어도 같은 문서면 값이 같다.
  const LOADED_AT = Math.round(performance.timeOrigin || 0);
  let timer = 0;
  let interval = 0;
  let refreshPoll = 0;
  let enabled = true;
  let intervalMs = 3 * 60 * 1000;

  function stop() {
    window.clearTimeout(timer);
    window.clearInterval(interval);
    window.clearInterval(refreshPoll);
    document.removeEventListener("click", schedule, true);
  }

  function arm() {
    window.clearInterval(interval);
    interval = 0;
    if (!enabled) return;
    interval = window.setInterval(() => publish(true), intervalMs);
  }

  function applySettings(stored) {
    const minutes = stored && (stored.minutes === 5 || stored.minutes === 10) ? stored.minutes : 3;
    enabled = !(stored && stored.enabled === false);
    intervalMs = minutes * 60 * 1000;
    arm();
  }

  function publish(periodic) {
    if (!enabled) return;
    const counts = readCounts();
    if (!counts) return;
    try {
      chrome.runtime.sendMessage({
        type: "approval-counts",
        counts,
        loadedAt: LOADED_AT,
        periodic: periodic === true
      }).catch(() => {});
    } catch (_) {
      stop();
    }
  }

  function schedule() {
    if (!enabled) return;
    window.clearTimeout(timer);
    timer = window.setTimeout(publish, 800);
  }

  try {
    chrome.storage.onChanged.addListener((changes, area) => {
      if (area !== "local" || !changes[SETTINGS_KEY]) return;
      applySettings(changes[SETTINGS_KEY].newValue);
    });
    chrome.storage.local.get(SETTINGS_KEY, (stored) => {
      applySettings(stored[SETTINGS_KEY]);
    });
  } catch (_) {
    arm();
  }

  function askRefresh() {
    try {
      chrome.runtime.sendMessage({ type: "poll-refresh" }).then((response) => {
        if (!response || response.read !== true || !enabled) return;
        const counts = readCounts();
        if (!counts) return;
        chrome.runtime.sendMessage({
          type: "approval-counts",
          counts,
          loadedAt: LOADED_AT,
          refresh: true
        }).catch(() => {});
      }).catch(() => {});
    } catch (_) {
      stop();
    }
  }

  try {
    chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
      if (!message || message.type !== "read-now") return;
      publish(true);
      sendResponse({ ok: true });
    });
  } catch (_) {
    stop();
  }

  publish();
  refreshPoll = window.setInterval(askRefresh, 1000);
  document.addEventListener("click", schedule, true);
})();
