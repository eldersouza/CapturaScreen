[Setup]
AppName=CapturaScreen
AppVersion=v0.9.4
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible


; Allows the user to choose the extraction folder (defaults to the Desktop)
DefaultDirName={userdesktop}\CapturaScreen
DisableDirPage=no

; Ensures it NEVER prompts for administrator privileges (UAC)
PrivilegesRequired=lowest

; Turns the installer into a clean portable extractor (no Registry entries and no Uninstaller)
CreateUninstallRegKey=no
Uninstallable=no

; Output directory where the final executable will be saved and its file name
OutputDir=temp\
OutputBaseFilename=CapturaScreen-Portable
Compression=lzma2/ultra64
SolidCompression=yes

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Files]
; Copies the main executable and all DLLs from the Release folder (excluding debug .pdb and .xml files)
Source: "src\Captura\bin\x64\Release\*"; Excludes: "*.pdb,*.xml"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; Optional: creates a Desktop shortcut only if the user checks the option at the end
Name: "{userdesktop}\CapturaScreen"; Filename: "{app}\CapturaScreen.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Criar um atalho na Área de Trabalho"; Flags: unchecked

[Run]
; Allows launching the application immediately after extraction completes
Filename: "{app}\CapturaScreen.exe"; Description: "Executar CapturaScreen agora"; Flags: nowait postinstall skipifsilent
