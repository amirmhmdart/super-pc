; Super PC installer (Inno Setup 6)
; Per-user install: no admin needed to install. Super PC asks for admin (UAC) only for the few tasks that need it.

#define AppName "Super PC"
#define AppVersion "1.4.0"
#define AppExe "SuperPC.exe"
#define BuildDir "..\src\bin\Release\net48"

[Setup]
AppId={{6B1F3C2E-8D4A-4E7B-9C51-5E2A7F0D9A11}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Amir Mohamed
AppPublisherURL=https://github.com/amirmhmdart/super-pc
AppSupportURL=https://github.com/amirmhmdart/super-pc/issues
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=SuperPC-Setup-{#AppVersion}
SetupIconFile=..\src\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
; One screen: logo, two choices, Install. The layout is at the end of this file.
WizardStyle=modern dark hidebevels
WizardKeepAspectRatio=no
WizardSizePercent=100,120
WizardBackColor=#0b0a14
WizardBackImageFile=art\setup-back.png
WizardImageFile=art\setup-star.png
WizardSmallImageFile=art\setup-star.png
DisableWelcomePage=no
DisableReadyPage=yes
; Makes Windows reload its cached icons after an update
ChangesAssociations=yes
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
AppMutex=Local\SuperPC.SingleInstance
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
SetupWindowTitle=%1 Setup
ButtonFinish=Open Super PC

[Files]
Source: "{#BuildDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\{#AppExe}.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestName: "LICENSE.txt"; Flags: dontcopy
; Shortcuts use this file: a new name gets past the old icon Windows keeps for SuperPC.exe
Source: "..\src\Assets\app.ico"; DestDir: "{app}"; DestName: "SuperPC-star.ico"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; IconFilename: "{app}\SuperPC-star.ico"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; IconFilename: "{app}\SuperPC-star.ico"; Check: WantDesktop

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Super PC"; ValueData: """{app}\{#AppExe}"" --minimized"; Check: WantAutostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "Open Super PC"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Remove the Autopilot schedule if the user turned it on.
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""Super PC\Autopilot"" /F"; Flags: runhidden; RunOnceId: "DelAutopilot"

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Super PC\cache"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
var
  DesktopBox, AutostartBox: TNewCheckBox;
  CloseButton: TNewButton;

function DwmSetWindowAttribute(Wnd: HWND; Attr: Integer; var Value: Integer; Size: Integer): Integer;
  external 'DwmSetWindowAttribute@dwmapi.dll stdcall delayload';

function WantDesktop: Boolean;
begin
  Result := DesktopBox.Checked;
end;

function WantAutostart: Boolean;
begin
  Result := AutostartBox.Checked;
end;

{ One centred line of text. }
function Line(Page: TWinControl; Text: String; Y, Size: Integer; Title: Boolean): TNewStaticText;
begin
  Result := TNewStaticText.Create(WizardForm);
  Result.Parent := Page;
  if Title then Result.Font.Name := 'Segoe UI Semibold';
  Result.Font.Size := Size;
  Result.AutoSize := True;
  Result.Caption := Text;
  Result.Left := (WizardForm.ClientWidth - Result.Width) div 2;
  Result.Top := ScaleY(Y);
end;

procedure PlaceStar(Star: TBitmapImage);
begin
  Star.Stretch := True;
  Star.SetBounds((WizardForm.ClientWidth - ScaleX(72)) div 2, ScaleY(52), ScaleX(72), ScaleY(72));
end;

procedure LicenseClick(Sender: TObject);
var
  Code: Integer;
begin
  ExtractTemporaryFile('LICENSE.txt');
  ShellExec('', 'notepad.exe', '"' + ExpandConstant('{tmp}\LICENSE.txt') + '"', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

{ Finish without opening the app. }
procedure CloseClick(Sender: TObject);
begin
  WizardForm.RunList.Checked[0] := False;
  WizardForm.NextButton.OnClick(WizardForm.NextButton);
end;

function Box(Text: String; Y: Integer; Checked: Boolean): TNewCheckBox;
begin
  Result := TNewCheckBox.Create(WizardForm);
  Result.Parent := WizardForm.WelcomePage;
  Result.Caption := Text;
  Result.SetBounds((WizardForm.ClientWidth - ScaleX(212)) div 2, ScaleY(Y), ScaleX(230), ScaleY(22));
  Result.Checked := Checked;
end;

procedure InitializeWizard;
var
  W, Colour: Integer;
  Updating: Boolean;
  Link: TNewStaticText;
begin
  W := WizardForm.ClientWidth;
  { The title bar takes the window's own colour (Windows 11). }
  Colour := $140A0B;
  try DwmSetWindowAttribute(WizardForm.Handle, 35, Colour, 4); except end;

  WizardForm.OuterNotebook.SetBounds(0, 0, W, WizardForm.ClientHeight);
  WizardForm.WelcomeLabel1.Visible := False;
  WizardForm.WelcomeLabel2.Visible := False;
  WizardForm.FinishedHeadingLabel.Visible := False;
  WizardForm.FinishedLabel.Visible := False;
  WizardForm.RunList.SetBounds(-ScaleX(500), 0, ScaleX(100), ScaleY(20));

  { First page }
  Updating := RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{6B1F3C2E-8D4A-4E7B-9C51-5E2A7F0D9A11}_is1');
  PlaceStar(WizardForm.WizardBitmapImage);
  Line(WizardForm.WelcomePage, 'Super PC', 142, 22, True);
  Line(WizardForm.WelcomePage, 'Free, private care for your PC', 188, 10, False);
  { An update keeps the choices made last time. }
  DesktopBox := Box('Add a desktop shortcut', 236, (not Updating) or FileExists(ExpandConstant('{userdesktop}\Super PC.lnk')));
  AutostartBox := Box('Open in the tray when I sign in', 264, RegValueExists(HKCU, RunKey, 'Super PC'));
  Link := Line(WizardForm.WelcomePage, 'Version {#AppVersion}  ·  MIT License', 388, 8, False);
  Link.Cursor := crHand;
  Link.OnClick := @LicenseClick;

  { While installing }
  WizardForm.MainPanel.SetBounds(0, 0, W, ScaleY(210));
  WizardForm.PageNameLabel.Visible := False;
  WizardForm.PageDescriptionLabel.Visible := False;
  PlaceStar(WizardForm.WizardSmallBitmapImage);
  Line(WizardForm.MainPanel, 'Installing…', 142, 22, True);
  WizardForm.InnerNotebook.SetBounds((W - ScaleX(300)) div 2, ScaleY(236), ScaleX(300), ScaleY(60));
  WizardForm.StatusLabel.Visible := False;
  WizardForm.FilenameLabel.Visible := False;
  WizardForm.ProgressGauge.SetBounds(0, ScaleY(8), ScaleX(300), ScaleY(8));

  { Last page }
  PlaceStar(WizardForm.WizardBitmapImage2);
  Line(WizardForm.FinishedPage, 'All set', 142, 22, True);
  Line(WizardForm.FinishedPage, 'Start with a Smart Care scan.', 188, 10, False);
  Line(WizardForm.FinishedPage, 'It only looks until you click Run.', 210, 10, False);
  CloseButton := TNewButton.Create(WizardForm);
  CloseButton.Parent := WizardForm;
  CloseButton.Caption := 'Close';
  CloseButton.OnClick := @CloseClick;
  CloseButton.SetBounds((W - ScaleX(200)) div 2, ScaleY(360), ScaleX(200), ScaleY(32));
  CloseButton.Visible := False;
end;

procedure CurPageChanged(CurPageID: Integer);
var
  X: Integer;
begin
  X := (WizardForm.ClientWidth - ScaleX(200)) div 2;
  WizardForm.BackButton.Visible := False;
  WizardForm.CancelButton.Visible := CurPageID = wpInstalling;
  WizardForm.CancelButton.SetBounds(X, ScaleY(316), ScaleX(200), ScaleY(36));
  WizardForm.NextButton.SetBounds(X, ScaleY(316), ScaleX(200), ScaleY(36));
  WizardForm.NextButton.BringToFront;
  WizardForm.CancelButton.BringToFront;
  if CurPageID = wpWelcome then
  begin
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
    WizardForm.ActiveControl := WizardForm.NextButton;
  end;
  CloseButton.Visible := CurPageID = wpFinished;
  CloseButton.BringToFront;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if not WantAutostart then RegDeleteValue(HKCU, RunKey, 'Super PC');
    if not WantDesktop then DeleteFile(ExpandConstant('{userdesktop}\Super PC.lnk'));
  end;
end;
