; YA-PING - installatore per Windows (Inno Setup 6)
; Installa nella cartella personale C:\YA-PING (programma e cartella data insieme), senza permessi di amministratore.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef Nome
  #define Nome "windows"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish\win-x64"
#endif

[Setup]
AppId={{7DDF9CE2-6176-42E5-8C78-EC5243FE848D}
AppName=YA-PING
AppVersion={#AppVersion}
AppVerName=YA-PING {#AppVersion}
AppPublisher=Costantino Cerrotta IC8TEM
AppComments=Meteor scatter: MSK144, FSK441, JTMS, ISCAT, JT6M con le previsioni di YA-MS
DefaultDirName={sd}\YA-PING
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
#if Arch == "x64"
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#endif
OutputDir=..\dist
OutputBaseFilename=YA-PING-{#AppVersion}-{#Nome}-{#Arch}-setup
; .NET 8 richiede Windows 10 (su Windows 7 manca GetSystemTimePreciseAsFileTime): l'installatore lo dice subito;
; per Windows 7 SP1, 8 e 8.1 c'e' il pacchetto windows7 (.NET 6)
#if Nome == "windows7"
MinVersion=6.1sp1
#else
MinVersion=10.0
#endif
SetupIconFile=..\src\Assets\ya-ping.ico
UninstallDisplayIcon={app}\YA-PING.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"

[Tasks]
Name: "desktopicon"; Description: "Crea un'icona sul desktop"; GroupDescription: "Icone:"

[Files]
; programma
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "data\*,doc\*"; Flags: ignoreversion recursesubdirs createallsubdirs
; dati di riferimento (catalogo, massimi IMO, fonti, documenti): aggiornati a ogni installazione
Source: "{#SourceDir}\data\*"; DestDir: "{app}\data"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#SourceDir}\doc\*"; DestDir: "{app}\doc"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\YA-PING"; Filename: "{app}\YA-PING.exe"
Name: "{userdesktop}\YA-PING"; Filename: "{app}\YA-PING.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\YA-PING.exe"; Description: "Avvia YA-PING"; Flags: nowait postinstall skipifsilent
