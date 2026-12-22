; Rota installer (Inno Setup 6). Build: tools\build-setup.ps1
; Installs just for the current user, no admin prompt.

#ifndef AppVersion
  #define AppVersion "0.2.3"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish"
#endif

; /DDev: the development copy, a separate app next to the released one.
#ifdef Dev
  #define Name "Rota Dev"
  #define Exe "RotaDev.exe"
  #define Id "{{E91C64B8-5D2A-4B7F-8C03-F46A2D7E1B95}"
#else
  #define Name "Rota"
  #define Exe "Rota.exe"
  #define Id "{{A0790386-AADC-4D37-97C0-8CFB060CF0C9}"
#endif

[Setup]
AppId={#Id}
AppName={#Name}
AppVersion={#AppVersion}
AppVerName={#Name} {#AppVersion}
AppPublisher=Malthen
AppPublisherURL=https://github.com/mustafamelihcetin/Rota
DefaultDirName={autopf}\{#Name}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
#ifdef Dev
OutputDir=..\artifacts\dev
OutputBaseFilename=Rota-Dev-Setup
SetupIconFile=..\src\Rota\Assets\dev\rota.ico
#else
OutputDir=..\artifacts
OutputBaseFilename=Rota-Setup-{#AppVersion}
SetupIconFile=..\src\Rota\Assets\rota.ico
#endif
UninstallDisplayIcon={app}\{#Exe}
UninstallDisplayName={#Name}
WizardStyle=modern dynamic
WizardSmallImageFile=small-light-55.bmp,small-light-110.bmp
WizardSmallImageFileDynamicDark=small-dark-55.bmp,small-dark-110.bmp
DisableWelcomePage=yes
DisableReadyPage=yes
DisableFinishedPage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
ShowLanguageDialog=auto
#ifdef Dev
Compression=lzma2/fast
#else
Compression=lzma2/ultra64
#endif
SolidCompression=yes
CloseApplications=force
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Messages]
en.ReadyLabel2b=Click Install. It takes a few seconds, then Rota opens by itself.
tr.ReadyLabel2b=Kur'a tıkla. Birkaç saniye sürer, sonra Rota kendiliğinden açılır.

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\{#Exe}"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\{#Exe}"

[Run]
Filename: "{app}\{#Exe}"; Flags: nowait skipifsilent

[UninstallRun]
Filename: "schtasks.exe"; Parameters: "/Delete /TN ""{#Name} – günlük kontrol"" /F"; Flags: runhidden; RunOnceId: "DelDaily"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

