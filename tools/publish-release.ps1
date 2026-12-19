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
        & $GradleExe ':app:testDebugUnitTest' ':app:assembleRelease' '--console=plain'
        $gradleExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorAction
    }
    if ($gradleExit -ne 0) {
        throw "Gradle build failed with exit code $gradleExit"
    }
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
$setupPath = Join-Path $RepoRoot 'windows\setup\HappM3-Setup.exe'
$hasSetup = Test-Path -LiteralPath $setupPath
$setupUrl = "https://github.com/$Owner/$Repo/releases/download/$releaseTag/HappM3-Setup.exe"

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
        'Windows: HappM3-Setup.exe',
        '',
        'The Android app checks for updates automatically; Android asks the user to confirm installation.'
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
    $assetsToUpload += @{ Name = 'HappM3-Setup.exe'; Path = $setupPath; Sha256 = $null }
}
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

Invoke-Git -Arguments @('-C', $RepoRoot, 'add', 'docs/update.json') -FailureMessage 'Failed to stage update.json' | Out-Null
$manifestStaged = Invoke-Git -Arguments @('-C', $RepoRoot, 'diff', '--cached', '--name-only') -FailureMessage 'Failed to inspect manifest changes'
if (-not [string]::IsNullOrWhiteSpace($manifestStaged)) {
    Invoke-Git -Arguments @('-C', $RepoRoot, 'commit', '-m', "Update OTA manifest for Happ M3 $targetVersion") -FailureMessage 'Failed to commit update.json' | Out-Null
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

Write-Output "Release $releaseTag published: $releaseUrl"
Write-Output "APK: $apkUrl"
if ($hasSetup) {
    Write-Output "Windows: $setupUrl"
}
Write-Output "OTA manifest: $($pagesBase)update.json"
