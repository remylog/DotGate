# インストーラーを実際に動かして確かめます。GitHub の使い捨ての環境だけで使います。
param([Parameter(Mandatory)][string]$Setup, [Parameter(Mandatory)][string]$ScreenFolder)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw '自分のPCの記録に触れないように、GitHub の中だけで動かします。' }

function Assert-True($condition, $what) {
    if (-not $condition) { throw "確認できませんでした: $what" }
    Write-Output "OK: $what"
}

function Invoke-Quietly($file) {
    $process = Start-Process $file -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -PassThru -Wait
    return $process.ExitCode
}

$app = Join-Path $env:LOCALAPPDATA 'Programs\DotGate'
$exe = Join-Path $app 'DotGate.exe'
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'ドットゲート.lnk'
$data = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'DotGate'
$games = Join-Path $data 'games.json'

# 文字が正しく出ているかを人が見られるように、最初の画面を写真に残します。
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
New-Item -ItemType Directory -Force $ScreenFolder | Out-Null
$shown = Start-Process $Setup -PassThru
Start-Sleep -Seconds 8
$area = [Windows.Forms.Screen]::PrimaryScreen.Bounds
$picture = New-Object Drawing.Bitmap $area.Width, $area.Height
[Drawing.Graphics]::FromImage($picture).CopyFromScreen($area.Location, [Drawing.Point]::Empty, $area.Size)
$picture.Save((Join-Path $ScreenFolder 'installer.png'))
taskkill /PID $shown.Id /T /F | Out-Null
Start-Sleep -Seconds 2
$family = New-Object Drawing.FontFamily 'Yu Gothic UI'
Assert-True ($family.Name -eq 'Yu Gothic UI') '指定したフォントがある'

Assert-True ((Invoke-Quietly $Setup) -eq 0) 'インストールできる'
Assert-True ((Test-Path $exe) -and (Test-Path $menu)) 'アプリとスタートメニューの項目がある'
Assert-True (Test-Path (Join-Path $app 'licenses\dotnet-LICENSE.txt')) 'ライセンスがある'

$running = Start-Process $exe -PassThru
$deadline = (Get-Date).AddSeconds(40)
do {
    Start-Sleep -Milliseconds 500
    $running.Refresh()
} until ($running.HasExited -or ($running.MainWindowTitle -and (Test-Path $games)) -or (Get-Date) -gt $deadline)
Assert-True (-not $running.HasExited -and $running.MainWindowTitle -eq 'ドットゲート') 'アプリの画面が開く'
Assert-True ((Get-Content $games -Raw).Trim() -eq '[]') '最初の一覧は空で、ドキュメントに保存される'
Assert-True ((Invoke-Quietly $Setup) -ne 0) 'アプリが開いている間は入れ替えない'
$running.CloseMainWindow() | Out-Null
Assert-True ($running.WaitForExit(15000)) 'アプリを閉じられる'

[IO.File]::WriteAllText($games, '[ ]')
Assert-True ((Invoke-Quietly $Setup) -eq 0) '上から入れ直せる'
Assert-True ((Get-Content $games -Raw) -eq '[ ]') '入れ直しても記録は変わらない'

Assert-True ((Invoke-Quietly (Join-Path $app 'unins000.exe')) -eq 0) 'アンインストールできる'
$deadline = (Get-Date).AddSeconds(20)
while ((Test-Path $app) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
Assert-True (-not (Test-Path $app) -and -not (Test-Path $menu)) 'アプリとスタートメニューの項目が消える'
Assert-True ((Get-Content $games -Raw) -eq '[ ]') 'アンインストールしても記録は残る'
