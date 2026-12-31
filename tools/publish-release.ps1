param(
    [string]$Version = "",
    [string]$Notes = "",
    [string]$NotesFile = "",
    [switch]$SkipBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Owner = 'Xima67'
$Repo = 'happ-m3'
$RepoRoot = Split-Path -Parent $PSScriptRoot
$GitHubApi = "https://api.github.com/repos/$Owner/$Repo"
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Get-GitHubToken {
    if (-not [string]::IsNullOrWhiteSpace($env:GITHUB_TOKEN)) {
        return $env:GITHUB_TOKEN.Trim()
    }
    if (-not ('HappM3Cred' -as [type])) {
        $source = @'
using System;
using System.Runtime.InteropServices;
public static class HappM3Cred {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct CREDENTIAL {
        public uint Flags;
        public uint Type;
        [MarshalAs(UnmanagedType.LPWStr)] public string TargetName;
        [MarshalAs(UnmanagedType.LPWStr)] public string Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string TargetAlias;
        public string UserName;
    }
    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool CredRead(string target, uint type, uint reservedFlag, out IntPtr credentialPtr);
    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern void CredFree(IntPtr buffer);
}
'@
        Add-Type -TypeDefinition $source
    }
    $target = "GitHub - https://api.github.com/$Owner"
    $ptr = [IntPtr]::Zero
    if ([HappM3Cred]::CredRead($target, 1, 0, [ref]$ptr)) {
        try {
            $cred = [Runtime.InteropServices.Marshal]::PtrToStructure($ptr, [type][HappM3Cred+CREDENTIAL])
            $bytes = New-Object byte[] ([int]$cred.CredentialBlobSize)
            if ($bytes.Length -gt 0) {
                [Runtime.InteropServices.Marshal]::Copy($cred.CredentialBlob, $bytes, 0, $bytes.Length)
            }
            $token = [System.Text.Encoding]::ASCII.GetString($bytes).Trim([char]0).Trim()
            if (-not [string]::IsNullOrWhiteSpace($token)) {
                return $token
            }
        } finally {
            [HappM3Cred]::CredFree($ptr) | Out-Null
        }
    }
    throw "GitHub token not found. Set GITHUB_TOKEN or store it in Windows Credential Manager target '$target'."
}

function Resolve-Executable {
    param(
        [string]$EnvironmentValue,
        [string[]]$Candidates,
        [string]$CommandName
    )
    $all = @()
    if (-not [string]::IsNullOrWhiteSpace($EnvironmentValue)) {
        $all += $EnvironmentValue
    }
    if ($Candidates) {
        $all += $Candidates
    }
    foreach ($candidate in $all) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) {
            return $candidate
        }
    }
    $command = Get-Command $CommandName -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) {
        return $command.Source
    }
    throw "Executable not found: $CommandName"
}

function Invoke-GitHub {
    param(
        [string]$Method = 'GET',
        [string]$Uri,
        [object]$Body = $null
    )
    $headers = @{
        Authorization = "Bearer $script:GitHubToken"
        Accept = 'application/vnd.github+json'
        'User-Agent' = 'HappM3-Publisher'
        'X-GitHub-Api-Version' = '2022-11-28'
    }
    $request = @{
        Method = $Method
        Uri = $Uri
        Headers = $headers
        ErrorAction = 'Stop'
    }
    if ($null -ne $Body) {
        $json = $Body | ConvertTo-Json -Depth 6 -Compress
        $request['Body'] = [System.Text.Encoding]::UTF8.GetBytes($json)
        $request['ContentType'] = 'application/json; charset=utf-8'
    }
    try {
        return Invoke-RestMethod @request
    } catch {
        $detail = ''
        if ($_.ErrorDetails -and $_.ErrorDetails.Message) {
            $detail = $_.ErrorDetails.Message.Replace($script:GitHubToken, '***')
        }
        throw "GitHub API $Method $Uri failed: $($_.Exception.Message) $detail"
    }
}

function Invoke-Git {
    param(
        [string[]]$Arguments,
        [string]$FailureMessage
    )
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $script:GitExe @Arguments 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorAction
    }
    $text = ($output | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
    $text = $text.Replace($script:GitHubToken, '***')
    if ($code -ne 0) {
        throw "$FailureMessage`n$text"
    }
    return $text
}

