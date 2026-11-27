param([string]$Out = "$PSScriptRoot/../Cuphead-Duet-Setup.exe")
$root = Split-Path $PSScriptRoot
$names = 'CupheadCoop.dll','0Harmony.dll','LICENSE','LICENSE-Harmony.txt','LICENSE-Doorstop.txt','README.md','loader/winhttp.dll','loader/doorstop_config.ini'
$resources = foreach ($file in $names) {
    '/resource:' + (Join-Path $root $file) + ',payload.' + [IO.Path]::GetFileName($file)
}
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /target:winexe /optimize+ ("/out:" + [IO.Path]::GetFullPath($Out)) /r:System.Windows.Forms.dll /r:System.Drawing.dll $resources (Join-Path $PSScriptRoot "Setup.cs")
exit $LASTEXITCODE
