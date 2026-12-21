param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [switch]$Push
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tag = "v$Version"
$allowedChanges = @(
    'plugin/Core/Application.cs',
    'plugin/Core/SocketService.cs',
    'plugin/Configuration/ConfigurationManager.cs',
    'plugin/UI/CommandSetSettingsPage.xaml.cs',
    'plugin/Properties/AssemblyInfo.cs',
    'scripts/release.ps1',
    'server/package.json',
    'server/package-lock.json'
)

function Invoke-Git {
    param([string[]]$Arguments)

    & git @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "git $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

Push-Location $root
try {
    if ((git branch --show-current) -ne 'main') { throw 'Releases must be prepared from the main branch.' }

    Invoke-Git @('fetch', 'origin', 'main', '--tags')
    $head = (git rev-parse HEAD).Trim()
    $remoteHead = (git rev-parse origin/main).Trim()
    if ($head -ne $remoteHead) { throw 'Local main differs from origin/main. Reconcile the branch explicitly before releasing.' }

    $localTag = git tag --list $tag
    if ($localTag) { throw "Tag $tag already exists locally." }
    $remoteTag = git ls-remote --tags origin "refs/tags/$tag"
    if ($LASTEXITCODE -eq 0 -and $remoteTag) { throw "Tag $tag already exists on origin." }
    if ($LASTEXITCODE -gt 1) { throw 'Could not check the remote tag list.' }

    $changes = @(git status --porcelain --untracked-files=all)
    $unexpected = @($changes | ForEach-Object { $_.Substring(3).Replace('\', '/') } | Where-Object { $_ -notin $allowedChanges })
    if ($unexpected.Count -gt 0) {
        throw "Refusing to release with unrelated changes: $($unexpected -join ', ')"
    }

    $packagePath = Join-Path $root 'server/package.json'
    $currentVersion = (Get-Content -LiteralPath $packagePath -Raw | ConvertFrom-Json).version
    if ([version]$Version -le [version]$currentVersion) { throw "Release version $Version must be newer than $currentVersion." }

    & npm.cmd version $Version --no-git-tag-version --ignore-scripts --prefix (Join-Path $root 'server')
    if ($LASTEXITCODE -ne 0) { throw 'Could not update the MCP server package version.' }

    $assemblyInfoPath = Join-Path $root 'plugin/Properties/AssemblyInfo.cs'
    $assemblyInfo = [System.IO.File]::ReadAllText($assemblyInfoPath)
    $fourPartVersion = "$Version.0"
    $updatedAssemblyInfo = [regex]::Replace($assemblyInfo, 'AssemblyVersion\("[^"]+"\)', "AssemblyVersion(`"$fourPartVersion`")")
    $updatedAssemblyInfo = [regex]::Replace($updatedAssemblyInfo, 'AssemblyFileVersion\("[^"]+"\)', "AssemblyFileVersion(`"$fourPartVersion`")")
    if ($updatedAssemblyInfo -eq $assemblyInfo) { throw 'Assembly version attributes were not found.' }
    [System.IO.File]::WriteAllText($assemblyInfoPath, $updatedAssemblyInfo, [System.Text.UTF8Encoding]::new($false))

    Invoke-Git @('add', 'plugin/Core/SocketService.cs', 'plugin/Properties/AssemblyInfo.cs', 'scripts/release.ps1', 'server/package.json', 'server/package-lock.json')
    Invoke-Git @('diff', '--cached', '--check')
    Invoke-Git @('commit', '-m', "Release $tag")
    Invoke-Git @('tag', $tag)

    Write-Host "Prepared $tag locally. The GitHub workflow publishes a release when this tag is pushed."
    if ($Push) {
        Invoke-Git @('push', 'origin', 'main', "refs/tags/$tag")
        Write-Host "Pushed main and $tag; the release workflow should now be running."
    } else {
        Write-Host "Push explicitly with: git push origin main refs/tags/$tag"
    }
} finally {
    Pop-Location
}