function Push-Main {
    $pushUrl = "https://x-access-token:$script:GitHubToken@github.com/$Owner/$Repo.git"
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        try {
            Invoke-Git -Arguments @('-C', $RepoRoot, 'push', $pushUrl, 'HEAD:main') -FailureMessage 'Failed to push main' | Out-Null
            return
        } catch {
            $message = $_.Exception.Message
            if ($attempt -ge 3 -or $message -notmatch 'non-fast-forward|fetch first|Updates were rejected') {
                throw
            }
            Write-Output "Remote main advanced; rebasing local commits and retrying push"
            Invoke-Git -Arguments @('-C', $RepoRoot, 'fetch', $pushUrl, 'main') -FailureMessage 'Failed to fetch main for rebase' | Out-Null
            try {
                Invoke-Git -Arguments @('-C', $RepoRoot, 'rebase', 'FETCH_HEAD') -FailureMessage 'Failed to rebase local commits onto origin/main' | Out-Null
            } catch {
                $previousErrorAction = $ErrorActionPreference
                $ErrorActionPreference = 'Continue'
                try {
                    & $script:GitExe -C $RepoRoot 'rebase' '--abort' 2>&1 | Out-Null
                } finally {
                    $ErrorActionPreference = $previousErrorAction
                }
                throw
            }
        }
    }
}

function New-LinuxArchive {
    param(
        [string]$BundleRoot,
        [string]$FolderName,
        [string]$ArchivePath
    )
    $tarExe = Resolve-Executable -EnvironmentValue $env:TAR_EXE -Candidates @("$env:SystemRoot\System32\tar.exe") -CommandName 'tar.exe'
    $tarPath = "$ArchivePath.tar"
    if (Test-Path -LiteralPath $tarPath) { Remove-Item -LiteralPath $tarPath -Force }
    if (Test-Path -LiteralPath $ArchivePath) { Remove-Item -LiteralPath $ArchivePath -Force }
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $tarOutput = & $tarExe '-cf' $tarPath '-C' $BundleRoot $FolderName 2>&1
        $tarExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorAction
    }
    if ($tarExit -ne 0) {
        throw "tar failed with exit code ${tarExit}: $($tarOutput -join ' ')"
    }

    # Normalize Unix permissions and recompute header checksums (Windows tar loses the exec bit).
    $bytes = [System.IO.File]::ReadAllBytes($tarPath)
    $ascii = [System.Text.Encoding]::ASCII
    $position = 0
    while ($position + 512 -le $bytes.Length) {
        $allZero = $true
        for ($i = 0; $i -lt 512; $i++) {
            if ($bytes[$position + $i] -ne 0) { $allZero = $false; break }
        }
        if ($allZero) { break }
        $nameEnd = 0
        while ($nameEnd -lt 100 -and $bytes[$position + $nameEnd] -ne 0) { $nameEnd++ }
        $entryName = [System.Text.Encoding]::UTF8.GetString($bytes, $position, $nameEnd)
        $typeFlag = [char]$bytes[$position + 156]
        $sizeField = $ascii.GetString($bytes, $position + 124, 12).Trim([char]0, [char]32)
        [int64]$size = 0
        if ($sizeField.Length -gt 0) { $size = [Convert]::ToInt64($sizeField, 8) }
        $mode = '0000644'
        if ($typeFlag -eq '5') {
            $mode = '0000755'
        } elseif ($entryName -eq "$FolderName/HappM3" -or $entryName -eq "$FolderName/core/xray") {
            $mode = '0000755'
        }
        $modeBytes = $ascii.GetBytes($mode + [char]0)
        [Array]::Copy($modeBytes, 0, $bytes, $position + 100, 8)
        for ($i = 148; $i -lt 156; $i++) { $bytes[$position + $i] = 32 }
        $sum = 0
        for ($i = 0; $i -lt 512; $i++) { $sum += $bytes[$position + $i] }
        $checksum = $ascii.GetBytes(([Convert]::ToString($sum, 8)).PadLeft(6, [char]'0') + [char]0 + ' ')
        [Array]::Copy($checksum, 0, $bytes, $position + 148, 8)
        $position += 512 + [int64]([Math]::Floor(($size + 511) / 512) * 512)
    }
    [System.IO.File]::WriteAllBytes($tarPath, $bytes)

    $input = [System.IO.File]::OpenRead($tarPath)
    try {
        $output = [System.IO.File]::Create($ArchivePath)
        try {
            $gzip = New-Object System.IO.Compression.GZipStream($output, [System.IO.Compression.CompressionLevel]::Optimal)
            try { $input.CopyTo($gzip) } finally { $gzip.Dispose() }
        } finally {
            $output.Dispose()
        }
    } finally {
        $input.Dispose()
    }
    Remove-Item -LiteralPath $tarPath -Force
}

