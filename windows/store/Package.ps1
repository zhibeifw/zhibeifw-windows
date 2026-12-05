[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PayloadDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$NoticeDirectory,
    [Parameter(Mandatory)][string]$MakeAppx,
    [string]$TestCertificateThumbprint
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$payload = (Resolve-Path $PayloadDirectory).Path
$notices = (Resolve-Path $NoticeDirectory).Path
$makeAppx = (Resolve-Path $MakeAppx).Path
$output = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$versionConfig = Get-Content -Raw (Join-Path $repo 'Version.xcconfig')
$version = [regex]::Match($versionConfig, '(?m)^MARKETING_VERSION\s*=\s*(\d+\.\d+\.\d+)\s*$').Groups[1].Value
if (!$version) { throw 'MARKETING_VERSION is missing from Version.xcconfig' }
$packageVersion = ([version]$version).ToString(3) + '.0'

[xml]$template = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'AppxManifest.xml')
$appExe = $template.Package.Applications.Application.Executable
$suffix = 'store'
if ($TestCertificateThumbprint) {
    $certificate = Get-Item "Cert:\CurrentUser\My\$TestCertificateThumbprint"
    if (!$certificate.HasPrivateKey) { throw 'The test certificate must have a private key' }
    if ($certificate.Subject -eq $template.Package.Identity.Publisher) {
        throw 'Use a separate publisher for locally signed test builds'
    }
    $template.Package.Identity.Name = 'ZhibeiFW.Desktop.Store.QA'
    $template.Package.Identity.Publisher = $certificate.Subject
    $signTool = (Resolve-Path (Join-Path (Split-Path $makeAppx) 'signtool.exe')).Path
    $suffix = 'store-test'
}
$bundle = Join-Path $output "zhibeifw-$version-win-$suffix.msixbundle"
if (Test-Path -LiteralPath $bundle) { throw "The output already exists: $bundle" }

Add-Type -AssemblyName System.Drawing
$logoPath = Join-Path $repo 'ios/ZhibeiFWMac/Resources/Assets.xcassets/Logo.imageset/logo.png'
$logo = [System.Drawing.Image]::FromFile($logoPath)
$stage = Join-Path $output ('.package-' + [guid]::NewGuid().ToString('N'))
try {
    $packages = (New-Item -ItemType Directory -Path (Join-Path $stage 'packages') -Force).FullName
    foreach ($arch in 'arm64', 'x64') {
        $archPayload = Join-Path $payload "win-$arch"
        if (!(Test-Path -LiteralPath (Join-Path $archPayload $appExe))) {
            throw "The $arch Store payload is missing $appExe"
        }
        $app = (New-Item -ItemType Directory -Path (Join-Path $stage $arch)).FullName
        Copy-Item -Path (Join-Path $archPayload '*') -Destination $app -Exclude '*.pdb' -Recurse
        $licenses = (New-Item -ItemType Directory -Path (Join-Path $app 'Licenses')).FullName
        Copy-Item -LiteralPath (Join-Path $repo 'LICENSE'), (Join-Path $repo 'NOTICE') -Destination $licenses
        Copy-Item -Path (Join-Path $notices '*.txt') -Destination $licenses

        $assets = (New-Item -ItemType Directory -Path (Join-Path $app 'Assets')).FullName
        foreach ($size in 44, 50, 150) {
            $bitmap = [System.Drawing.Bitmap]::new($size, $size)
            $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $scale = $size / [Math]::Max($logo.Width, $logo.Height)
                $width = [int]($logo.Width * $scale)
                $height = [int]($logo.Height * $scale)
                $bounds = [System.Drawing.Rectangle]::new([int](($size - $width) / 2), [int](($size - $height) / 2), $width, $height)
                $graphics.DrawImage($logo, $bounds)
                $bitmap.Save((Join-Path $assets "Logo$size.png"), [System.Drawing.Imaging.ImageFormat]::Png)
            }
            finally {
                $graphics.Dispose()
                $bitmap.Dispose()
            }
        }

        $template.Package.Identity.Version = $packageVersion
        $template.Package.Identity.ProcessorArchitecture = $arch
        $template.Save((Join-Path $app 'AppxManifest.xml'))
        $package = Join-Path $packages "$arch.msix"
        & $makeAppx pack /d $app /p $package
        if ($LASTEXITCODE -ne 0) { throw "MakeAppx could not pack $arch" }
        if ($TestCertificateThumbprint) {
            & $signTool sign /fd SHA256 /sha1 $TestCertificateThumbprint $package
            if ($LASTEXITCODE -ne 0) { throw "SignTool could not sign $arch" }
        }
    }

    $stagedBundle = Join-Path $stage 'app.msixbundle'
    & $makeAppx bundle /d $packages /p $stagedBundle /bv $packageVersion
    if ($LASTEXITCODE -ne 0) { throw 'MakeAppx could not create the bundle' }
    if ($TestCertificateThumbprint) {
        & $signTool sign /fd SHA256 /sha1 $TestCertificateThumbprint $stagedBundle
        if ($LASTEXITCODE -ne 0) { throw 'SignTool could not sign the bundle' }
    }
    Move-Item -LiteralPath $stagedBundle -Destination $bundle
    Get-Item -LiteralPath $bundle
}
finally {
    $logo.Dispose()
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
