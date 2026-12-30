[Setup]
AppId=LyricsMeter
AppName=LyricsMeter
AppVersion=0.4.13
AppVerName=LyricsMeter v0.4.13
VersionInfoVersion=0.4.13.0
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\LyricsMeter
DisableDirPage=no
DisableWelcomePage=no
DisableProgramGroupPage=yes
WizardStyle=modern
MinVersion=10.0
CloseApplications=no
SetupIconFile=..\resources\app.ico
UninstallDisplayIcon={app}\LyricsMeter.exe
OutputDir=..\bin
OutputBaseFilename=LyricsMeter-Setup
Compression=lzma2
SolidCompression=yes
ChangesEnvironment=no
WizardImageFile=banner.bmp
WizardSmallImageFile=setup-icon.bmp

[Files]
Source: "..\bin\setup-payload\LyricsMeter.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\setup-payload\LyricsMeterGfx.dll"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"

[Tasks]
Name: "desktopicon"; Description: "Add a desktop shortcut"; Flags: unchecked

[Icons]
Name: "{userprograms}\LyricsMeter"; Filename: "{app}\LyricsMeter.exe"
Name: "{userdesktop}\LyricsMeter"; Filename: "{app}\LyricsMeter.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\LyricsMeter"; ValueType: dword; ValueName: "ShowSpeed"; ValueData: "{code:OptionValue|0}"
Root: HKCU; Subkey: "Software\LyricsMeter"; ValueType: dword; ValueName: "ShowTaskbarText"; ValueData: "{code:OptionValue|1}"
Root: HKCU; Subkey: "Software\LyricsMeter"; ValueType: dword; ValueName: "AlwaysOnTop"; ValueData: "{code:OptionValue|2}"
Root: HKCU; Subkey: "Software\LyricsMeter"; ValueType: dword; ValueName: "UseBits"; ValueData: "{code:OptionValue|3}"
Root: HKCU; Subkey: "Software\LyricsMeter"; ValueType: dword; ValueName: "TaskbarLeft"; ValueData: "{code:LeftValue}"
Root: HKCU; Subkey: "Software\LyricsMeter"; ValueType: dword; ValueName: "PopupPreset"; ValueData: "{code:ThemeValue}"
Root: HKCU; Subkey: "Software\LyricsMeter"; ValueType: dword; ValueName: "LyricTransition"; ValueData: "{code:TransitionValue}"
Root: HKCU; Subkey: "Software\LyricsMeter"; ValueType: dword; ValueName: "PopupGap"; ValueData: "{code:SizeValue|0}"
Root: HKCU; Subkey: "Software\LyricsMeter"; ValueType: dword; ValueName: "SectionGap"; ValueData: "{code:SizeValue|1}"
Root: HKCU; Subkey: "Software\LyricsMeter"; ValueType: dword; ValueName: "AutoLyricsWidth"; ValueData: "{code:AutoWidthValue}"
Root: HKCU; Subkey: "Software\LyricsMeter"; ValueType: dword; ValueName: "LyricsWidth"; ValueData: "{code:WidthValue}"
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "LyricsMeter"; ValueData: """{app}\LyricsMeter.exe"""; Check: WantsStartup
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "LyricsMeter"; Flags: deletevalue; Check: SkipStartup

[Run]
Filename: "{app}\LyricsMeter.exe"; Description: "Open LyricsMeter"; Flags: postinstall nowait skipifsilent

[Code]
const
  Prefs = 'Software\LyricsMeter';
  Legacy = 'Software\NetSpeedLite';
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
var
  DisplayPage, PositionPage: TInputOptionWizardPage;
  AppearancePage: TWizardPage;
  Theme, Transition: TNewComboBox;
  LayoutPage: TInputQueryWizardPage;

function Saved(Name: String; Default, Minimum, Maximum: Integer): Integer;
var V: Cardinal;
begin
  Result := Default;
  if RegQueryDWordValue(HKCU, Prefs, Name, V) or RegQueryDWordValue(HKCU, Legacy, Name, V) then
    if (V >= Minimum) and (V <= Maximum) then Result := V;
