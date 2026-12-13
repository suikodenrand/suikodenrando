param([string]$Folder, [string]$Version, [switch]$Embedded)
$ErrorActionPreference = 'Stop'
if ($Embedded) {
    $files = @(Get-ChildItem "$Folder/*.dll")
    if ($files.Count -ne 2) { throw 'Unexpected bundle assembly count' }
} else {
    $files = @(Get-ChildItem "$Folder/runtime/*.dll","$Folder/launcher/*.exe","$Folder/packages/*.exe")
    if ($files.Count -ne 7) { throw 'Unexpected product count' }
}
foreach ($file in $files) {
    $metadata = $file.VersionInfo
    if ($metadata.FileVersion -ne "$Version.0" -or ($metadata.ProductVersion -split '\+')[0] -ne $Version) {
        throw "Product version mismatch in $file"
    }
    if ($file.Extension -eq '.dll' -and [Reflection.AssemblyName]::GetAssemblyName($file.FullName).Version -ne [version]"$Version.0") {
        throw "Assembly version mismatch in $file"
    }
}
Write-Host "Verified product and file versions on $($files.Count) shipping files."
