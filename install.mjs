import { execFileSync, spawn } from "child_process";
import fs from "fs";
import http from "http";
import path from "path";
import { fileURLToPath } from "url";

const root = path.dirname(fileURLToPath(import.meta.url));
const distDir = path.join(root, "dist");
const crxPath = path.join(distDir, "approval-notify.crx");
const updatePath = path.join(distDir, "update.xml");
const edgeUserData = path.join(
  process.env.LOCALAPPDATA,
  "Microsoft",
  "Edge",
  "User Data"
);
const showDialog = !process.argv.includes("--no-dialog");
const port = 47331;

function writeUpdateXml(id, version, port) {
  const xml = `<?xml version='1.0' encoding='UTF-8'?>
<gupdate xmlns='http://www.google.com/update2/response' protocol='2.0'>
  <app appid='${id}'>
    <updatecheck codebase='http://127.0.0.1:${port}/approval-notify.crx' version='${version}' />
  </app>
</gupdate>
`;
  fs.writeFileSync(updatePath, xml);
  return `http://127.0.0.1:${port}/update.xml`;
}

function registerPolicy(id, updateUrl) {
  const requestPath = path.join(distDir, "policy-request.json");
  const okPath = path.join(distDir, "policy-ok.txt");
  fs.writeFileSync(requestPath, JSON.stringify({ id, updateUrl }));
  fs.rmSync(okPath, { force: true });
  console.log("관리자 권한 확인 창에서 예를 눌러 주세요.");
  const script = path.join(root, "register-policy.ps1");
  execFileSync(
    "powershell",
    [
      "-NoProfile",
      "-Command",
      `Start-Process -FilePath powershell -Verb RunAs -Wait -WindowStyle Hidden -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File','${script}'`
    ],
    { stdio: "inherit" }
  );
  if (!fs.existsSync(okPath)) throw new Error("정책 등록이 끝나지 않았습니다.");
  fs.writeFileSync(
    path.join(distDir, "policy.json"),
    JSON.stringify({ id, updateUrl }, null, 2)
  );
}

function extensionInstalled(id) {
  if (!fs.existsSync(edgeUserData)) return false;
  for (const entry of fs.readdirSync(edgeUserData, { withFileTypes: true })) {
    if (!entry.isDirectory()) continue;
    const marker = path.join(edgeUserData, entry.name, "Extensions", id);
    if (fs.existsSync(marker)) return true;
  }
  return false;
}

function showMessage() {
  const scriptPath = path.join(distDir, "install-message.ps1");
  const script = `
Add-Type -AssemblyName PresentationFramework
[System.Windows.MessageBox]::Show(@'
결재 건수 알림 설치를 등록했습니다.

1. 이 안내를 닫습니다.
2. 작업 표시줄의 Edge 아이콘에서 Microsoft Edge 닫기를 선택합니다. 창만 닫으면 백그라운드에 남을 수 있습니다.
3. Edge를 다시 엽니다.
4. 업무포털 또는 K-에듀파인 탭을 새로고침합니다.

로그인 상태는 유지됩니다. 개발자 모드는 누르지 않아도 됩니다.
이 설치 창은 Edge를 다시 연 뒤 알림 확장이 확인되면 닫힙니다.
'@, '결재 건수 알림')
`;
  fs.writeFileSync(scriptPath, "\uFEFF" + script.trimStart(), "utf8");
  spawn(
    "powershell",
    ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath],
    { detached: true, stdio: "ignore" }
  ).unref();
}

function machineCanForceInstall() {
  try {
    const joined = execFileSync(
      "powershell",
      ["-NoProfile", "-Command", "(Get-CimInstance Win32_ComputerSystem).PartOfDomain"],
      { encoding: "utf8" }
    );
    return /True/i.test(joined);
  } catch {
    return false;
  }
}

function showManualGuide(folder) {
  const scriptPath = path.join(distDir, "install-message.ps1");
  const script = `
Add-Type -AssemblyName PresentationFramework
Set-Clipboard -Value '${folder.replace(/'/g, "''")}'
[System.Windows.MessageBox]::Show(@'
이 PC는 회사 도메인에 가입되어 있지 않습니다.
Edge가 스토어 밖 확장의 자동 설치를 막아, 정책 설치는 [BLOCKED]로 남습니다.

확장 프로그램 페이지를 열어 두었고, 폴더 주소는 복사해 두었습니다.
한 번만 하면 이후에는 Edge를 보통처럼 열면 됩니다.

1. 왼쪽의 개발자 모드를 켭니다.
2. 압축 해제된 확장 로드를 누릅니다.
3. 폴더 창에서 Ctrl+V 로 주소를 붙여넣고 폴더 선택을 누릅니다.

그다음 업무포털 또는 K-에듀파인 탭을 새로고침합니다.
결재 건수가 있으면 오른쪽 아래에 알림이 나타납니다.
'@, '결재 건수 알림')
`;
  fs.writeFileSync(scriptPath, "\uFEFF" + script.trimStart(), "utf8");
  spawn(
    "powershell",
    ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath],
    { detached: true, stdio: "ignore" }
  ).unref();
}

execFileSync(process.execPath, [path.join(root, "build-crx.mjs")], { stdio: "inherit" });
const id = fs.readFileSync(path.join(distDir, "extension-id.txt"), "utf8").trim();
const version = fs.readFileSync(path.join(distDir, "version.txt"), "utf8").trim();

if (!machineCanForceInstall()) {
  const folder = path.join(root, "approval-notify");
  console.log("DOMAIN_REQUIRED");
  console.log(folder);
  spawn(
    "powershell",
    ["-NoProfile", "-Command", "Start-Process msedge 'edge://extensions/'"],
    { detached: true, stdio: "ignore" }
  ).unref();
  showManualGuide(folder);
  process.exit(0);
}

const updateUrl = writeUpdateXml(id, version, port);
registerPolicy(id, updateUrl);

const crx = fs.readFileSync(crxPath);
const xml = fs.readFileSync(updatePath);
const server = http.createServer((request, response) => {
  const pathname = new URL(request.url, updateUrl).pathname;
  console.log(`${request.method} ${pathname}`);
  if (pathname === "/update.xml") {
    response.writeHead(200, {
      "Content-Type": "text/xml; charset=utf-8",
      "Content-Length": xml.length,
      "Cache-Control": "no-cache"
    });
    response.end(xml);
    return;
  }
  if (pathname === "/approval-notify.crx") {
    response.writeHead(200, {
      "Content-Type": "application/x-chrome-extension",
      "Content-Length": crx.length,
      "Cache-Control": "no-cache"
    });
    response.end(crx);
    return;
  }
  response.writeHead(404);
  response.end();
});

await new Promise((resolve) => server.listen(port, "127.0.0.1", resolve));
console.log(`SERVER_READY ${port} ${id}`);
if (showDialog) showMessage();

const started = Date.now();
const limit = 60 * 60 * 1000;
while (Date.now() - started < limit) {
  await new Promise((resolve) => setTimeout(resolve, 2000));
  if (extensionInstalled(id)) {
    console.log("INSTALL_CONFIRMED");
    await new Promise((resolve) => setTimeout(resolve, 15000));
    server.close();
    process.exit(0);
  }
}
console.log("INSTALL_TIMEOUT");
server.close();
process.exit(1);
