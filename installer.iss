#define ExtensionId "dkdlpejfiooffmfmdpfnikhlklkllngd"
#define UpdateUrl "http://127.0.0.1:47331/update.xml"
#define MyAppVersion "1.0.5"

[Setup]
AppId={{B9F1E9B2-6C9B-4C7A-9B0E-1E6F7C9A1234}
AppName=결재 건수 알림
AppVersion={#MyAppVersion}
AppPublisher=edunotice
DefaultDirName={autopf}\ApprovalNotify
DisableProgramGroupPage=yes
PrivilegesRequired=admin
CloseApplications=no
OutputDir=dist
OutputBaseFilename=ApprovalNotifySetup 1.0.5
SetupIconFile=installer.ico
UninstallDisplayIcon={app}\installer.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableWelcomePage=no
AppComments=교육부·KERIS와 무관한 개인 제작 도구
ShowLanguageDialog=no

[Languages]
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"

[Messages]
korean.WelcomeLabel2=[name/ver]을(를) 설치합니다.%n%n※ 이 프로그램은 교육부·KERIS와 무관한 개인 제작 도구입니다.%n업무포털과 K-에듀파인 화면의 결재 건수만 읽어 이 PC에 알려 주며, 외부로 정보를 보내지 않습니다.%n%n계속하려면 [다음]을 누르세요.
korean.FinishedLabel=[name] 설치를 마쳤습니다.%n%n※ 교육부·KERIS와 무관한 개인 제작 도구입니다.
korean.FinishedLabelNoIcons=[name] 설치를 마쳤습니다.%n%n※ 교육부·KERIS와 무관한 개인 제작 도구입니다.

[Files]
; 설치 중에만 쓰고 {tmp}에만 풀리는 파일
Source: "check-domain.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "set-policy.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "serve-and-wait.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "fill-folder-dialog.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "dist\update.xml"; DestDir: "{tmp}"; Flags: dontcopy
Source: "dist\approval-notify.crx"; DestDir: "{tmp}"; Flags: dontcopy
; 수동 설치 안내 화면에서 "확장 폴더 열기"가 설치 전에도 바로 열 수 있도록
; 미리(설치 전에) {tmp}\approval-notify 에도 똑같이 풀어 둔다
Source: "approval-notify\manifest.json"; DestDir: "{tmp}\approval-notify"; Flags: dontcopy
Source: "approval-notify\background.js"; DestDir: "{tmp}\approval-notify"; Flags: dontcopy
Source: "approval-notify\content.js"; DestDir: "{tmp}\approval-notify"; Flags: dontcopy
Source: "approval-notify\icon16.png"; DestDir: "{tmp}\approval-notify"; Flags: dontcopy
Source: "approval-notify\icon32.png"; DestDir: "{tmp}\approval-notify"; Flags: dontcopy
Source: "approval-notify\icon48.png"; DestDir: "{tmp}\approval-notify"; Flags: dontcopy
Source: "approval-notify\icon128.png"; DestDir: "{tmp}\approval-notify"; Flags: dontcopy
; 설치 후에도 남아 있어야 하는 파일
Source: "remove-policy.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "installer.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "ApprovalNotifyTray.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "approval-settings-host.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "approval-notify\*"; DestDir: "{app}\approval-notify"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\결재 건수 알림"; Filename: "{app}\ApprovalNotifyTray.exe"; IconFilename: "{app}\installer.ico"

[Run]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{tmp}\set-policy.ps1"" -Id ""{#ExtensionId}"" -UpdateUrl ""{#UpdateUrl}"""; StatusMsg: "Microsoft Edge 확장 정책 등록 중..."; Flags: runhidden waituntilterminated; Check: DomainJoinedCheck
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{tmp}\serve-and-wait.ps1"" -Root ""{tmp}"" -ExtensionId ""{#ExtensionId}"" -TimeoutSeconds 300"; StatusMsg: "Edge 알림 확장 설치 확인 중... (최대 5분)"; Flags: runhidden waituntilterminated; Check: DomainJoinedCheck
Filename: "{app}\ApprovalNotifyTray.exe"; Flags: nowait runasoriginaluser

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Edge\NativeMessagingHosts\com.edunotice.approvalsettings"; ValueType: string; ValueName: ""; ValueData: "{app}\approval-settings-host.json"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "ApprovalNotify"; ValueData: """{app}\ApprovalNotifyTray.exe"""; Flags: uninsdeletevalue

[UninstallDelete]
Type: files; Name: "{app}\approval-settings-host.json"

[UninstallRun]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\remove-policy.ps1"" -Id ""{#ExtensionId}"""; RunOnceId: "RemovePolicy"; Flags: runhidden waituntilterminated

[Code]
var
  DomainJoined: Boolean;
  { 이미 Edge나 크롬에 이 확장을 LOCALAPPDATA 아래 ApprovalNotify 폴더에서 로드해 쓰는 중인지 }
  AlreadyLoaded: Boolean;
  ManualPage: TWizardPage;
  OpenBothButton: TNewButton;
  OpenChromeButton: TNewButton;
  CheckNowButton: TNewButton;
  StatusBadge: TNewStaticText;
  HintLabel: TNewStaticText;
  TimerID: LongWord;
  TimerRunning: Boolean;

function SetTimer(hWnd, nIDEvent, uElapse, lpTimerFunc: LongWord): LongWord;
  external 'SetTimer@user32.dll stdcall';
function KillTimer(hWnd, uIDEvent: LongWord): LongWord;
  external 'KillTimer@user32.dll stdcall';

function RunHiddenCapture(const Params, OutFile: String): Boolean;
var
  ResultCode: Integer;
begin
  Result := Exec(ExpandConstant('{cmd}'), '/C ' + Params + ' > "' + OutFile + '" 2>&1', '',
    SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function CheckDomainJoined(): Boolean;
var
  OutFile, Line: String;
  Lines: TArrayOfString;
begin
  Result := False;
  OutFile := ExpandConstant('{tmp}\domain-check-result.txt');
  if RunHiddenCapture('powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{tmp}\check-domain.ps1') + '"', OutFile) then
  begin
    if LoadStringsFromFile(OutFile, Lines) and (GetArrayLength(Lines) > 0) then
    begin
      Line := Trim(Lines[0]);
      Result := (Line = 'true');
    end;
  end;
end;

function DomainJoinedCheck(): Boolean;
begin
  Result := DomainJoined;
end;

function ProfileHasExtension(const ProfileDir: String): Boolean;
var
  Content: AnsiString;
begin
  Result := DirExists(ProfileDir + '\Extensions\{#ExtensionId}');
  if Result then Exit;
  if LoadStringFromFile(ProfileDir + '\Secure Preferences', Content) and (Pos('{#ExtensionId}', String(Content)) > 0) then
  begin
    Result := True;
    Exit;
  end;
  if LoadStringFromFile(ProfileDir + '\Preferences', Content) and (Pos('{#ExtensionId}', String(Content)) > 0) then
    Result := True;
end;

{ 설정 파일(Secure Preferences, Preferences)에 이 확장이 우리 폴더 경로로 등록돼 있는지.
  JSON 안의 경로는 역슬래시가 두 개(\\)로 적힌다. }
function ProfileLoadsOurFolder(const ProfileDir: String): Boolean;
var
  Content: AnsiString;
  Text, Needle: String;
begin
  Result := False;
  Needle := Lowercase('ApprovalNotify\\approval-notify');
  if LoadStringFromFile(ProfileDir + '\Secure Preferences', Content) then
  begin
    Text := Lowercase(String(Content));
    if (Pos('{#ExtensionId}', Text) > 0) and (Pos(Needle, Text) > 0) then
    begin
      Result := True;
      Exit;
    end;
  end;
  if LoadStringFromFile(ProfileDir + '\Preferences', Content) then
  begin
    Text := Lowercase(String(Content));
    Result := (Pos('{#ExtensionId}', Text) > 0) and (Pos(Needle, Text) > 0);
  end;
end;

{ UserDataDir 아래 프로필 중 하나라도 조건을 만족하는지. OurFolder가 참이면 우리 폴더에서 로드한 경우만 센다. }
function AnyProfile(const UserDataDir: String; OurFolder: Boolean): Boolean;
var
  FindRec: TFindRec;
  Dir: String;
begin
  Result := False;
  if not DirExists(UserDataDir) then Exit;
  if FindFirst(UserDataDir + '\*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0) and (FindRec.Name <> '.') and (FindRec.Name <> '..') then
        begin
          Dir := UserDataDir + '\' + FindRec.Name;
          if (OurFolder and ProfileLoadsOurFolder(Dir)) or ((not OurFolder) and ProfileHasExtension(Dir)) then
          begin
            Result := True;
            Exit;
          end;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

function IsExtensionInstalled(): Boolean;
begin
  Result := AnyProfile(ExpandConstant('{localappdata}\Microsoft\Edge\User Data'), False) or
    AnyProfile(ExpandConstant('{localappdata}\Google\Chrome\User Data'), False);
end;

{ 새 버전으로 덮어 설치할 때 수동 설치 안내를 건너뛰어도 되는지:
  우리 폴더가 있고, Edge나 크롬이 그 폴더에서 이 확장을 로드하고 있어야 한다.
  (설치 후 CurStepChanged에서 그 폴더를 새 파일로 바꾼다.) }
function CheckAlreadyLoaded(): Boolean;
begin
  Result := DirExists(ExpandConstant('{localappdata}\ApprovalNotify\approval-notify')) and
    (AnyProfile(ExpandConstant('{localappdata}\Microsoft\Edge\User Data'), True) or
     AnyProfile(ExpandConstant('{localappdata}\Google\Chrome\User Data'), True));
end;

procedure PrepareExtensionFolder;
var
  Dest: String;
begin
  Dest := ExpandConstant('{tmp}\approval-notify');
  ForceDirectories(Dest);
  CopyFile(ExpandConstant('{tmp}\manifest.json'), Dest + '\manifest.json', False);
  CopyFile(ExpandConstant('{tmp}\background.js'), Dest + '\background.js', False);
  CopyFile(ExpandConstant('{tmp}\content.js'), Dest + '\content.js', False);
  CopyFile(ExpandConstant('{tmp}\icon16.png'), Dest + '\icon16.png', False);
  CopyFile(ExpandConstant('{tmp}\icon32.png'), Dest + '\icon32.png', False);
  CopyFile(ExpandConstant('{tmp}\icon48.png'), Dest + '\icon48.png', False);
  CopyFile(ExpandConstant('{tmp}\icon128.png'), Dest + '\icon128.png', False);
end;

procedure UpdateStatusBadge;
begin
  if StatusBadge = nil then Exit;
  if IsExtensionInstalled() then
  begin
    StatusBadge.Caption := '●  설치 확인됨!';
    StatusBadge.Font.Color := clGreen;
  end
  else
  begin
    StatusBadge.Caption := '●  아직 확인되지 않음';
    StatusBadge.Font.Color := $808080;
  end;
end;

procedure TimerProc(H: LongWord; Msg, IDEvent, Time: LongWord);
begin
  UpdateStatusBadge;
end;

procedure StartStatusTimer;
begin
  if not TimerRunning then
  begin
    TimerID := SetTimer(0, 0, 1500, CreateCallback(@TimerProc));
    TimerRunning := True;
  end;
end;

procedure StopStatusTimer;
begin
  if TimerRunning then
  begin
    KillTimer(0, TimerID);
    TimerRunning := False;
  end;
end;

procedure CheckNowButtonClick(Sender: TObject);
begin
  UpdateStatusBadge;
end;

procedure CopyManualExtension();
var
  Dest: String;
begin
  Dest := ExpandConstant('{localappdata}\ApprovalNotify\approval-notify');
  ForceDirectories(Dest);
  CopyFile(ExpandConstant('{tmp}\approval-notify\manifest.json'), Dest + '\manifest.json', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\background.js'), Dest + '\background.js', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\content.js'), Dest + '\content.js', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\icon16.png'), Dest + '\icon16.png', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\icon32.png'), Dest + '\icon32.png', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\icon48.png'), Dest + '\icon48.png', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\icon128.png'), Dest + '\icon128.png', False);
end;

procedure OpenBothButtonClick(Sender: TObject);
var
  ResultCode: Integer;
  Dest: String;
begin
  { Edge/Chrome는 보안상 edge:// 내부 페이지를 명령줄 인자로 주면 무시하고 새 탭을 연다.
    그래서 주소를 클립보드에 복사해 두고, 사용자가 주소창에 붙여넣게 한다. }
  Dest := ExpandConstant('{localappdata}\ApprovalNotify\approval-notify');
  ForceDirectories(Dest);
  CopyFile(ExpandConstant('{tmp}\approval-notify\manifest.json'), Dest + '\manifest.json', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\background.js'), Dest + '\background.js', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\content.js'), Dest + '\content.js', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\icon16.png'), Dest + '\icon16.png', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\icon32.png'), Dest + '\icon32.png', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\icon48.png'), Dest + '\icon48.png', False);
  CopyFile(ExpandConstant('{tmp}\approval-notify\icon128.png'), Dest + '\icon128.png', False);
  if Sender = OpenChromeButton then
    ExecAsOriginalUser(ExpandConstant('{cmd}'), '/C powershell -NoProfile -Command "Set-Clipboard -Value ''chrome://extensions/''"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode)
  else
    ExecAsOriginalUser(ExpandConstant('{cmd}'), '/C powershell -NoProfile -Command "Set-Clipboard -Value ''edge://extensions/''"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  ExecAsOriginalUser(ExpandConstant('{cmd}'), '/C start "" powershell -NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{tmp}\fill-folder-dialog.ps1') + '" -Folder "' + Dest + '"', '', SW_HIDE, ewNoWait, ResultCode);
  if Sender = OpenChromeButton then
    ExecAsOriginalUser(ExpandConstant('{cmd}'), '/C start chrome', '', SW_HIDE, ewNoWait, ResultCode)
  else
    ExecAsOriginalUser(ExpandConstant('{cmd}'), '/C start msedge', '', SW_HIDE, ewNoWait, ResultCode);
end;

procedure InitializeWizard;
var
  InfoLabel: TNewStaticText;
  StepsLabel: TNewStaticText;
begin
  ExtractTemporaryFile('check-domain.ps1');
  ExtractTemporaryFile('set-policy.ps1');
  ExtractTemporaryFile('serve-and-wait.ps1');
  ExtractTemporaryFile('fill-folder-dialog.ps1');
  ExtractTemporaryFile('update.xml');
  ExtractTemporaryFile('approval-notify.crx');
  ExtractTemporaryFile('manifest.json');
  ExtractTemporaryFile('background.js');
  ExtractTemporaryFile('content.js');
  ExtractTemporaryFile('icon16.png');
  ExtractTemporaryFile('icon32.png');
  ExtractTemporaryFile('icon48.png');
  ExtractTemporaryFile('icon128.png');
  PrepareExtensionFolder;


  DomainJoined := CheckDomainJoined();
  AlreadyLoaded := (not DomainJoined) and CheckAlreadyLoaded();

  ManualPage := CreateCustomPage(wpSelectDir, '수동 설치 안내',
    '이 PC는 자동 설치를 지원하지 않습니다 - 아래 버튼 한 번이면 준비가 끝납니다');

  InfoLabel := TNewStaticText.Create(ManualPage);
  InfoLabel.Parent := ManualPage.Surface;
  InfoLabel.Left := 0;
  InfoLabel.Top := 0;
  InfoLabel.Width := ManualPage.SurfaceWidth;
  InfoLabel.AutoSize := False;
  InfoLabel.WordWrap := True;
  InfoLabel.Height := ScaleY(22);
  InfoLabel.Caption :=
    '아래 버튼을 누르면 해당 브라우저가 열립니다.';

  OpenBothButton := TNewButton.Create(ManualPage);
  OpenBothButton.Parent := ManualPage.Surface;
  OpenBothButton.Left := 0;
  OpenBothButton.Top := InfoLabel.Top + InfoLabel.Height + ScaleY(6);
  OpenBothButton.Width := ScaleX(260);
  OpenBothButton.Height := ScaleY(28);
  OpenBothButton.Caption := 'Microsoft Edge 열기';
  OpenBothButton.OnClick := @OpenBothButtonClick;

  OpenChromeButton := TNewButton.Create(ManualPage);
  OpenChromeButton.Parent := ManualPage.Surface;
  OpenChromeButton.Left := 0;
  OpenChromeButton.Top := OpenBothButton.Top + OpenBothButton.Height + ScaleY(6);
  OpenChromeButton.Width := ScaleX(260);
  OpenChromeButton.Height := ScaleY(28);
  OpenChromeButton.Caption := '크롬브라우저 열기';
  OpenChromeButton.OnClick := @OpenBothButtonClick;

  StepsLabel := TNewStaticText.Create(ManualPage);
  StepsLabel.Parent := ManualPage.Surface;
  StepsLabel.Left := 0;
  StepsLabel.Top := OpenChromeButton.Top + OpenChromeButton.Height + ScaleY(16);
  StepsLabel.Width := ManualPage.SurfaceWidth;
  StepsLabel.AutoSize := False;
  StepsLabel.WordWrap := True;
  StepsLabel.Height := ScaleY(130);
  StepsLabel.Caption :=
    '1. 주소창을 클릭하고 Ctrl+V 후 Enter' + #13#10 +
    '   - Microsoft Edge: edge://extensions' + #13#10 +
    '   - 크롬브라우저: chrome://extensions' + #13#10 +
    '2. "개발자 모드"를 켭니다. (Edge: 왼쪽 아래, 크롬: 오른쪽 상단)' + #13#10 +
    '3. "압축 풀린 파일 로드" 또는 "압축해제된 확장 프로그램을 로드합니다"를 누릅니다. 폴더선택 버튼을 누릅니다.' + #13#10 +
    '4. 업무포털 또는 K-에듀파인을 새로고침 하거나 로그인하세요.';

  StatusBadge := TNewStaticText.Create(ManualPage);
  StatusBadge.Parent := ManualPage.Surface;
  StatusBadge.Left := 0;
  StatusBadge.Top := StepsLabel.Top + StepsLabel.Height + ScaleY(10);
  StatusBadge.Width := ScaleX(200);
  StatusBadge.AutoSize := False;
  StatusBadge.Caption := '●  아직 확인되지 않음';
  StatusBadge.Font.Color := $808080;

  CheckNowButton := TNewButton.Create(ManualPage);
  CheckNowButton.Parent := ManualPage.Surface;
  CheckNowButton.Left := StatusBadge.Left + StatusBadge.Width + ScaleX(10);
  CheckNowButton.Top := StatusBadge.Top - ScaleY(4);
  CheckNowButton.Width := ScaleX(110);
  CheckNowButton.Height := ScaleY(23);
  CheckNowButton.Caption := '지금 확인하기';
  CheckNowButton.OnClick := @CheckNowButtonClick;

  HintLabel := TNewStaticText.Create(ManualPage);
  HintLabel.Parent := ManualPage.Surface;
  HintLabel.Left := 0;
  HintLabel.Top := StatusBadge.Top + ScaleY(22);
  HintLabel.Width := ManualPage.SurfaceWidth;
  HintLabel.AutoSize := False;
  HintLabel.WordWrap := True;
  HintLabel.Height := ScaleY(28);
  HintLabel.Font.Color := $808080;
  HintLabel.Caption := '설치가 확인되면 위 상태가 자동으로 바뀝니다. (몇 초마다 자동 확인)';
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if PageID = ManualPage.ID then
    Result := DomainJoined or AlreadyLoaded;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpFinished) and AlreadyLoaded then
  begin
    WizardForm.FinishedLabel.Caption := WizardForm.FinishedLabel.Caption + #13#10#13#10 +
      'Edge·크롬에 설치된 확장도 새 버전 파일로 바꿨습니다. ' +
      '브라우저를 다시 시작하거나, 확장 관리 화면에서 이 확장의 새로고침 버튼을 누르면 적용됩니다.';
    WizardForm.AdjustLabelHeight(WizardForm.FinishedLabel);
  end;
  if (ManualPage <> nil) and (CurPageID = ManualPage.ID) then
  begin
    UpdateStatusBadge;
    StartStatusTimer;
  end
  else
  begin
    StopStatusTimer;
  end;
end;

procedure DeinitializeSetup();
begin
  StopStatusTimer;
end;

function JsonEscape(const Value: String): String;
var
  I: Integer;
begin
  Result := '';
  for I := 1 to Length(Value) do
  begin
    if Value[I] = '\' then
      Result := Result + '\\'
    else if Value[I] = '"' then
      Result := Result + '\"'
    else
      Result := Result + Value[I];
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  HostPath, Json: String;
  ResultCode: Integer;
begin
  if CurStep = ssInstall then
  begin
    Exec(ExpandConstant('{cmd}'), '/C taskkill /F /IM ApprovalNotifyTray.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Exit;
  end;
  if CurStep <> ssPostInstall then
    Exit;
  HostPath := ExpandConstant('{app}\approval-settings-host.exe');
  Json :=
    '{' + #13#10 +
    '  "name": "com.edunotice.approvalsettings",' + #13#10 +
    '  "description": "approval notify interval",' + #13#10 +
    '  "path": "' + JsonEscape(HostPath) + '",' + #13#10 +
    '  "type": "stdio",' + #13#10 +
    '  "allowed_origins": [' + #13#10 +
    '    "chrome-extension://dkdlpejfiooffmfmdpfnikhlklkllngd/"' + #13#10 +
    '  ]' + #13#10 +
    '}' + #13#10;
  SaveStringToFile(ExpandConstant('{app}\approval-settings-host.json'), Json, False);

  { 수동 설치(압축 풀린 확장 로드)로 쓰던 폴더가 있으면 새 확장 파일로 바꿔 둔다.
    Edge/크롬을 다시 시작하면 새 버전이 적용된다. }
  if DirExists(ExpandConstant('{localappdata}\ApprovalNotify\approval-notify')) then
    CopyManualExtension();
end;
