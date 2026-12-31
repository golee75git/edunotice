import { execFileSync } from "child_process";
import path from "path";
import { fileURLToPath } from "url";

const root = path.dirname(fileURLToPath(import.meta.url));
const script = path.join(root, "unregister-policy.ps1");
console.log("관리자 권한 확인 창에서 예를 눌러 주세요.");
execFileSync(
  "powershell",
  [
    "-NoProfile",
    "-Command",
    `Start-Process -FilePath powershell -Verb RunAs -Wait -WindowStyle Hidden -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File','${script}'`
  ],
  { stdio: "inherit" }
);
console.log("정책에서 결재 건수 알림을 제거했습니다. Edge를 완전히 닫았다가 다시 열면 확장이 사라집니다.");