function Update-Pkgbuild {
    param(
        [string]$Path,
        [string]$Version,
        [string]$Sha256
    )
    if (-not (Test-Path -LiteralPath $Path)) {
        throw "PKGBUILD not found: $Path"
    }
    $text = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    $text = [regex]::Replace($text, '(?m)^pkgver=.*$', "pkgver=$Version")
    $text = [regex]::Replace($text, "(?m)^sha256sums=\(.*\)\s*$", "sha256sums=('$Sha256')")
    [System.IO.File]::WriteAllText($Path, $text, (New-Object System.Text.UTF8Encoding($false)))
}

function Send-ReleaseAsset {
    param(
        [string]$UploadUrl,
        [string]$FilePath,
        [string]$Name
    )
    $uri = "${UploadUrl}?name=$([uri]::EscapeDataString($Name))"
    $curlArgs = @(
        '-sS', '--fail-with-body', '--max-time', '900', '-X', 'POST',
        '-H', "Authorization: Bearer $script:GitHubToken",
        '-H', 'User-Agent: HappM3-Publisher',
        '-H', 'Accept: application/vnd.github+json',
        '-H', 'Content-Type: application/octet-stream',
        '-H', 'Expect:',
        '--data-binary', "@$FilePath",
        $uri
    )
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $script:CurlExe @curlArgs 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorAction
    }
    $text = ($output | ForEach-Object { $_.ToString() }) -join "`n"
    $text = $text.Replace($script:GitHubToken, '***')
    if ($code -ne 0) {
        throw "Upload failed for $Name (curl exit $code): $text"
    }
    $asset = $text | ConvertFrom-Json
    if ($asset.name -ne $Name) {
        throw "Unexpected GitHub response while uploading ${Name}: $text"
    }
    return $asset
}

if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot 'app\build.gradle.kts'))) {
    throw "app\\build.gradle.kts not found under $RepoRoot"
}

$script:GitHubToken = Get-GitHubToken
$script:GitExe = Resolve-Executable -EnvironmentValue $env:GIT_EXE -Candidates @(
    (Get-ChildItem -Path (Join-Path $env:LOCALAPPDATA 'GitHubDesktop\app-*\resources\app\git\cmd\git.exe') -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | ForEach-Object { $_.FullName })
) -CommandName 'git'
$script:CurlExe = Resolve-Executable -EnvironmentValue $env:CURL_EXE -Candidates @("$env:SystemRoot\System32\curl.exe") -CommandName 'curl.exe'

$JavaHome = if ($env:JAVA_HOME) { $env:JAVA_HOME } else { 'C:\tools\jdk17\jdk-17.0.21.1+2' }
$GradleUserHome = if ($env:GRADLE_USER_HOME) { $env:GRADLE_USER_HOME } else { 'C:\tools\gradle-home' }
$AndroidHome = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } elseif ($env:ANDROID_SDK_ROOT) { $env:ANDROID_SDK_ROOT } else { 'C:\Android' }
if (-not (Test-Path -LiteralPath (Join-Path $JavaHome 'bin\java.exe'))) {
    throw "JDK 17 not found at $JavaHome. Set JAVA_HOME."
}
$GradleExe = Resolve-Executable -EnvironmentValue $env:GRADLE_BIN -Candidates @(
    'C:\tools\gradle-8.11.1\bin\gradle.bat',
    (Join-Path $RepoRoot 'gradlew.bat')
) -CommandName 'gradle.bat'
$DotnetExe = Resolve-Executable -EnvironmentValue $env:DOTNET_EXE -Candidates @(
    'C:\Program Files\dotnet\dotnet.exe'
) -CommandName 'dotnet.exe'

$WindowsRoot = Join-Path $RepoRoot 'windows'
$WindowsAppProject = Join-Path $WindowsRoot 'HappM3\HappM3.csproj'
$WindowsSetupProject = Join-Path $WindowsRoot 'HappM3.Setup\HappM3.Setup.csproj'
$WindowsReleaseDir = Join-Path $WindowsRoot 'release'
$WindowsSetupScript = Join-Path $WindowsRoot 'make-setup.ps1'
$WindowsSetupPath = Join-Path $WindowsRoot 'setup\HappM3-Setup.exe'
$WindowsAppPath = Join-Path $WindowsReleaseDir 'HappM3.exe'
$WindowsManifestPath = Join-Path $RepoRoot 'docs\windows-update.json'

