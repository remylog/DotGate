# インストーラーと zip を「配布」フォルダーに作ります。公開や送信はしません。
# インストーラーには Inno Setup 6 が必要です。入っていないPCでは、zip だけを作ります。
param([switch]$RequireInstaller)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'src\GameLauncher'
$xml = New-Object System.Xml.XmlDocument
$xml.Load((Join-Path $project 'GameLauncher.csproj'))
$version = $xml.SelectSingleNode('//Version').InnerText
$output = Join-Path $PSScriptRoot '配布'
$zip = Join-Path $output "DotGate-$version.zip"

$setup = Join-Path $output "DotGate-Setup-$version.exe"

foreach ($file in $zip, $setup) {
    if (Test-Path $file) {
        throw "同じ版のファイルがすでにあります。作り直す場合は、先に別の場所へ移してください: $file"
    }
}

$iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
if (-not (Test-Path $iscc)) {
    if ($RequireInstaller) { throw "Inno Setup 6 が見つかりません: $iscc" }
    $iscc = $null
}

# 普段使う app フォルダーとは別の、空の場所に作ります。
$work = Join-Path ([IO.Path]::GetTempPath()) "DotGate-package-$([guid]::NewGuid().ToString('N'))"
$folder = Join-Path $work 'DotGate'
try {
    dotnet publish $project -c Release -r win-x64 --self-contained true -p:DebugType=none -o $folder
    if ($LASTEXITCODE -ne 0) { throw 'アプリを作れませんでした。' }

    # 同梱する .NET のライセンスと、第三者の表示です。
    $dotnet = Split-Path (Get-Command dotnet).Source
    Copy-Item (Join-Path $dotnet 'LICENSE.txt') (Join-Path $folder 'licenses\dotnet-LICENSE.txt')
    Copy-Item (Join-Path $dotnet 'ThirdPartyNotices.txt') (Join-Path $folder 'licenses\dotnet-ThirdPartyNotices.txt')
    Copy-Item (Join-Path $PSScriptRoot 'はじめにお読みください.txt') $folder

    # 個人の登録内容、記録、画像が混ざっていたら、zip を作りません。
    $personal = Get-ChildItem $folder -Recurse -File | Where-Object {
        $_.Name -match '^(games|playtime|playdays|lastplayed|settings|location)\.json' -or
        $_.Extension -in '.png', '.jpg', '.jpeg', '.bak', '.pdb'
    }
    if ($personal) { throw "配布しないファイルが混ざっています: $($personal.FullName -join ', ')" }

    # 作ったPCのユーザー名やフォルダー名が、アプリの中に残っていないかも調べます。
    foreach ($file in Get-ChildItem $folder -File | Where-Object Name -match '^(DotGate|GameLauncher)') {
        $bytes = [IO.File]::ReadAllBytes($file.FullName)
        foreach ($text in [Text.Encoding]::UTF8.GetString($bytes), [Text.Encoding]::Unicode.GetString($bytes)) {
            if ($text.Contains($env:USERPROFILE) -or $text.Contains($PSScriptRoot)) {
                throw "作ったPCのフォルダー名が残っています: $($file.Name)"
            }
        }
    }

    New-Item -ItemType Directory -Force $output | Out-Null
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    # zip の決まりどおり、フォルダーの区切りを「/」にします（この PowerShell の標準の作り方では「\」になります）。
    Add-Type -AssemblyName System.IO.Compression
    $archive = [IO.Compression.ZipFile]::Open($zip, 'Create', [Text.Encoding]::UTF8)
    try {
        foreach ($file in Get-ChildItem $folder -Recurse -File) {
            $name = $file.FullName.Substring($work.Length + 1).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $name)
        }
    }
    finally {
        $archive.Dispose()
    }
    Write-Output "できました: $zip"

    if ($iscc) {
        & $iscc /Q "/DAppVersion=$version" "/DSourceDir=$folder" "/DOutputDir=$output" (Join-Path $PSScriptRoot 'installer\DotGate.iss')
        if ($LASTEXITCODE -ne 0) { throw 'インストーラーを作れませんでした。' }
        Write-Output "できました: $setup"
    }
    else {
        Write-Output 'Inno Setup 6 がないため、インストーラーは作りませんでした。'
    }
}
finally {
    if (Test-Path $work) { Remove-Item $work -Recurse -Force }
}
