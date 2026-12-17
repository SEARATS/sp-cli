#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][hashtable[]]$Extensions,
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$CacheDirectory,
    [hashtable]$Settings = @{},
    [string]$IconPng,
    [string]$TitleBarIconSvg,
    [string]$VSCodiumZip
)
$ErrorActionPreference = 'Stop'

function Add-PortableExtension([IO.Compression.ZipArchive]$Zip, [hashtable]$Extension) {
    $id = $Extension.Id
    $version = $Extension.Version
    if ($id -notmatch '^[a-z0-9-]+\.[a-z0-9-]+$' -or $version -notmatch '^\d+\.\d+\.\d+([-+][a-z0-9.-]+)?$') {
        throw 'Invalid extension ID or version'
    }
    $package = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Extension.Vsix))
    try {
        $reader = [IO.StreamReader]::new($package.GetEntry('extension/package.json').Open())
        try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        if ("$($manifest.publisher).$($manifest.name)" -ne $id -or $manifest.version -ne $version) {
            throw "Expected $id $version"
        }
        $prefix = "data/extensions/$id-$version/"
        # Offline upgrades use the editor CLI, while first launch works without running an installer.
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($Zip, (Resolve-Path -LiteralPath $Extension.Vsix).Path, "bundled/$id@$version.vsix", 'NoCompression') | Out-Null
        foreach ($entry in $package.Entries) {
            if (!$entry.FullName.StartsWith('extension/') -or !$entry.Name) { continue }
            $relative = $entry.FullName.Substring('extension/'.Length)
            if ($relative -match '(^|/)\.\.(/|$)|[:\\]|^/') { throw "Invalid entry $relative" }
            $source = $entry.Open()
            $dest = $Zip.CreateEntry($prefix + $relative, 'Fastest').Open()
            try { $source.CopyTo($dest) } finally { $source.Dispose(); $dest.Dispose() }
        }
    } finally { $package.Dispose() }
}

$build = '1.143.17232'
$digest = 'a1090868af8ac0ac04c22d79fdd02246fa115a78daf38a741d8db06df1753c1d'
$file = "VSCodium-win32-x64-$build.zip"
$CacheDirectory = (New-Item -ItemType Directory -Force -Path $CacheDirectory).FullName
if (!$VSCodiumZip) {
    $VSCodiumZip = Join-Path $CacheDirectory $file
    if (!(Test-Path -LiteralPath $VSCodiumZip)) {
        Invoke-WebRequest "https://github.com/VSCodium/vscodium/releases/download/$build/$file" -OutFile $VSCodiumZip
    }
}
if ((Get-FileHash -LiteralPath $VSCodiumZip).Hash -ne $digest) { throw "Expected the official $file" }
$Archive = [IO.Path]::GetFullPath($Archive, $PWD.Path)
$stage = "$Archive.$([guid]::NewGuid().ToString('N')).tmp"
try {
    Copy-Item -LiteralPath $VSCodiumZip -Destination $stage
    $zip = [IO.Compression.ZipFile]::Open($stage, 'Update')
    try {
        foreach ($extension in $Extensions) { Add-PortableExtension $zip $extension }
        if ($IconPng) { & "$PSScriptRoot/set-portable-editor-icon.ps1" -Zip $zip -IconPng $IconPng -CacheDirectory $CacheDirectory }
        if ($TitleBarIconSvg) {
            # The custom Electron title bar uses its own image, separate from the shell icon.
            $titleIcon = 'resources/app/out/media/code-icon.svg'
            $zip.GetEntry($titleIcon).Delete()
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Resolve-Path -LiteralPath $TitleBarIconSvg).Path, $titleIcon) | Out-Null
        }
        $writer = [IO.StreamWriter]::new($zip.CreateEntry('data/user-data/User/settings.json').Open())
        try { $writer.WriteLine(($Settings | ConvertTo-Json -Depth 10)) } finally { $writer.Dispose() }
        $shortcut = [IO.StreamWriter]::new($zip.CreateEntry('Text Editor.cmd').Open())
        try { $shortcut.WriteLine('@start "" "%~dp0VSCodium.exe" --reuse-window') } finally { $shortcut.Dispose() }
    } finally { $zip.Dispose() }
    [IO.File]::Move($stage, $Archive, $true)
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage }
}
(Get-FileHash -LiteralPath $Archive).Hash