$LinuxRoot = Join-Path $RepoRoot 'linux'
$LinuxProject = Join-Path $LinuxRoot 'HappM3.Linux\HappM3.Linux.csproj'
$LinuxPublishDir = Join-Path $LinuxRoot 'HappM3.Linux\publish'
$LinuxBundleRoot = Join-Path $LinuxRoot 'bundle'
$LinuxBundleName = 'HappM3-Linux-x64'
$LinuxBundleDir = Join-Path $LinuxBundleRoot $LinuxBundleName
$LinuxArchive = Join-Path $RepoRoot 'HappM3-Linux-x64.tar.gz'
$LinuxDesktopSource = Join-Path $LinuxRoot 'packaging\happm3.desktop'
$LinuxIconSource = Join-Path $LinuxRoot 'HappM3.Linux\Assets\happm3.png'
$PkgbuildPath = Join-Path $RepoRoot 'packaging\arch\PKGBUILD'

$gradlePath = Join-Path $RepoRoot 'app\build.gradle.kts'
$gradleText = [System.IO.File]::ReadAllText($gradlePath)
$codeMatch = [regex]::Match($gradleText, '(?m)^\s*versionCode\s*=\s*(\d+)\s*$')
$nameMatch = [regex]::Match($gradleText, '(?m)^\s*versionName\s*=\s*"([^"]+)"\s*$')
if (-not $codeMatch.Success -or -not $nameMatch.Success) {
    throw 'Could not read versionCode/versionName from app\\build.gradle.kts'
}
$currentCode = [int]$codeMatch.Groups[1].Value
$currentName = $nameMatch.Groups[1].Value
$versionPattern = '^\d+\.\d+\.\d+$'

if ([string]::IsNullOrWhiteSpace($Version)) {
    if ($currentName -notmatch $versionPattern) {
        throw "Current versionName '$currentName' is not in X.Y.Z format"
    }
    $currentParsed = [version]$currentName
    $targetVersion = "$($currentParsed.Major).$($currentParsed.Minor + 1).0"
} else {
    $targetVersion = $Version.Trim() -replace '^[vV]', ''
    if ($targetVersion -notmatch $versionPattern) {
        throw "Version '$Version' must be in X.Y.Z format"
    }
}

if ($targetVersion -eq $currentName) {
    $targetCode = $currentCode
    Write-Output "Using version $targetVersion (versionCode $targetCode) already set in app/build.gradle.kts"
} else {
    if ($currentName -notmatch $versionPattern) {
        throw "Current versionName '$currentName' is not in X.Y.Z format"
    }
    if ([version]$targetVersion -lt [version]$currentName) {
        throw "Target version $targetVersion is lower than current version $currentName"
    }
    $targetCode = $currentCode + 1
    $gradleText = [regex]::Replace($gradleText, '(?m)^(\s*versionCode\s*=\s*)\d+', '${1}' + $targetCode)
    $gradleText = [regex]::Replace($gradleText, '(?m)^(\s*versionName\s*=\s*)"[^"]+"', '${1}"' + $targetVersion + '"')
    [System.IO.File]::WriteAllText($gradlePath, $gradleText, $Utf8NoBom)
    Write-Output "Bumped version to $targetVersion (versionCode $targetCode)"
}

if (-not $SkipBuild) {
    foreach ($projectPath in @($WindowsAppProject, $WindowsSetupProject, $LinuxProject)) {
        $projectText = [System.IO.File]::ReadAllText($projectPath)
        if ($projectText -notmatch '<Version>[^<]+</Version>') {
            throw "Could not find <Version> in $projectPath"
        }
        $updatedProject = [regex]::Replace($projectText, '<Version>[^<]+</Version>', "<Version>$targetVersion</Version>")
        [System.IO.File]::WriteAllText($projectPath, $updatedProject, $Utf8NoBom)
    }
    Write-Output "Set Windows app, installer and Linux app version to $targetVersion"
}

if (-not [string]::IsNullOrWhiteSpace($NotesFile)) {
    if (-not (Test-Path -LiteralPath $NotesFile)) {
        throw "Notes file not found: $NotesFile"
    }
    $Notes = [System.IO.File]::ReadAllText($NotesFile, [System.Text.Encoding]::UTF8).Trim()
}
if ([string]::IsNullOrWhiteSpace($Notes)) {
    $Notes = "Happ M3 ${targetVersion}: performance improvements, bug fixes and automatic updates."
}

