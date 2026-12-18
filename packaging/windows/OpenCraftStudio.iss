; Inno Setup 6 reference script for OpenCraft Studio (optional if compiled natively via OpenCraft.Installer)
[Setup]
AppName=OpenCraft Studio
AppVersion=4.0.0
AppPublisher=OpenCraft Studio (Open Source MIT)
DefaultDirName={localappdata}\Programs\OpenCraft Studio
DefaultGroupName=OpenCraft Studio
PrivilegesRequired=lowest
OutputDir=..\..\dist\win-x64-installer
OutputBaseFilename=OpenCraftStudio-InnoSetup
Compression=lzma2
SolidCompression=yes

[Files]
Source: "..\..\dist\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\OpenCraft Studio"; Filename: "{app}\OpenCraftStudio.exe"
Name: "{userdesktop}\OpenCraft Studio"; Filename: "{app}\OpenCraftStudio.exe"
