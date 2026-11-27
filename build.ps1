param([Parameter(Mandatory=$true)][string]$Game, [string]$Out = "$PSScriptRoot/CupheadCoop.dll")
$managed = Join-Path $Game 'Cuphead_Data/Managed'
$refs = Get-ChildItem "$managed/*.dll" | Where-Object {
    $_.Name -match '^(mscorlib|System|System.Core|Assembly-CSharp|Assembly-CSharp-firstpass|Rewired_Core|UnityEngine(\..+)?)\.dll$'
} | ForEach-Object { '/r:' + $_.FullName }
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /noconfig /target:library /optimize+ /nostdlib "/out:$Out" "/r:$PSScriptRoot/0Harmony.dll" $refs (Get-ChildItem "$PSScriptRoot/src/*.cs").FullName
exit $LASTEXITCODE