if (-not $SkipBuild) {
    $env:JAVA_HOME = $JavaHome
    $env:GRADLE_USER_HOME = $GradleUserHome
    $env:ANDROID_HOME = $AndroidHome
    $env:ANDROID_SDK_ROOT = $AndroidHome
    $env:Path = (Join-Path $JavaHome 'bin') + ';' + $env:Path
    Write-Output "Running tests and assembling $targetVersion..."
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $GradleExe '-p' $RepoRoot ':app:testDebugUnitTest' ':app:assembleRelease' '--console=plain'
        $gradleExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorAction
    }
    if ($gradleExit -ne 0) {
        throw "Gradle build failed with exit code $gradleExit"
    }

    $requiredAssets = @('xray.exe', 'wintun.dll', 'geoip.dat', 'geosite.dat')
    foreach ($asset in $requiredAssets) {
        $assetPath = Join-Path $WindowsRoot "HappM3\Assets\$asset"
        if (-not (Test-Path -LiteralPath $assetPath)) {
            throw "Windows asset not found: $assetPath"
        }
    }

    if (Test-Path -LiteralPath $WindowsReleaseDir) {
        Remove-Item -LiteralPath $WindowsReleaseDir -Recurse -Force
    }
    Write-Output "Publishing Windows app..."
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $DotnetExe publish $WindowsAppProject -c Release -r win-x64 -o $WindowsReleaseDir -v q --nologo
        $dotnetExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorAction
    }
    if ($dotnetExit -ne 0) {
        throw "Windows publish failed with exit code $dotnetExit"
    }

    Write-Output "Running Windows startup smoke test..."
    $smokeProcess = Start-Process -FilePath $WindowsAppPath -ArgumentList '--smoke-test' -PassThru
    if (-not $smokeProcess.WaitForExit(30000)) {
        try { $smokeProcess.Kill() } catch {
        }
        throw "Windows startup smoke test timed out"
    }
    if ($smokeProcess.ExitCode -ne 0) {
        throw "Windows startup smoke test failed with exit code $($smokeProcess.ExitCode)"
    }
    Write-Output "Windows startup smoke test passed"

    Write-Output "Building Windows installer..."
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $WindowsSetupScript
        $setupExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorAction
    }
    if ($setupExit -ne 0) {
        throw "Windows installer build failed with exit code $setupExit"
    }

    $linuxRequiredAssets = @('xray', 'geoip.dat', 'geosite.dat')
    foreach ($asset in $linuxRequiredAssets) {
        $assetPath = Join-Path $LinuxRoot "HappM3.Linux\Assets\$asset"
        if (-not (Test-Path -LiteralPath $assetPath)) {
            throw "Linux asset not found: $assetPath"
        }
    }
    if (Test-Path -LiteralPath $LinuxPublishDir) {
        Remove-Item -LiteralPath $LinuxPublishDir -Recurse -Force
    }
    Write-Output "Publishing Linux app..."
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $DotnetExe publish $LinuxProject -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o $LinuxPublishDir -v q --nologo
        $linuxPublishExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorAction
    }
    if ($linuxPublishExit -ne 0) {
        throw "Linux publish failed with exit code $linuxPublishExit"
    }
    foreach ($relative in @('HappM3', 'core\xray', 'core\geoip.dat', 'core\geosite.dat')) {
        $fullPath = Join-Path $LinuxPublishDir $relative
        if (-not (Test-Path -LiteralPath $fullPath)) {
            throw "Linux publish output missing: $fullPath"
        }
    }
    if (Test-Path -LiteralPath $LinuxBundleRoot) {
        Remove-Item -LiteralPath $LinuxBundleRoot -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path (Join-Path $LinuxBundleDir 'core') | Out-Null
    Copy-Item -LiteralPath (Join-Path $LinuxPublishDir 'HappM3') -Destination $LinuxBundleDir -Force
    Copy-Item -Path (Join-Path $LinuxPublishDir 'core\*') -Destination (Join-Path $LinuxBundleDir 'core') -Force
    Copy-Item -LiteralPath $LinuxDesktopSource -Destination (Join-Path $LinuxBundleDir 'happm3.desktop') -Force
    Copy-Item -LiteralPath $LinuxIconSource -Destination (Join-Path $LinuxBundleDir 'happm3.png') -Force
    New-LinuxArchive -BundleRoot $LinuxBundleRoot -FolderName $LinuxBundleName -ArchivePath $LinuxArchive
    Write-Output "Linux archive ready: $LinuxArchive"
}

