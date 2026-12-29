#define MyAppName "RoutePilot"
#ifndef MyAppVersion
#define MyAppVersion "1.0.42"
#endif
#define MyAppPublisher "RoutePilot"
#define MyAppExeName "HotspotManager.exe"

[Setup]
AppId={{A8D3C3C8-8CA2-4D9B-9A2E-7B7E9AFB2C13}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\RoutePilot
DefaultGroupName={#MyAppName}
UsePreviousGroup=no
DisableProgramGroupPage=yes
OutputDir=..\artifacts
OutputBaseFilename=Setup_{#MyAppVersion}
SetupIconFile=..\Assets\mobile-hotspot.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[UninstallRun]
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN RoutePilot.Logon /F"; Flags: runhidden waituntilterminated

[InstallDelete]
Type: files; Name: "{commonprograms}\Hotspot Manager\Hotspot Manager.lnk"
Type: files; Name: "{autodesktop}\Hotspot Manager.lnk"; Tasks: desktopicon

[Icons]
Name: "{group}\RoutePilot"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\RoutePilot"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch RoutePilot"; WorkingDir: "{app}"; Verb: "runas"; Flags: postinstall shellexec nowait skipifsilent

[Code]
const
  NpcapFile = 'npcap-1.90.exe';
  NpcapUrl = 'https://npcap.com/dist/npcap-1.90.exe';
  NpcapHash = '682b57e1c05ef375931975c9d6ded40888f4bfdf9f4b11571e654f962f1199b6';

function LocalText(EnglishText, ArabicText: String): String;
begin
  if ActiveLanguage = 'arabic' then Result := ArabicText
  else Result := EnglishText;
end;

function HasNpcap: Boolean;
begin
  Result :=
    RegValueExists(HKLM64, 'SYSTEM\CurrentControlSet\Services\npcap', 'ImagePath') and
    FileExists(ExpandConstant('{sysnative}\Npcap\wpcap.dll')) and
    FileExists(ExpandConstant('{sysnative}\Npcap\Packet.dll'));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  PreviousText: String;
begin
  Result := '';
  if HasNpcap then Exit;

  if WizardSilent then
  begin
    Result := 'Install Npcap from https://npcap.com/#download before running silent setup.';
    Exit;
  end;

  PreviousText := WizardForm.PreparingLabel.Caption;
  try
    try
      WizardForm.PreparingLabel.Caption := LocalText(
        'Downloading and verifying Npcap from npcap.com...',
        'جارٍ تنزيل Npcap من الموقع الرسمي والتحقق من الملف...');
      WizardForm.PreparingLabel.Update;
      DownloadTemporaryFile(NpcapUrl, NpcapFile, NpcapHash, nil);
      WizardForm.PreparingLabel.Caption := LocalText(
        'Complete the Npcap wizard to continue.', 'أكمل معالج تثبيت Npcap للمتابعة.');
      WizardForm.PreparingLabel.Update;
      if not Exec(ExpandConstant('{tmp}\') + NpcapFile, '', ExpandConstant('{tmp}'),
        SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then
        Result := SysErrorMessage(Code)
      else if (Code = 3010) or (Code = 350) then
      begin
        NeedsRestart := True;
        Result := LocalText('Restart Windows and run Setup again to finish installing.',
          'أعد تشغيل ويندوز ثم شغّل برنامج التثبيت مرة أخرى لإكمال التثبيت.');
      end
      else if Code <> 0 then
        Result := LocalText('Npcap installation did not complete. Retry. Exit code ',
          'لم يكتمل تثبيت Npcap. حاول مرة أخرى. رمز الخروج ') + IntToStr(Code)
      else if not HasNpcap then
        Result := LocalText('Npcap driver or libraries missing. Repair Npcap and retry.',
          'تعريف Npcap أو مكتباته غير موجودة. أصلح تثبيت Npcap وحاول مرة أخرى.');
    except
      Result := LocalText('Could not download or verify Npcap. Check your connection and retry.',
        'تعذّر تنزيل Npcap أو التحقق منه. راجع اتصال الإنترنت وحاول مرة أخرى.') +
        Chr(13) + Chr(10) + GetExceptionMessage;
    end;
  finally
    WizardForm.PreparingLabel.Caption := PreviousText;
  end;
  if Result <> '' then Log('Npcap: ' + Result);
end;
