#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][System.IO.Compression.ZipArchive]$Zip,
    [Parameter(Mandatory)][string]$IconPng,
    [Parameter(Mandatory)][string]$CacheDirectory
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Windows is required to brand the portable editor.' }
Add-Type -AssemblyName System.Drawing
$tool = Join-Path $CacheDirectory 'rcedit-2.0.0-x64.exe'
if (!(Test-Path -LiteralPath $tool)) {
    Invoke-WebRequest 'https://github.com/electron/rcedit/releases/download/v2.0.0/rcedit-x64.exe' -OutFile $tool
}
if ((Get-FileHash -LiteralPath $tool).Hash -ne '3E7801DB1A5EDBEC91B49A24A094AAD776CB4515488EA5A4CA2289C400EADE2A') {
    throw 'Unexpected Electron rcedit binary'
}
# Generate a multi-resolution ICO for Explorer and small/high-DPI taskbars.
$work = (New-Item -ItemType Directory -Path (Join-Path $CacheDirectory ([guid]::NewGuid().ToString('N')))).FullName
$exe = Join-Path $work 'VSCodium.exe'
$ico = Join-Path $work 'editor.ico'
try {
    $image = [Drawing.Image]::FromFile((Resolve-Path -LiteralPath $IconPng))
    try {
        $sizes = 16,20,24,32,40,48,64,128,256
        $frames = foreach ($size in $sizes) {
            $frame = [Drawing.Bitmap]::new($image, $size, $size)
            $stream = [IO.MemoryStream]::new()
            try {
                $frame.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
                ,$stream.ToArray()
            } finally { $stream.Dispose(); $frame.Dispose() }
        }
    } finally { $image.Dispose() }
    $writer = [IO.BinaryWriter]::new([IO.File]::Create($ico))
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$sizes.Count)
        $offset = 6 + 16 * $sizes.Count
        for ($i=0; $i -lt $sizes.Count; $i++) {
            $side = [byte]($sizes[$i] % 256)
            $writer.Write([byte[]]@($side,$side,0,0))
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([int]$frames[$i].Length)
            $writer.Write([int]$offset)
            $offset += $frames[$i].Length
        }
        foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
    } finally { $writer.Dispose() }

    # Only change the verified archive's unsigned Windows build, never an installed app.
    $entry = $Zip.GetEntry('VSCodium.exe')
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $exe)
    if ((Get-AuthenticodeSignature -LiteralPath $exe).Status -ne 'NotSigned') {
        throw 'Refusing to replace the icon of a signed editor.'
    }
    & $tool $exe --set-icon $ico | Out-Host
    if ($LASTEXITCODE) { throw 'Failed to set Windows application icon' }
    $entry.Delete()
    $Zip.GetEntry('resources/app/resources/win32/code.ico').Delete()
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($Zip, $exe, 'VSCodium.exe', 'Fastest') | Out-Null
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($Zip, $ico, 'resources/app/resources/win32/code.ico') | Out-Null
} finally {
    foreach ($file in $exe,$ico) { if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file } }
    [IO.Directory]::Delete($work)
}