$builtApk = Join-Path $RepoRoot 'app\build\outputs\apk\release\app-release.apk'
if (-not (Test-Path -LiteralPath $builtApk)) {
    throw "Built APK not found at $builtApk"
}
$finalApk = Join-Path $RepoRoot 'HappM3.apk'
Copy-Item -LiteralPath $builtApk -Destination $finalApk -Force
$apkSha = (Get-FileHash -LiteralPath $finalApk -Algorithm SHA256).Hash.ToLowerInvariant()
$apkSize = (Get-Item -LiteralPath $finalApk).Length

$aapt = Get-ChildItem -Path (Join-Path $AndroidHome 'build-tools\*\aapt.exe') -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending |
    Select-Object -First 1
if ($aapt) {
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $badgingLines = & $aapt.FullName 'dump' 'badging' $finalApk 2>&1
        $aaptExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorAction
    }
    $badging = ($badgingLines | ForEach-Object { $_.ToString() }) -join "`n"
    if ($aaptExit -ne 0) {
        throw "aapt failed to inspect the built APK: $badging"
    }
    if ($badging -notmatch "versionCode='$targetCode'" -or $badging -notmatch "versionName='$([regex]::Escape($targetVersion))'") {
        throw "APK metadata does not match $targetVersion ($targetCode): $badging"
    }
}
Write-Output "APK ready: $finalApk ($apkSize bytes, SHA-256 $apkSha)"

$releaseTag = "v$targetVersion"
$releaseUrl = "https://github.com/$Owner/$Repo/releases/tag/$releaseTag"
$apkUrl = "https://github.com/$Owner/$Repo/releases/download/$releaseTag/HappM3.apk"
$setupPath = $WindowsSetupPath
if (-not (Test-Path -LiteralPath $setupPath)) {
    throw "Windows installer not found at $setupPath"
}
if (-not (Test-Path -LiteralPath $WindowsAppPath)) {
    throw "Windows app not found at $WindowsAppPath"
}
$setupInfo = Get-Item -LiteralPath $setupPath
$setupSize = $setupInfo.Length
$setupSha = (Get-FileHash -LiteralPath $setupPath -Algorithm SHA256).Hash.ToLowerInvariant()
$setupVersionMatch = [regex]::Match([string]$setupInfo.VersionInfo.FileVersion, '^\d+\.\d+\.\d+')
if (-not $setupVersionMatch.Success -or $setupVersionMatch.Value -ne $targetVersion) {
    throw "Windows installer version '$($setupInfo.VersionInfo.FileVersion)' does not match $targetVersion"
}
$appVersionMatch = [regex]::Match([string](Get-Item -LiteralPath $WindowsAppPath).VersionInfo.FileVersion, '^\d+\.\d+\.\d+')
if (-not $appVersionMatch.Success -or $appVersionMatch.Value -ne $targetVersion) {
    throw "Windows app version '$($appVersionMatch.Value)' does not match $targetVersion"
}
$hasSetup = $true
$setupUrl = "https://github.com/$Owner/$Repo/releases/download/$releaseTag/HappM3-Setup.exe"

if (-not (Test-Path -LiteralPath $LinuxArchive)) {
    throw "Linux archive not found at $LinuxArchive"
}
$linuxInfo = Get-Item -LiteralPath $LinuxArchive
$linuxSize = $linuxInfo.Length
$linuxSha = (Get-FileHash -LiteralPath $LinuxArchive -Algorithm SHA256).Hash.ToLowerInvariant()
Update-Pkgbuild -Path $PkgbuildPath -Version $targetVersion -Sha256 $linuxSha
$pkgbuildSha = (Get-FileHash -LiteralPath $PkgbuildPath -Algorithm SHA256).Hash.ToLowerInvariant()
$linuxUrl = "https://github.com/$Owner/$Repo/releases/download/$releaseTag/HappM3-Linux-x64.tar.gz"
$pkgbuildUrl = "https://github.com/$Owner/$Repo/releases/download/$releaseTag/PKGBUILD"
Write-Output "Linux archive ready: $LinuxArchive ($linuxSize bytes, SHA-256 $linuxSha)"