end;

function MigratedTheme: Integer;
begin
  case Saved('Theme', 10, 0, 12) of
    1, 7: Result := 5;
    2, 5, 9: Result := 6;
    3, 12: Result := 2;
    4, 6: Result := 4;
    8: Result := 3;
    11: Result := 1;
  else
    Result := 0;
  end;
end;

function WantsStartup: Boolean;
begin Result := DisplayPage.Values[4]; end;
function SkipStartup: Boolean;
begin Result := not WantsStartup; end;
function OptionValue(Param: String): String;
begin Result := IntToStr(Ord(DisplayPage.Values[StrToInt(Param)])); end;
function LeftValue(Param: String): String;
begin Result := IntToStr(Ord(PositionPage.Values[0])); end;
function ThemeValue(Param: String): String;
begin Result := IntToStr(Theme.ItemIndex); end;
function TransitionValue(Param: String): String;
begin Result := IntToStr(Transition.ItemIndex); end;
function SizeValue(Param: String): String;
begin Result := IntToStr(StrToInt(Trim(LayoutPage.Values[StrToInt(Param)]))); end;
function AutoWidthValue(Param: String): String;
begin Result := IntToStr(Ord(StrToInt(Trim(LayoutPage.Values[2])) = 0)); end;
function WidthValue(Param: String): String;
begin
  Result := SizeValue('2');
  if Result = '0' then Result := IntToStr(Saved('LyricsWidth', 190, 60, 1600));
end;

function NewCombo(Caption: String; Top: Integer): TNewComboBox;
var L: TNewStaticText;
begin
  L := TNewStaticText.Create(WizardForm);
  L.Parent := AppearancePage.Surface;
  L.Caption := Caption;
  L.Top := ScaleY(Top);
  Result := TNewComboBox.Create(WizardForm);
  Result.Parent := AppearancePage.Surface;
  Result.Top := L.Top + L.Height + ScaleY(4);
  Result.Width := AppearancePage.SurfaceWidth;
  Result.Style := csDropDownList;
  L.FocusControl := Result;
end;

procedure InitializeWizard;
var Width: Integer;
begin
  DisplayPage := CreateInputOptionPage(wpSelectDir, 'Taskbar display', 'Choose what LyricsMeter shows.', '', False, False);
  DisplayPage.Add('Show upload and download speeds');
  DisplayPage.Add('Show lyrics during playback');
  DisplayPage.Add('Always show above other windows, including fullscreen apps');
  DisplayPage.Add('Show network speed in bits per second');
  DisplayPage.Add('Start LyricsMeter when I sign in');
  DisplayPage.Values[0] := Saved('ShowSpeed', 1, 0, 1) = 1;
  DisplayPage.Values[1] := Saved('ShowTaskbarText', 1, 0, 1) = 1;
  DisplayPage.Values[2] := Saved('AlwaysOnTop', 0, 0, 1) = 1;
  DisplayPage.Values[3] := Saved('UseBits', 0, 0, 1) = 1;
  DisplayPage.Values[4] := (not RegKeyExists(HKCU, Prefs) and not RegKeyExists(HKCU, Legacy)) or
    RegValueExists(HKCU, RunKey, 'LyricsMeter') or RegValueExists(HKCU, RunKey, 'NetSpeedLite');

  PositionPage := CreateInputOptionPage(DisplayPage.ID, 'Taskbar position', 'Choose where LyricsMeter appears.', '', True, False);
  PositionPage.Add('Left edge of the taskbar');
  PositionPage.Add('Right, beside the notification area');
  PositionPage.SelectedValueIndex := 1 - Saved('TaskbarLeft', 1, 0, 1);

  AppearancePage := CreateCustomPage(PositionPage.ID, 'Appearance', 'Choose a preset and lyric animation.');
  Theme := NewCombo('&Theme', 0);
  Theme.Items.CommaText := 'Default,"Liquid Glass",Glyph,Nordic,Aurora,Cyber,Sunset,"Soft Knit",Custom';
  Theme.ItemIndex := Saved('PopupPreset', MigratedTheme, 0, 8);
  Transition := NewCombo('&Lyric transition', 63);
  Transition.Items.CommaText := 'Instant,Fade,Slide,Spring,Pop,Curtain,Shimmer,Shift,Pixel,"Glow reveal"';
  Transition.ItemIndex := Saved('LyricTransition', 0, 0, 9);

  LayoutPage := CreateInputQueryPage(AppearancePage.ID, 'Spacing and width', 'Set the distances in pixels.', 'You can change these later from the taskbar.');
  LayoutPage.Add('Popup distance from taskbar (0-500)', False);
  LayoutPage.Add('Space between speed and lyrics (0-300)', False);
  LayoutPage.Add('Lyrics width (0 for automatic, or 60-1600)', False);
  LayoutPage.Values[0] := IntToStr(Saved('PopupGap', 8, 0, 500));
  LayoutPage.Values[1] := IntToStr(Saved('SectionGap', 8, 0, 300));
  Width := Saved('LyricsWidth', 190, 60, 1600);
  if Saved('AutoLyricsWidth', 1, 0, 1) = 1 then Width := 0;
  LayoutPage.Values[2] := IntToStr(Width);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var Gap, Spacing, Width: Integer;
