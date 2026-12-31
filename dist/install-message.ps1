Add-Type -AssemblyName PresentationFramework
Set-Clipboard -Value 'C:\edunotice\approval-notify'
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
