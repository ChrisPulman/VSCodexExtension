[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $SafeSignPath,

    [Parameter(Mandatory = $true)]
    [string] $UnsignedVsixPath,

    [Parameter(Mandatory = $true)]
    [string] $SignedVsixPath,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9A-Fa-f]{64}$')]
    [string] $CertificateFingerprint,

    [uri] $TimestampUrl = 'http://time.certum.pl/'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Invoke-VsixSafeSign {
    param(
        [string[]] $Targets,
        [string[]] $Options
    )

    & $SafeSignPath sign @Targets `
        --provider store `
        --provider-option "thumbprint=$CertificateFingerprint" `
        --provider-option 'store-name=My' `
        --provider-option 'store-location=CurrentUser' `
        --hash SHA256 `
        --timestamp-url $TimestampUrl.AbsoluteUri `
        --timestamp-hash SHA256 @Options
    if ($LASTEXITCODE -ne 0) {
        throw "SafeSign failed to sign $($Targets.Count) file(s) (exit code $LASTEXITCODE)."
    }
}

function Sign-VsixBinaries {
    param(
        [IO.Compression.ZipArchive] $Archive,
        [string] $StagingDirectory
    )

    $binaries = @(
        foreach ($entry in $Archive.Entries) {
            $extension = [IO.Path]::GetExtension($entry.Name)
            if ($extension -notin @('.dll', '.exe')) {
                continue
            }

            # Use an independent file name instead of extracting an archive-controlled path.
            $path = Join-Path $StagingDirectory "$([Guid]::NewGuid().ToString('N'))$extension"
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path)
            [PSCustomObject] @{ Entry = $entry; Path = $path }
        }
    )

    $batchSize = 32
    for ($offset = 0; $offset -lt $binaries.Count; $offset += $batchSize) {
        $last = [Math]::Min($offset + $batchSize, $binaries.Count) - 1
        $batch = $binaries[$offset..$last]
        Invoke-VsixSafeSign -Targets $batch.Path -Options @(
            '--description', 'VSCodex VSIX',
            '--description-url', 'https://github.com/ChrisPulman/VSCodexExtension'
        )
    }

    foreach ($binary in $binaries) {
        $entry = $binary.Entry
        $name = $entry.FullName
        $attributes = $entry.ExternalAttributes
        $modified = $entry.LastWriteTime
        $entry.Delete()
        $replacement = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($Archive, $binary.Path, $name)
        $replacement.ExternalAttributes = $attributes
        $replacement.LastWriteTime = $modified
    }
}

$unsignedPath = [IO.Path]::GetFullPath($UnsignedVsixPath)
$signedPath = [IO.Path]::GetFullPath($SignedVsixPath)
if ([string]::Equals($unsignedPath, $signedPath, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The signed VSIX output must be separate from the unsigned build artifact.'
}

$staging = [IO.Directory]::CreateTempSubdirectory('VSCodex-signing-')
try {
    $preparedVsix = Join-Path $staging.FullName 'VSCodex.vsix'
    [IO.File]::Copy($unsignedPath, $preparedVsix)
    $archive = [IO.Compression.ZipFile]::Open($preparedVsix, [IO.Compression.ZipArchiveMode]::Update)
    try {
        Sign-VsixBinaries -Archive $archive -StagingDirectory $staging.FullName
    }
    finally {
        $archive.Dispose()
    }

    Invoke-VsixSafeSign -Targets @($preparedVsix) -Options @('--output', $signedPath)
}
finally {
    # All files here were created directly under this operation's temporary directory.
    foreach ($file in $staging.EnumerateFiles()) {
        $file.Delete()
    }
    $staging.Delete()
}