begin
  Result := True;
  if CurPageID <> LayoutPage.ID then exit;
  Gap := StrToIntDef(Trim(LayoutPage.Values[0]), -1);
  Spacing := StrToIntDef(Trim(LayoutPage.Values[1]), -1);
  Width := StrToIntDef(Trim(LayoutPage.Values[2]), -1);
  Result := (Gap >= 0) and (Gap <= 500) and (Spacing >= 0) and (Spacing <= 300) and
    ((Width = 0) or ((Width >= 60) and (Width <= 1600)));
  if not Result then MsgBox('Enter whole numbers within the ranges shown.', mbError, MB_OK);
end;

procedure StopRunningApp;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM LyricsMeter.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM NetSpeedLite.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(400);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM LyricsMeter.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM NetSpeedLite.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(200);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningApp;
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  StopRunningApp;
  Result := True;
end;

procedure CurStepChanged(Step: TSetupStep);
var FontValue, Name, OldRun: String; I: Integer;
begin
  if Step <> ssPostInstall then exit;
  for I := 0 to 1 do begin
    if I = 0 then Name := 'NetworkFont' else Name := 'MusicFont';
    if not RegValueExists(HKCU, Prefs, Name) and RegQueryStringValue(HKCU, Legacy, Name, FontValue) then
      RegWriteStringValue(HKCU, Prefs, Name, FontValue);
  end;
  if RegQueryStringValue(HKCU, RunKey, 'NetSpeedLite', OldRun) then
    if CompareText(ExtractFileName(RemoveQuotes(OldRun)), 'NetSpeedLite.exe') = 0 then
      RegDeleteValue(HKCU, RunKey, 'NetSpeedLite');
  if FileExists(ExpandConstant('{userprograms}\NetSpeedLite.lnk')) then
    DeleteFile(ExpandConstant('{userprograms}\NetSpeedLite.lnk'));
  if FileExists(ExpandConstant('{userdesktop}\NetSpeedLite.lnk')) then
    DeleteFile(ExpandConstant('{userdesktop}\NetSpeedLite.lnk'));
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Existing: String;
begin
  if Step = usPostUninstall then
    if RegQueryStringValue(HKCU, RunKey, 'LyricsMeter', Existing) then
      if CompareText(RemoveQuotes(Existing), ExpandConstant('{app}\LyricsMeter.exe')) = 0 then
        RegDeleteValue(HKCU, RunKey, 'LyricsMeter');
end;