Invoke-Git -Arguments @('-C', $RepoRoot, 'config', 'user.name', 'Xima67') -FailureMessage 'Failed to configure git user.name' | Out-Null
Invoke-Git -Arguments @('-C', $RepoRoot, 'config', 'user.email', 'xima14886@gmail.com') -FailureMessage 'Failed to configure git user.email' | Out-Null
Invoke-Git -Arguments @('-C', $RepoRoot, 'add', '-A') -FailureMessage 'Failed to stage changes' | Out-Null
$staged = Invoke-Git -Arguments @('-C', $RepoRoot, 'diff', '--cached', '--name-only') -FailureMessage 'Failed to inspect staged changes'
if (-not [string]::IsNullOrWhiteSpace($staged)) {
    Invoke-Git -Arguments @('-C', $RepoRoot, 'commit', '-m', "Release Happ M3 $targetVersion") -FailureMessage 'Failed to commit release changes' | Out-Null
    Write-Output "Committed source changes for $releaseTag"
}
Push-Main
Write-Output "Pushed main to GitHub"

$releases = Invoke-GitHub -Method 'GET' -Uri "$GitHubApi/releases?per_page=100"
$release = $releases | Where-Object { $_.tag_name -eq $releaseTag } | Select-Object -First 1
if ($null -eq $release) {
    $releaseBody = @(
        $Notes,
        '',
        "Android APK: versionCode $targetCode, SHA-256 $apkSha",
        "Windows installer: version $targetVersion, SHA-256 $setupSha",
        "Linux x86_64: HappM3-Linux-x64.tar.gz, SHA-256 $linuxSha; Arch Linux PKGBUILD прилагается отдельным файлом.",
        '',
        'Android checks for updates automatically and asks the user to confirm installation.',
        'Windows checks windows-update.json, downloads the installer, verifies SHA-256 and restarts through the installer.',
        'Linux: распакуйте архив, выполните chmod +x HappM3 core/xray и запустите ./HappM3; для TUN выдайте capabilities: sudo setcap cap_net_admin,cap_net_raw+ep core/xray (в пакете Arch это уже сделано).'
    ) -join "`n"
    $release = Invoke-GitHub -Method 'POST' -Uri "$GitHubApi/releases" -Body @{
        tag_name = $releaseTag
        target_commitish = 'main'
        name = "Happ M3 $targetVersion"
        body = $releaseBody
        draft = $false
        prerelease = $false
    }
    Write-Output "Created GitHub release $releaseTag"
} else {
    Write-Output "Using existing GitHub release $releaseTag"
}

$uploadBaseUrl = $release.upload_url -replace '\{[^}]*\}$', ''
$assetResponse = Invoke-GitHub -Method 'GET' -Uri "$($release.assets_url)?per_page=100"
$existingAssets = @()
if ($assetResponse) {
    $existingAssets = @($assetResponse | Where-Object { $_ -and $_.PSObject.Properties['name'] -and $_.PSObject.Properties['id'] })
}
$assetsToUpload = @(@{ Name = 'HappM3.apk'; Path = $finalApk; Sha256 = $apkSha })
if ($hasSetup) {
    $assetsToUpload += @{ Name = 'HappM3-Setup.exe'; Path = $setupPath; Sha256 = $setupSha }
}
$assetsToUpload += @{ Name = 'HappM3-Linux-x64.tar.gz'; Path = $LinuxArchive; Sha256 = $linuxSha }
$assetsToUpload += @{ Name = 'PKGBUILD'; Path = $PkgbuildPath; Sha256 = $pkgbuildSha }
foreach ($item in $assetsToUpload) {
    foreach ($old in $existingAssets) {
        if ($old.name -eq $item.Name) {
            Invoke-GitHub -Method 'DELETE' -Uri "$GitHubApi/releases/assets/$($old.id)" | Out-Null
            Write-Output "Removed previous asset $($item.Name)"
        }
    }
    $uploaded = Send-ReleaseAsset -UploadUrl $uploadBaseUrl -FilePath $item.Path -Name $item.Name
    $localSize = (Get-Item -LiteralPath $item.Path).Length
    if ([int64]$uploaded.size -ne $localSize) {
        throw "Uploaded asset size mismatch for $($item.Name): $($uploaded.size) != $localSize"
    }
    $uploadedDigest = $null
    $digestProperty = $uploaded.PSObject.Properties['digest']
    if ($digestProperty) {
        $uploadedDigest = $digestProperty.Value
    }
    if ($item.Sha256 -and $uploadedDigest -and $uploadedDigest -ne "sha256:$($item.Sha256)") {
        throw "Uploaded asset digest mismatch for $($item.Name): $uploadedDigest"
    }
    Write-Output "Uploaded $($item.Name) ($localSize bytes)"
}

