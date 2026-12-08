$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '../..')
dotnet publish src/DicomAgent.Host -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/windows/host
if ($LASTEXITCODE -ne 0) { throw 'Host publish failed' }
dotnet publish src/DicomAgent.Desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish/windows/desktop
if ($LASTEXITCODE -ne 0) { throw 'Desktop publish failed' }
dotnet publish tools/DicomAgent.Scu -c Release -r win-x64 --self-contained true -o publish/windows/scu
if ($LASTEXITCODE -ne 0) { throw 'SCU publish failed' }

# Pin the offline prerequisite so clean Windows installations can load the DICOM codecs.
$runtimeHash = 'CC0FF0EB1DC3F5188AE6300FAEF32BF5BEEBA4BDD6E8E445A9184072096B713B'
$runtimeUrl = "https://download.visualstudio.microsoft.com/download/pr/e9604e21-4b79-4096-a4b3-1b63d4b55b4d/$runtimeHash/VC_redist.x64.exe"
$runtimePath = Join-Path $PWD 'publish/windows/prerequisites/VC_redist.x64.exe'
New-Item -ItemType Directory -Force (Split-Path $runtimePath) | Out-Null
if (!(Test-Path $runtimePath) -or (Get-FileHash $runtimePath -Algorithm SHA256).Hash -ne $runtimeHash) {
    Invoke-WebRequest -Uri $runtimeUrl -OutFile $runtimePath
}
if ((Get-FileHash $runtimePath -Algorithm SHA256).Hash -ne $runtimeHash) {
    throw 'Visual C++ runtime checksum does not match.'
}