$manifest = [ordered]@{
    versionCode = $targetCode
    versionName = $targetVersion
    apkUrl = $apkUrl
}
if ($hasSetup) {
    $manifest['setupUrl'] = $setupUrl
}
$manifest['releaseUrl'] = $releaseUrl
$manifest['sha256'] = $apkSha
$manifest['notes'] = $Notes
$manifestJson = $manifest | ConvertTo-Json -Depth 4
$manifestPath = Join-Path $RepoRoot 'docs\update.json'
[System.IO.File]::WriteAllText($manifestPath, $manifestJson + "`n", $Utf8NoBom)

$windowsManifest = [ordered]@{
    version = $targetVersion
    setupUrl = $setupUrl
    sha256 = $setupSha
    size = $setupSize
    releaseUrl = $releaseUrl
    notes = $Notes
}
$windowsManifestJson = $windowsManifest | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText($WindowsManifestPath, $windowsManifestJson + "`n", $Utf8NoBom)

Invoke-Git -Arguments @('-C', $RepoRoot, 'add', 'docs/update.json', 'docs/windows-update.json') -FailureMessage 'Failed to stage OTA manifests' | Out-Null
$manifestStaged = Invoke-Git -Arguments @('-C', $RepoRoot, 'diff', '--cached', '--name-only') -FailureMessage 'Failed to inspect manifest changes'
if (-not [string]::IsNullOrWhiteSpace($manifestStaged)) {
    Invoke-Git -Arguments @('-C', $RepoRoot, 'commit', '-m', "Update OTA manifests for Happ M3 $targetVersion") -FailureMessage 'Failed to commit OTA manifests' | Out-Null
}
Push-Main

$pagesBase = "https://$($Owner.ToLowerInvariant()).github.io/$Repo/"
$deadline = (Get-Date).AddSeconds(180)
$verified = $false
$live = $null
while ((Get-Date) -lt $deadline) {
    try {
        $uri = $pagesBase + 'update.json?ts=' + [DateTime]::UtcNow.Ticks
        $live = Invoke-RestMethod -Uri $uri -Headers @{ 'User-Agent' = 'HappM3-Publisher'; 'Cache-Control' = 'no-cache' } -TimeoutSec 20
        if ([int]$live.versionCode -eq $targetCode -and $live.sha256 -eq $apkSha -and $live.apkUrl -eq $apkUrl) {
            $verified = $true
            break
        }
    } catch {
    }
    Start-Sleep -Seconds 5
}
if (-not $verified) {
    throw ("GitHub Pages did not publish versionCode $targetCode within 180 seconds: " + $pagesBase + 'update.json')
}

$windowsVerified = $false
$windowsDeadline = (Get-Date).AddSeconds(180)
$liveWindows = $null
while ((Get-Date) -lt $windowsDeadline) {
    try {
        $uri = $pagesBase + 'windows-update.json?ts=' + [DateTime]::UtcNow.Ticks
        $liveWindows = Invoke-RestMethod -Uri $uri -Headers @{ 'User-Agent' = 'HappM3-Publisher'; 'Cache-Control' = 'no-cache' } -TimeoutSec 20
        if ($liveWindows.version -eq $targetVersion -and $liveWindows.sha256 -eq $setupSha -and $liveWindows.setupUrl -eq $setupUrl) {
            $windowsVerified = $true
            break
        }
    } catch {
    }
    Start-Sleep -Seconds 5
}
if (-not $windowsVerified) {
    throw ("GitHub Pages did not publish Windows manifest for $targetVersion within 180 seconds: " + $pagesBase + 'windows-update.json')
}

Write-Output "Release $releaseTag published: $releaseUrl"
Write-Output "APK: $apkUrl"
Write-Output "Windows: $setupUrl"
Write-Output "Linux: $linuxUrl"
Write-Output "Arch PKGBUILD: $pkgbuildUrl"
Write-Output "Android OTA manifest: $($pagesBase)update.json"
Write-Output "Windows OTA manifest: $($pagesBase)windows-update.json"
